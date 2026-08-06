using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public sealed class UsageEventIngestionService : IUsageEventIngestionService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IUsagePolicyResolver _policyResolver;
    private readonly IUsageSummaryService _summaryService;
    private readonly IUsageAlertService _alertService;
    private readonly IAuditLogService _auditLog;
    private readonly ILogger<UsageEventIngestionService> _logger;

    public UsageEventIngestionService(
        ControlPlaneDbContext db,
        IUsagePolicyResolver policyResolver,
        IUsageSummaryService summaryService,
        IUsageAlertService alertService,
        IAuditLogService auditLog,
        ILogger<UsageEventIngestionService> logger)
    {
        _db = db;
        _policyResolver = policyResolver;
        _summaryService = summaryService;
        _alertService = alertService;
        _auditLog = auditLog;
        _logger = logger;
    }

    public async Task<UsageEventBatchResponse> IngestAsync(
        Guid tenantId, Guid siteId, Guid deviceId, UsageEventBatchRequest request, CancellationToken ct = default)
    {
        var response = new UsageEventBatchResponse();
        var now = DateTime.UtcNow;
        var touchedServiceCodes = new HashSet<string>();
        var catalogCache = new Dictionary<string, UsageServiceCatalog?>();

        // 배치 전체를 하나의 트랜잭션으로 묶어, 반복 호출로 한도를 우회할 수 없도록 한다.
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        foreach (var dto in request.Events)
        {
            if (await _db.UsageEvents.AnyAsync(e => e.EventId == dto.EventId, ct))
            {
                response.AlreadyExistedEventIds.Add(dto.EventId);
                continue;
            }

            if (!catalogCache.TryGetValue(dto.ServiceCode, out var catalog))
            {
                catalog = await _policyResolver.GetCatalogEntryAsync(dto.ServiceCode, ct);
                catalogCache[dto.ServiceCode] = catalog;
            }

            if (catalog is null)
            {
                response.Rejected.Add(new UsageEventRejection { EventId = dto.EventId, ReasonCode = "SERVICE_CODE_UNKNOWN" });
                _logger.LogWarning("Usage event {EventId} rejected: unknown service code {ServiceCode}.", dto.EventId, dto.ServiceCode);
                continue;
            }

            if (!Enum.TryParse<UsageEventStatus>(dto.Status, ignoreCase: true, out var status))
            {
                response.Rejected.Add(new UsageEventRejection { EventId = dto.EventId, ReasonCode = "STATUS_INVALID" });
                continue;
            }

            var entity = new UsageEvent
            {
                EventId = dto.EventId,
                TenantId = tenantId,
                SiteId = siteId,
                DeviceId = deviceId,
                ServiceCode = dto.ServiceCode,
                OccurredAtUtc = dto.OccurredAtUtc,
                ReceivedAtUtc = now,
                Quantity = dto.Quantity,
                Unit = dto.Unit,
                Status = status,
                Source = UsageEventSource.LocalAgent,
                CorrelationId = dto.CorrelationId,
                MeteringVersion = dto.MeteringVersion,
                MetadataJson = dto.MetadataJson,
            };
            _db.UsageEvents.Add(entity);
            response.AcceptedEventIds.Add(dto.EventId);
            touchedServiceCodes.Add(dto.ServiceCode);

            if (status == UsageEventStatus.Accepted)
            {
                var policy = await _policyResolver.ResolveAsync(tenantId, dto.ServiceCode, now, ct);
                if (policy is not null)
                {
                    var summary = await _summaryService.ApplyDeltaAsync(tenantId, dto.ServiceCode, dto.OccurredAtUtc, dto.Quantity, policy, ct);
                    await _alertService.CheckThresholdsAsync(tenantId, summary, policy, ct);
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        foreach (var rejection in response.Rejected)
        {
            await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.UsageEventPermanentlyRejected,
                "UsageEvent", rejection.EventId.ToString(), tenantId: tenantId, deviceId: deviceId,
                metadata: new { rejection.ReasonCode }, ct: ct);
        }

        var summaryTargets = touchedServiceCodes.Count > 0
            ? touchedServiceCodes
            : (await _policyResolver.ResolveAllAsync(tenantId, now, ct)).Select(p => p.ServiceCode).ToHashSet();

        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);
        foreach (var serviceCode in summaryTargets)
        {
            var policy = await _policyResolver.ResolveAsync(tenantId, serviceCode, now, ct);
            if (policy is null)
            {
                continue;
            }
            var summary = await _summaryService.GetOrCreateAsync(tenantId, serviceCode, periodStart, policy, ct);
            response.PolicySummary.Add(ToDto(policy, summary));
        }

        response.ServerTimeUtc = now;
        return response;
    }

    public static UsageServicePolicyDto ToDto(UsagePolicySnapshot policy, UsageMonthlySummary summary) => new()
    {
        ServiceCode = policy.ServiceCode,
        Unit = policy.Unit,
        IsEnabled = policy.IsEnabled,
        IncludedQuantity = policy.IncludedQuantity,
        HardLimitQuantity = policy.HardLimitQuantity,
        OverageAllowed = policy.OverageAllowed,
        OfflineEmergencyAllowance = policy.OfflineEmergencyAllowance,
        SupportsOfflineAllowance = policy.SupportsOfflineAllowance,
        AlertThresholdPercents = policy.AlertThresholdPercents,
        RequiredFeatureCode = policy.RequiredFeatureCode,
        ConsumedQuantity = summary.ConsumedQuantity,
        RemainingQuantity = summary.RemainingQuantity,
        Status = summary.Status.ToString(),
    };
}
