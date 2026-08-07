using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Hubone.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 병원 자신이 자신의 구독/청구만 조회하는 API. PortalUsageController와 동일하게 TenantId는 오직
/// 인증 클레임에서만 취득한다(라우트/쿼리 파라미터로 다른 tenant를 지정할 방법이 없다). 운영자 내부
/// 할인율/원가/다른 병원 정보/관리자 메모는 어떤 응답에도 포함하지 않는다(BillingPortalDto 참고).
/// </summary>
[ApiController]
[Route("api/portal")]
[Authorize(AuthenticationSchemes = TenantPortalAuthenticationHandler.SchemeName)]
public class PortalBillingController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IBillingCalculationService _calculation;

    public PortalBillingController(ControlPlaneDbContext db, IBillingCalculationService calculation)
    {
        _db = db;
        _calculation = calculation;
    }

    [HttpGet("subscription")]
    public async Task<ActionResult<PortalSubscriptionResponse>> GetSubscription(CancellationToken ct)
    {
        var contract = await _db.CustomerContracts.AsNoTracking()
            .Where(c => c.TenantId == TenantId() && c.Status == ContractStatus.Active)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (contract is null)
        {
            return NotFound();
        }

        var cycle = contract.BillingCycle switch
        {
            BillingCycle.Quarterly => BillingCycleKind.Quarterly,
            BillingCycle.Yearly => BillingCycleKind.Yearly,
            _ => BillingCycleKind.Monthly,
        };
        var latestPeriod = await _db.BillingPeriods.AsNoTracking()
            .Where(p => p.CustomerContractId == contract.Id)
            .OrderByDescending(p => p.PeriodStartUtc)
            .FirstOrDefaultAsync(ct);
        var nextBillingDate = latestPeriod is null
            ? BillingCalculationEngine.AnchoredPeriodStart(contract.StartsOn, contract.BillingAnchorDay, cycle)
            : BillingCalculationEngine.NextPeriodStart(latestPeriod.PeriodStartUtc, contract.BillingAnchorDay, cycle);

        var pendingAlert = await _db.BillingAlerts.AsNoTracking()
            .Where(a => a.TenantId == TenantId() && a.CustomerContractId == contract.Id
                && (a.AlertType == BillingAlertType.ContractGracePeriodEnding || a.AlertType == BillingAlertType.ContractGracePeriodEnded)
                && !a.Acknowledged)
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        DateTime? graceEndsAtUtc = null;
        if (pendingAlert?.InvoiceId is { } invoiceId)
        {
            var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
            if (invoice is not null)
            {
                graceEndsAtUtc = invoice.DueDate.AddDays(contract.GraceDays);
            }
        }

        return Ok(new PortalSubscriptionResponse
        {
            ContractNumber = contract.ContractNumber,
            Status = contract.Status.ToString(),
            BillingCycle = contract.BillingCycle.ToString(),
            StartsOn = contract.StartsOn,
            EndsOn = contract.EndsOn,
            NextBillingDate = nextBillingDate,
            SubscriptionFeatureRestrictionPending = pendingAlert is not null,
            GraceEndsAtUtc = graceEndsAtUtc,
        });
    }

    [HttpGet("invoices")]
    public async Task<ActionResult<List<PortalInvoiceSummaryResponse>>> ListInvoices(CancellationToken ct)
    {
        var invoices = await _db.Invoices.AsNoTracking()
            .Where(i => i.TenantId == TenantId() && i.Status != InvoiceStatus.Draft && i.Status != InvoiceStatus.ReadyForReview)
            .OrderByDescending(i => i.IssueDate)
            .ToListAsync(ct);

        return Ok(invoices.Select(i => new PortalInvoiceSummaryResponse
        {
            Id = i.Id,
            InvoiceNumber = i.InvoiceNumber,
            IssueDate = i.IssueDate,
            DueDate = i.DueDate,
            Status = i.Status.ToString(),
            TotalAmountIncludingVat = i.TotalAmountIncludingVat,
            PaidAmount = i.PaidAmount,
            OutstandingAmount = i.OutstandingAmount,
        }).ToList());
    }

    [HttpGet("invoices/{invoiceId:guid}")]
    public async Task<ActionResult<PortalInvoiceDetailResponse>> GetInvoice(Guid invoiceId, CancellationToken ct)
    {
        // tenant claim 밖의 invoice는 다른 tenant 것이든 아예 존재하지 않는 id든 동일하게 404 —
        // 존재 여부 자체를 노출하지 않는다.
        var invoice = await _db.Invoices.AsNoTracking().Include(i => i.LineItems)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.TenantId == TenantId()
                && i.Status != InvoiceStatus.Draft && i.Status != InvoiceStatus.ReadyForReview, ct);
        if (invoice is null)
        {
            return NotFound();
        }

        return Ok(new PortalInvoiceDetailResponse
        {
            Id = invoice.Id,
            InvoiceNumber = invoice.InvoiceNumber,
            IssueDate = invoice.IssueDate,
            DueDate = invoice.DueDate,
            Status = invoice.Status.ToString(),
            Currency = invoice.Currency,
            SubtotalExcludingVat = invoice.SubtotalExcludingVat,
            VatAmount = invoice.VatAmount,
            TotalAmountIncludingVat = invoice.TotalAmountIncludingVat,
            PaidAmount = invoice.PaidAmount,
            OutstandingAmount = invoice.OutstandingAmount,
            Lines = invoice.LineItems.Select(l => new PortalInvoiceLineResponse
            {
                LineType = l.LineType.ToString(),
                ProductCode = l.ProductCode,
                Description = l.Description,
                Quantity = l.Quantity,
                Unit = l.Unit,
                LineAmountExcludingVat = l.LineAmountExcludingVat,
                VatAmount = l.VatAmount,
                TotalAmountIncludingVat = l.TotalAmountIncludingVat,
            }).ToList(),
        });
    }

    [HttpGet("estimated-next-bill")]
    public async Task<ActionResult<PortalEstimatedNextBillResponse>> GetEstimatedNextBill(CancellationToken ct)
    {
        var preview = await _calculation.PreviewNextInvoiceAsync(TenantId(), DateTime.UtcNow, ct);
        return Ok(new PortalEstimatedNextBillResponse
        {
            HasActiveContract = preview.HasActiveContract,
            PeriodStartUtc = preview.PeriodStartUtc,
            PeriodEndUtc = preview.PeriodEndUtc,
            EstimatedSubtotalExcludingVat = preview.SubtotalExcludingVat,
            EstimatedVatAmount = preview.VatAmount,
            EstimatedTotalAmountIncludingVat = preview.TotalAmountIncludingVat,
        });
    }

    private Guid TenantId() => Guid.Parse(User.FindFirstValue(TenantPortalAuthenticationHandler.TenantIdClaimType)!);
}
