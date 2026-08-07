using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>운영자용 사용량 조회/정책 조정/수동 보정 API.</summary>
[ApiController]
[Route("api/admin/tenants/{tenantId:guid}/usage")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminUsageController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IUsagePolicyResolver _policyResolver;
    private readonly IUsageSummaryService _summaryService;
    private readonly IUsageAlertService _alertService;
    private readonly IAuditLogService _auditLog;

    public AdminUsageController(
        ControlPlaneDbContext db,
        IUsagePolicyResolver policyResolver,
        IUsageSummaryService summaryService,
        IUsageAlertService alertService,
        IAuditLogService auditLog)
    {
        _db = db;
        _policyResolver = policyResolver;
        _summaryService = summaryService;
        _alertService = alertService;
        _auditLog = auditLog;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<TenantUsageSummaryResponse>> GetSummary(Guid tenantId, [FromQuery] string? period, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        var periodStart = ParsePeriodOrDefault(period, now);
        var policies = await _policyResolver.ResolveAllAsync(tenantId, now, ct);

        var planCode = await _db.Subscriptions.AsNoTracking()
            .Where(s => s.TenantId == tenantId).OrderByDescending(s => s.CreatedAtUtc)
            .Select(s => s.PlanCode).FirstOrDefaultAsync(ct);

        var activeRateCard = await _db.RateCards.AsNoTracking()
            .Include(r => r.Items)
            .Where(r => r.Status == RateCardStatus.Active)
            .OrderByDescending(r => r.EffectiveFromUtc)
            .FirstOrDefaultAsync(ct);

        var services = new List<UsageServiceSummaryResponse>();
        foreach (var policy in policies)
        {
            var summary = await _summaryService.GetOrCreateAsync(tenantId, policy.ServiceCode, periodStart, policy, ct);
            var overage = Math.Max(0, summary.ConsumedQuantity - policy.IncludedQuantity);
            var rateItem = activeRateCard?.Items.FirstOrDefault(i => i.ServiceCode == policy.ServiceCode);

            services.Add(new UsageServiceSummaryResponse
            {
                Policy = UsageEventIngestionService.ToDto(policy, summary),
                OverageQuantity = overage,
                EstimatedOverageCostAmount = rateItem is null ? null : overage * rateItem.UnitPriceExcludingVat,
                EstimatedOverageCostCurrency = rateItem?.Currency,
                RateCardVersion = activeRateCard?.Version,
            });
        }

        return Ok(new TenantUsageSummaryResponse
        {
            TenantId = tenantId,
            PeriodStartUtc = periodStart,
            PlanCode = planCode,
            Services = services,
        });
    }

    [HttpGet("events")]
    public async Task<ActionResult<List<UsageEventAdminResponse>>> GetEvents(
        Guid tenantId, [FromQuery] string? serviceCode, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] string? status, [FromQuery] int limit, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }

        var query = _db.UsageEvents.AsNoTracking().Where(e => e.TenantId == tenantId);
        if (!string.IsNullOrEmpty(serviceCode))
        {
            query = query.Where(e => e.ServiceCode == serviceCode);
        }
        if (from.HasValue)
        {
            query = query.Where(e => e.OccurredAtUtc >= from.Value);
        }
        if (to.HasValue)
        {
            query = query.Where(e => e.OccurredAtUtc <= to.Value);
        }
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<UsageEventStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(e => e.Status == parsedStatus);
        }

        var effectiveLimit = Math.Clamp(limit == 0 ? 100 : limit, 1, 2000);
        var events = await query.OrderByDescending(e => e.OccurredAtUtc).Take(effectiveLimit).ToListAsync(ct);

        return Ok(events.Select(e => new UsageEventAdminResponse
        {
            Id = e.Id,
            EventId = e.EventId,
            DeviceId = e.DeviceId,
            ServiceCode = e.ServiceCode,
            OccurredAtUtc = e.OccurredAtUtc,
            ReceivedAtUtc = e.ReceivedAtUtc,
            Quantity = e.Quantity,
            Unit = e.Unit,
            Status = e.Status.ToString(),
            Source = e.Source.ToString(),
            CorrelationId = e.CorrelationId,
        }).ToList());
    }

    [HttpGet("policies")]
    public async Task<ActionResult<List<Hubone.Shared.Dto.UsageServicePolicyDto>>> GetPolicies(Guid tenantId, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);
        var policies = await _policyResolver.ResolveAllAsync(tenantId, now, ct);

        var result = new List<Hubone.Shared.Dto.UsageServicePolicyDto>();
        foreach (var policy in policies)
        {
            var summary = await _summaryService.GetOrCreateAsync(tenantId, policy.ServiceCode, periodStart, policy, ct);
            result.Add(UsageEventIngestionService.ToDto(policy, summary));
        }
        return Ok(result);
    }

    [HttpPut("policies/{serviceCode}")]
    public async Task<IActionResult> UpdatePolicy(Guid tenantId, string serviceCode, [FromBody] UpdateUsagePolicyRequest request, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }
        if (await _policyResolver.GetCatalogEntryAsync(serviceCode, ct) is null)
        {
            return BadRequest(new { message = $"Unknown service code '{serviceCode}'." });
        }

        var entity = await _db.TenantUsagePolicies.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.ServiceCode == serviceCode, ct);
        object before = entity is null
            ? new { existed = false }
            : new { existed = true, entity.IncludedQuantityOverride, entity.HardLimitQuantityOverride, entity.OverageAllowedOverride, entity.OfflineEmergencyAllowanceOverride, entity.IsEnabled };
        var hardLimitChanged = entity?.HardLimitQuantityOverride != request.HardLimitQuantityOverride;

        if (entity is null)
        {
            entity = new TenantUsagePolicy { TenantId = tenantId, ServiceCode = serviceCode };
            _db.TenantUsagePolicies.Add(entity);
        }

        entity.IncludedQuantityOverride = request.IncludedQuantityOverride;
        entity.HardLimitQuantityOverride = request.HardLimitQuantityOverride;
        entity.OverageAllowedOverride = request.OverageAllowedOverride;
        entity.OfflineEmergencyAllowanceOverride = request.OfflineEmergencyAllowanceOverride;
        entity.IsEnabled = request.IsEnabled;
        entity.EffectiveFromUtc = request.EffectiveFromUtc ?? DateTime.UtcNow;
        entity.EffectiveToUtc = request.EffectiveToUtc;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        if (request.AlertThresholdPercents is { Length: > 0 })
        {
            entity.AlertThresholdPercentsCsv = string.Join(',', request.AlertThresholdPercents);
        }

        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsagePolicyChanged, "TenantUsagePolicy", serviceCode,
            tenantId: tenantId, metadata: new { before, after = request }, ct: ct);

        if (hardLimitChanged)
        {
            await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsageHardLimitChanged, "TenantUsagePolicy", serviceCode,
                tenantId: tenantId, metadata: new { newHardLimit = request.HardLimitQuantityOverride }, ct: ct);
        }

        return NoContent();
    }

    [HttpGet("alerts")]
    public async Task<ActionResult<List<UsageAlertResponse>>> GetAlerts(Guid tenantId, [FromQuery] string? serviceCode, [FromQuery] int limit, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }

        var query = _db.UsageAlerts.AsNoTracking().Where(a => a.TenantId == tenantId);
        if (!string.IsNullOrEmpty(serviceCode))
        {
            query = query.Where(a => a.ServiceCode == serviceCode);
        }
        var effectiveLimit = Math.Clamp(limit == 0 ? 100 : limit, 1, 1000);
        var alerts = await query.OrderByDescending(a => a.CreatedAtUtc).Take(effectiveLimit).ToListAsync(ct);

        return Ok(alerts.Select(a => new UsageAlertResponse
        {
            Id = a.Id,
            ServiceCode = a.ServiceCode,
            DeviceId = a.DeviceId,
            AlertType = a.AlertType.ToString(),
            Severity = a.Severity.ToString(),
            Message = a.Message,
            PeriodStartUtc = a.PeriodStartUtc,
            CreatedAtUtc = a.CreatedAtUtc,
            Acknowledged = a.Acknowledged,
        }).ToList());
    }

    [HttpPost("adjustments")]
    public async Task<ActionResult<UsageAdjustmentResponse>> PostAdjustment(Guid tenantId, [FromBody] UsageAdjustmentRequest request, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct))
        {
            return NotFound();
        }
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(new { message = "Reason is required for manual usage adjustments." });
        }

        var now = DateTime.UtcNow;
        var occurredAtUtc = request.OccurredAtUtc ?? now;
        var policy = await _policyResolver.ResolveAsync(tenantId, request.ServiceCode, now, ct);
        if (policy is null)
        {
            return BadRequest(new { message = $"Unknown service code '{request.ServiceCode}'." });
        }

        // 기존 UsageEvent를 수정하지 않고, 별도의 ManualAdjustment 이벤트로만 남긴다.
        var usageEvent = new UsageEvent
        {
            EventId = Guid.NewGuid(),
            TenantId = tenantId,
            SiteId = Guid.Empty,
            DeviceId = null,
            ServiceCode = request.ServiceCode,
            OccurredAtUtc = occurredAtUtc,
            ReceivedAtUtc = now,
            Quantity = request.QuantityDelta,
            Unit = policy.Unit,
            Status = UsageEventStatus.Accepted,
            Source = UsageEventSource.ManualAdjustment,
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { reason = request.Reason, adjustedBy = AdminActorId() }),
        };
        _db.UsageEvents.Add(usageEvent);
        await _db.SaveChangesAsync(ct);

        var summary = await _summaryService.ApplyDeltaAsync(tenantId, request.ServiceCode, occurredAtUtc, request.QuantityDelta, policy, ct);
        await _alertService.CheckThresholdsAsync(tenantId, summary, policy, ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsageManualAdjustment, "UsageEvent", usageEvent.EventId.ToString(),
            tenantId: tenantId, metadata: new { request.ServiceCode, request.QuantityDelta, request.Reason }, ct: ct);

        return Ok(new UsageAdjustmentResponse { EventId = usageEvent.EventId, NewConsumedQuantity = summary.ConsumedQuantity });
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static DateTime ParsePeriodOrDefault(string? period, DateTime nowUtc)
    {
        if (!string.IsNullOrEmpty(period) && DateTime.TryParse(period + "-01", out var parsed))
        {
            return DateTime.SpecifyKind(new DateTime(parsed.Year, parsed.Month, 1), DateTimeKind.Utc);
        }
        return IUsageSummaryService.GetPeriodStartUtc(nowUtc);
    }
}
