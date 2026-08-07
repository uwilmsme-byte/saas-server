using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 단가표(RateCard) 관리. <b>실제 청구/결제와는 무관하다</b> — 운영자 화면에 "추정 비용"을 보여주는
/// 용도로만 쓰인다(`AdminUsageController.GetSummary`가 `Status == Active`인 것 중 최신 하나만 읽음).
/// 그래서 발행(Activate) 시 기존에 Active였던 카드는 자동으로 Retired 처리해 항상 "Active는 최대 1개"를
/// 보장한다 — 여러 개가 Active로 남아있으면 "최신 걸 쓴다"는 우연에 의존하게 되어 위험하다.
/// </summary>
[ApiController]
[Route("api/admin/rate-cards")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminRateCardsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminRateCardsController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpGet]
    public async Task<ActionResult<List<RateCardResponse>>> List(CancellationToken ct)
    {
        var cards = await _db.RateCards.AsNoTracking().Include(c => c.Items)
            .OrderByDescending(c => c.CreatedAtUtc).ToListAsync(ct);
        return Ok(cards.Select(Map).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RateCardResponse>> Get(Guid id, CancellationToken ct)
    {
        var card = await _db.RateCards.AsNoTracking().Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct);
        return card is null ? NotFound() : Ok(Map(card));
    }

    /// <summary>항상 Draft로 만들어진다 — Active로 올리려면 별도로 /activate를 호출해야 한다(실수 방지).</summary>
    [HttpPost]
    public async Task<ActionResult<RateCardResponse>> Create([FromBody] CreateRateCardRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Version) || request.Items.Count == 0)
        {
            return BadRequest(new { errorCode = "MISSING_REQUIRED_FIELD" });
        }
        if (await _db.RateCards.AnyAsync(c => c.Version == request.Version, ct))
        {
            return Conflict(new { errorCode = "VERSION_ALREADY_EXISTS" });
        }

        var unknownCodes = new List<string>();
        foreach (var item in request.Items)
        {
            var hasServiceCode = !string.IsNullOrWhiteSpace(item.ServiceCode);
            var hasProductCode = !string.IsNullOrWhiteSpace(item.ProductCode);
            if (hasServiceCode == hasProductCode)
            {
                return BadRequest(new { errorCode = "ITEM_MUST_HAVE_EXACTLY_ONE_CODE" });
            }
            if (hasServiceCode && !await _db.UsageServiceCatalogs.AnyAsync(c => c.ServiceCode == item.ServiceCode, ct))
            {
                unknownCodes.Add(item.ServiceCode!);
            }
            if (hasProductCode && !await _db.ProductCatalogItems.AnyAsync(c => c.ProductCode == item.ProductCode, ct))
            {
                unknownCodes.Add(item.ProductCode!);
            }
        }
        if (unknownCodes.Count > 0)
        {
            return BadRequest(new { errorCode = "UNKNOWN_SERVICE_OR_PRODUCT_CODE", codes = unknownCodes });
        }
        if (!request.Items.All(i => Enum.TryParse<Domain.BillingUnit>(i.BillingUnit, out _)))
        {
            return BadRequest(new { errorCode = "INVALID_BILLING_UNIT" });
        }

        var card = new RateCard
        {
            Version = request.Version.Trim(),
            EffectiveFromUtc = request.EffectiveFromUtc ?? DateTime.UtcNow,
            Status = RateCardStatus.Draft,
        };
        foreach (var item in request.Items)
        {
            card.Items.Add(new RateCardItem
            {
                RateCardId = card.Id,
                ServiceCode = item.ServiceCode,
                ProductCode = item.ProductCode,
                UnitPriceExcludingVat = item.UnitPrice,
                Currency = string.IsNullOrWhiteSpace(item.Currency) ? "KRW" : item.Currency,
                MinimumBillableQuantity = item.MinimumBillableQuantity,
                RoundingRule = string.IsNullOrWhiteSpace(item.RoundingRule) ? "RoundUp" : item.RoundingRule,
                VatRate = item.VatRate,
                BillingUnit = Enum.Parse<Domain.BillingUnit>(item.BillingUnit),
                IncludedQuantity = item.IncludedQuantity,
                OverageUnitPriceExcludingVat = item.OverageUnitPrice,
            });
        }

        _db.RateCards.Add(card);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.RateCardCreated,
            "RateCard", card.Id.ToString(), metadata: new { card.Version, itemCount = card.Items.Count }, ct: ct);

        return CreatedAtAction(nameof(Get), new { id = card.Id }, Map(card));
    }

    [HttpPost("{id:guid}/activate")]
    public async Task<ActionResult<RateCardResponse>> Activate(Guid id, CancellationToken ct)
    {
        var card = await _db.RateCards.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (card is null)
        {
            return NotFound();
        }
        if (card.Status == RateCardStatus.Retired)
        {
            return Conflict(new { errorCode = "CANNOT_ACTIVATE_RETIRED_CARD" });
        }

        var previouslyActive = await _db.RateCards.Where(c => c.Status == RateCardStatus.Active && c.Id != id).ToListAsync(ct);
        foreach (var old in previouslyActive)
        {
            old.Status = RateCardStatus.Retired;
            old.EffectiveToUtc = DateTime.UtcNow;
        }

        card.Status = RateCardStatus.Active;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.RateCardActivated,
            "RateCard", card.Id.ToString(),
            metadata: new { card.Version, retiredCardIds = previouslyActive.Select(c => c.Id) }, ct: ct);

        return Ok(Map(card));
    }

    [HttpPost("{id:guid}/retire")]
    public async Task<ActionResult<RateCardResponse>> Retire(Guid id, CancellationToken ct)
    {
        var card = await _db.RateCards.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (card is null)
        {
            return NotFound();
        }

        card.Status = RateCardStatus.Retired;
        card.EffectiveToUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.RateCardRetired,
            "RateCard", card.Id.ToString(), metadata: new { card.Version }, ct: ct);

        return Ok(Map(card));
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static RateCardResponse Map(RateCard c) => new()
    {
        Id = c.Id,
        Version = c.Version,
        EffectiveFromUtc = c.EffectiveFromUtc,
        EffectiveToUtc = c.EffectiveToUtc,
        Status = c.Status.ToString(),
        CreatedAtUtc = c.CreatedAtUtc,
        Items = c.Items.Select(i => new RateCardItemResponse
        {
            Id = i.Id,
            ServiceCode = i.ServiceCode,
            ProductCode = i.ProductCode,
            UnitPrice = i.UnitPriceExcludingVat,
            Currency = i.Currency,
            MinimumBillableQuantity = i.MinimumBillableQuantity,
            RoundingRule = i.RoundingRule,
            VatRate = i.VatRate,
            BillingUnit = i.BillingUnit.ToString(),
            IncludedQuantity = i.IncludedQuantity,
            OverageUnitPrice = i.OverageUnitPriceExcludingVat,
        }).ToList(),
    };
}
