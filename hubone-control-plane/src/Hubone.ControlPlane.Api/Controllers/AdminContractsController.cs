using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 병원별 계약(CustomerContract) 관리. 계약 자체의 CRUD는 여기서 직접 처리하고, 다른 도메인
/// (Subscription/FeatureEntitlement)에 영향을 주는 상태 전이(activate/end/cancel/restrict/restore)는
/// <see cref="IContractService"/>에 위임한다(D3) — entitlement/grace 파이프라인은 그대로 유지된다.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminContractsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IContractService _contracts;

    public AdminContractsController(ControlPlaneDbContext db, IContractService contracts)
    {
        _db = db;
        _contracts = contracts;
    }

    [HttpPost("tenants/{tenantId:guid}/contracts")]
    public async Task<ActionResult<ContractResponse>> Create(Guid tenantId, [FromBody] CreateContractRequest request, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct)) return NotFound(new { errorCode = "TENANT_NOT_FOUND" });
        if (!await _db.RateCards.AnyAsync(r => r.Id == request.RateCardId, ct)) return BadRequest(new { errorCode = "RATE_CARD_NOT_FOUND" });
        if (!Enum.TryParse<BillingCycle>(request.BillingCycle, true, out var cycle)) return BadRequest(new { errorCode = "INVALID_BILLING_CYCLE" });
        if (request.BillingAnchorDay is < 1 or > 28) return BadRequest(new { errorCode = "INVALID_BILLING_ANCHOR_DAY" });

        var contractNumber = string.IsNullOrWhiteSpace(request.ContractNumber)
            ? $"CTR-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}"
            : request.ContractNumber.Trim();
        if (await _db.CustomerContracts.AnyAsync(c => c.ContractNumber == contractNumber, ct))
        {
            return Conflict(new { errorCode = "CONTRACT_NUMBER_ALREADY_EXISTS" });
        }

        var lineItemsOrError = await BuildLineItemsAsync(request.LineItems, request.StartsOn, ct);
        if (lineItemsOrError.Error is not null) return BadRequest(new { errorCode = lineItemsOrError.Error });

        var contract = new CustomerContract
        {
            TenantId = tenantId,
            ContractNumber = contractNumber,
            Status = ContractStatus.Draft,
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn,
            BillingCycle = cycle,
            BillingAnchorDay = request.BillingAnchorDay,
            RateCardId = request.RateCardId,
            PaymentTermsDays = request.PaymentTermsDays,
            GraceDays = request.GraceDays,
            ProrationEnabled = request.ProrationEnabled,
            NotesInternal = request.NotesInternal,
        };
        contract.LineItems.AddRange(lineItemsOrError.Items!);
        _db.CustomerContracts.Add(contract);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Get), new { contractId = contract.Id }, Map(contract));
    }

    [HttpGet("tenants/{tenantId:guid}/contracts")]
    public async Task<ActionResult<List<ContractResponse>>> ListByTenant(Guid tenantId, CancellationToken ct)
    {
        var contracts = await _db.CustomerContracts.AsNoTracking().Include(c => c.LineItems)
            .Where(c => c.TenantId == tenantId).OrderByDescending(c => c.CreatedAtUtc).ToListAsync(ct);
        return Ok(contracts.Select(Map).ToList());
    }

    [HttpGet("contracts/{contractId:guid}")]
    public async Task<ActionResult<ContractResponse>> Get(Guid contractId, CancellationToken ct)
    {
        var contract = await _db.CustomerContracts.AsNoTracking().Include(c => c.LineItems)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct);
        return contract is null ? NotFound() : Ok(Map(contract));
    }

    /// <summary>Draft 상태에서만 라인/조건을 수정할 수 있다 — Active 이후는 별도 조정(BillingAdjustment)으로 다룬다.</summary>
    [HttpPut("contracts/{contractId:guid}")]
    public async Task<ActionResult<ContractResponse>> Update(Guid contractId, [FromBody] UpdateContractRequest request, CancellationToken ct)
    {
        var contract = await _db.CustomerContracts.Include(c => c.LineItems).FirstOrDefaultAsync(c => c.Id == contractId, ct);
        if (contract is null) return NotFound();
        if (contract.Status != ContractStatus.Draft) return Conflict(new { errorCode = "CONTRACT_NOT_DRAFT" });
        if (request.BillingAnchorDay is < 1 or > 28) return BadRequest(new { errorCode = "INVALID_BILLING_ANCHOR_DAY" });

        var lineItemsOrError = await BuildLineItemsAsync(request.LineItems, contract.StartsOn, ct);
        if (lineItemsOrError.Error is not null) return BadRequest(new { errorCode = lineItemsOrError.Error });

        contract.EndsOn = request.EndsOn;
        contract.BillingAnchorDay = request.BillingAnchorDay;
        contract.PaymentTermsDays = request.PaymentTermsDays;
        contract.GraceDays = request.GraceDays;
        contract.ProrationEnabled = request.ProrationEnabled;
        contract.NotesInternal = request.NotesInternal;
        contract.UpdatedAtUtc = DateTime.UtcNow;

        if (request.LineItems.Count > 0)
        {
            _db.ContractLineItems.RemoveRange(contract.LineItems);
            contract.LineItems.Clear();
            contract.LineItems.AddRange(lineItemsOrError.Items!);
        }

        await _db.SaveChangesAsync(ct);
        return Ok(Map(contract));
    }

    [HttpPost("contracts/{contractId:guid}/activate")]
    public async Task<ActionResult<ContractResponse>> Activate(Guid contractId, CancellationToken ct)
    {
        try
        {
            var contract = await _contracts.ActivateAsync(contractId, AdminActorId(), ct);
            return Ok(Map(await ReloadWithLineItemsAsync(contract.Id, ct)));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("contracts/{contractId:guid}/end")]
    public async Task<ActionResult<ContractResponse>> End(Guid contractId, CancellationToken ct)
    {
        try
        {
            var contract = await _contracts.EndAsync(contractId, AdminActorId(), ct);
            return Ok(Map(await ReloadWithLineItemsAsync(contract.Id, ct)));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("contracts/{contractId:guid}/cancel")]
    public async Task<ActionResult<ContractResponse>> Cancel(Guid contractId, CancellationToken ct)
    {
        try
        {
            var contract = await _contracts.CancelAsync(contractId, AdminActorId(), ct);
            return Ok(Map(await ReloadWithLineItemsAsync(contract.Id, ct)));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    /// <summary>
    /// 미납/grace 종료로 인한 구독 기능 제한을 실제로 반영한다(core.local_operations 제외). BillingWorker는
    /// 이 엔드포인트를 절대 자동 호출하지 않는다 — 운영자가 grace 알림을 보고 직접 눌러야 한다.
    /// </summary>
    [HttpPost("contracts/{contractId:guid}/restrict-subscription-features")]
    public async Task<IActionResult> RestrictSubscriptionFeatures(Guid contractId, CancellationToken ct)
    {
        try
        {
            await _contracts.RestrictSubscriptionFeaturesAsync(contractId, AdminActorId(), ct);
            return NoContent();
        }
        catch (BillingNotFoundException) { return NotFound(); }
    }

    [HttpPost("contracts/{contractId:guid}/restore-subscription-features")]
    public async Task<IActionResult> RestoreSubscriptionFeatures(Guid contractId, CancellationToken ct)
    {
        try
        {
            await _contracts.RestoreSubscriptionFeaturesAsync(contractId, AdminActorId(), ct);
            return NoContent();
        }
        catch (BillingNotFoundException) { return NotFound(); }
    }

    private async Task<CustomerContract> ReloadWithLineItemsAsync(Guid contractId, CancellationToken ct)
        => await _db.CustomerContracts.AsNoTracking().Include(c => c.LineItems).FirstAsync(c => c.Id == contractId, ct);

    private async Task<(List<ContractLineItem>? Items, string? Error)> BuildLineItemsAsync(
        List<ContractLineItemRequest> requests, DateTime contractStartsOn, CancellationToken ct)
    {
        var items = new List<ContractLineItem>();
        foreach (var r in requests)
        {
            if (!await _db.ProductCatalogItems.AnyAsync(p => p.ProductCode == r.ProductCode, ct))
            {
                return (null, "UNKNOWN_PRODUCT_CODE");
            }
            if (!Enum.TryParse<ContractLineBillingType>(r.BillingType, true, out var billingType))
            {
                return (null, "INVALID_LINE_BILLING_TYPE");
            }
            if (!Enum.TryParse<DiscountType>(r.DiscountType, true, out var discountType))
            {
                return (null, "INVALID_DISCOUNT_TYPE");
            }

            items.Add(new ContractLineItem
            {
                ProductCode = r.ProductCode,
                Quantity = r.Quantity,
                BillingType = billingType,
                UnitPriceOverrideExcludingVat = r.UnitPriceOverrideExcludingVat,
                IncludedQuantityOverride = r.IncludedQuantityOverride,
                DiscountType = discountType,
                DiscountValue = r.DiscountValue,
                StartsOn = r.StartsOn ?? contractStartsOn,
                EndsOn = r.EndsOn,
            });
        }
        return (items, null);
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static ContractResponse Map(CustomerContract c) => new()
    {
        Id = c.Id,
        TenantId = c.TenantId,
        ContractNumber = c.ContractNumber,
        Status = c.Status.ToString(),
        StartsOn = c.StartsOn,
        EndsOn = c.EndsOn,
        BillingCycle = c.BillingCycle.ToString(),
        BillingAnchorDay = c.BillingAnchorDay,
        RateCardId = c.RateCardId,
        PaymentTermsDays = c.PaymentTermsDays,
        GraceDays = c.GraceDays,
        ProrationEnabled = c.ProrationEnabled,
        NotesInternal = c.NotesInternal,
        CreatedAtUtc = c.CreatedAtUtc,
        UpdatedAtUtc = c.UpdatedAtUtc,
        LineItems = c.LineItems.Select(l => new ContractLineItemResponse
        {
            Id = l.Id,
            ProductCode = l.ProductCode,
            Quantity = l.Quantity,
            BillingType = l.BillingType.ToString(),
            UnitPriceOverrideExcludingVat = l.UnitPriceOverrideExcludingVat,
            IncludedQuantityOverride = l.IncludedQuantityOverride,
            DiscountType = l.DiscountType.ToString(),
            DiscountValue = l.DiscountValue,
            StartsOn = l.StartsOn,
            EndsOn = l.EndsOn,
            IsActive = l.IsActive,
        }).ToList(),
    };
}
