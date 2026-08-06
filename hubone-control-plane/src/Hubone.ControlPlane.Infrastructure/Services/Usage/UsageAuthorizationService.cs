using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

/// <summary>
/// 온라인 경로(중앙 API에 직접 연결된 상태)의 사용 전 판단 + 완료/취소 처리.
/// 판단 규칙 자체는 Hubone.Shared.Usage.UsageAuthorizationEvaluator를 그대로 쓴다 —
/// Local Agent의 오프라인 판단과 동일한 규칙을 공유한다.
/// </summary>
public sealed class UsageAuthorizationService : IUsageAuthorizationService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IUsagePolicyResolver _policyResolver;
    private readonly IUsageSummaryService _summaryService;
    private readonly IUsageAlertService _alertService;
    private readonly IAuditLogService _auditLog;
    private readonly UsageEntitlementGate _entitlementGate;
    private readonly ControlPlaneOptions _options;

    public UsageAuthorizationService(
        ControlPlaneDbContext db,
        IUsagePolicyResolver policyResolver,
        IUsageSummaryService summaryService,
        IUsageAlertService alertService,
        IAuditLogService auditLog,
        UsageEntitlementGate entitlementGate,
        IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _policyResolver = policyResolver;
        _summaryService = summaryService;
        _alertService = alertService;
        _auditLog = auditLog;
        _entitlementGate = entitlementGate;
        _options = options.Value;
    }

    public async Task<(UsageAuthorization Record, UsageAuthorizationResult Result)> AuthorizeAsync(
        Guid tenantId, Guid siteId, Guid deviceId, UsageAuthorizationRequest request, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        var catalog = await _policyResolver.GetCatalogEntryAsync(request.ServiceCode, ct)
            ?? throw new UsageServiceUnknownException(request.ServiceCode);

        var policy = await _policyResolver.ResolveAsync(tenantId, request.ServiceCode, now, ct)
            ?? throw new UsageServiceUnknownException(request.ServiceCode);

        var entitlementActive = await _entitlementGate.IsFeatureActiveAsync(tenantId, catalog.RequiredFeatureCode, now, ct);

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);
        var summary = await _summaryService.GetOrCreateAsync(tenantId, request.ServiceCode, periodStart, policy, ct);

        var result = UsageAuthorizationEvaluator.Evaluate(
            request.ServiceCode,
            isCoreLocalOperations: false,
            entitlementActive,
            policy,
            summary.ConsumedQuantity,
            request.RequestedQuantity,
            isOnlineDecision: true);

        var record = new UsageAuthorization
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            ServiceCode = request.ServiceCode,
            RequestedQuantity = request.RequestedQuantity,
            ApprovedQuantity = result.ApprovedQuantity,
            Decision = result.Decision,
            ReasonCode = result.ReasonCode,
            IsOfflineDecision = false,
            CorrelationId = request.CorrelationId,
            ExpiresAtUtc = now.AddMinutes(_options.UsageAuthorizationTtlMinutes),
        };
        _db.UsageAuthorizations.Add(record);
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (result.ReasonCode == UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceExceeded)
        {
            await _alertService.RaiseOfflineEmergencyAllowanceExceededAsync(tenantId, deviceId, request.ServiceCode, ct);
            await _auditLog.LogAsync(ActorType.System, "usage-authorization-service", AuditActions.UsageOfflineEmergencyAllowanceExceeded,
                "UsageAuthorization", record.AuthorizationId.ToString(), tenantId: tenantId, deviceId: deviceId, ct: ct);
        }

        return (record, result);
    }

    public async Task<UsageCompletionResponse> CompleteAsync(
        Guid tenantId, Guid siteId, Guid deviceId, Guid authorizationId, UsageCompletionRequest request, CancellationToken ct = default)
    {
        var authorization = await _db.UsageAuthorizations
            .FirstOrDefaultAsync(a => a.AuthorizationId == authorizationId && a.TenantId == tenantId && a.DeviceId == deviceId, ct)
            ?? throw new UsageAuthorizationNotFoundException(authorizationId);

        if (authorization.CompletedAtUtc.HasValue && authorization.ResultingUsageEventId.HasValue)
        {
            // 이미 완료 처리된 authorization의 재전송(idempotent) — 새 이벤트를 또 만들지 않는다.
            var existingEvent = await _db.UsageEvents.FirstOrDefaultAsync(e => e.Id == authorization.ResultingUsageEventId, ct);
            return new UsageCompletionResponse { EventId = existingEvent?.EventId ?? Guid.Empty, Status = existingEvent?.Status.ToString() ?? "Unknown" };
        }

        var status = request.Outcome.Equals("Succeeded", StringComparison.OrdinalIgnoreCase)
            ? UsageEventStatus.Accepted
            : request.Outcome.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)
                ? UsageEventStatus.Cancelled
                : UsageEventStatus.Rejected; // Failed 및 그 외 값은 모두 미과금 Rejected로 취급

        var now = DateTime.UtcNow;
        var occurredAtUtc = request.OccurredAtUtc ?? now;

        var usageEvent = new UsageEvent
        {
            EventId = Guid.NewGuid(),
            TenantId = tenantId,
            SiteId = siteId,
            DeviceId = deviceId,
            ServiceCode = authorization.ServiceCode,
            OccurredAtUtc = occurredAtUtc,
            ReceivedAtUtc = now,
            Quantity = request.ActualQuantity,
            Unit = (await _policyResolver.GetCatalogEntryAsync(authorization.ServiceCode, ct))?.Unit ?? "unit",
            Status = status,
            Source = UsageEventSource.ServerIntegration,
            CorrelationId = authorization.CorrelationId ?? request.CorrelationId,
            MetadataJson = null,
        };

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        _db.UsageEvents.Add(usageEvent);

        if (status == UsageEventStatus.Accepted)
        {
            var policy = await _policyResolver.ResolveAsync(tenantId, authorization.ServiceCode, now, ct);
            if (policy is not null)
            {
                var summary = await _summaryService.ApplyDeltaAsync(tenantId, authorization.ServiceCode, occurredAtUtc, request.ActualQuantity, policy, ct);
                await _alertService.CheckThresholdsAsync(tenantId, summary, policy, ct);
            }
        }

        authorization.CompletedAtUtc = now;
        authorization.ResultingUsageEventId = usageEvent.Id;

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new UsageCompletionResponse { EventId = usageEvent.EventId, Status = usageEvent.Status.ToString() };
    }

    public async Task<UsageCompletionResponse> CancelAsync(
        Guid tenantId, Guid siteId, Guid deviceId, Guid authorizationId, string? reason, CancellationToken ct = default)
    {
        var exists = await _db.UsageAuthorizations
            .AnyAsync(a => a.AuthorizationId == authorizationId && a.TenantId == tenantId && a.DeviceId == deviceId, ct);
        if (!exists)
        {
            throw new UsageAuthorizationNotFoundException(authorizationId);
        }

        return await CompleteAsync(tenantId, siteId, deviceId, authorizationId, new UsageCompletionRequest
        {
            ActualQuantity = 0,
            Outcome = "Cancelled",
        }, ct);
    }
}
