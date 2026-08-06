using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Hubone.Shared.Usage;
using Hubone.Shared.Util;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hubone.LocalAgent.Usage;

/// <summary>
/// "/local/usage/authorize"와 "/local/usage/report"의 실제 판단/기록 로직.
/// 온라인이면 중앙에 직접 물어 최신 소비량 기준으로 판단하고, 실패하면 캐시된 policy +
/// 로컬 큐의 미확정 소비량으로 Hubone.Shared.Usage.UsageAuthorizationEvaluator를 통해 오프라인 판단한다.
/// 완료 보고는 온라인/오프라인 관계없이 항상 로컬 큐를 거쳐 중앙에 동기화된다 — 그래야
/// "인터넷이 잠깐 끊긴 순간의 완료 보고"도 유실 없이 재시도될 수 있다.
/// </summary>
public sealed class LocalUsageAuthorizationService
{
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly EntitlementCacheStore _entitlementCacheStore;
    private readonly LocalUsagePolicyCacheStore _policyCacheStore;
    private readonly UsageQueueStore _queueStore;
    private readonly LocalAgentOptions _options;
    private readonly ILogger<LocalUsageAuthorizationService> _logger;

    public LocalUsageAuthorizationService(
        ControlPlaneApiClient apiClient,
        DeviceCredentialStore credentialStore,
        EntitlementCacheStore entitlementCacheStore,
        LocalUsagePolicyCacheStore policyCacheStore,
        UsageQueueStore queueStore,
        IOptions<LocalAgentOptions> options,
        ILogger<LocalUsageAuthorizationService> logger)
    {
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _entitlementCacheStore = entitlementCacheStore;
        _policyCacheStore = policyCacheStore;
        _queueStore = queueStore;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<UsageAuthorizationResponse> AuthorizeAsync(UsageAuthorizationRequest request, CancellationToken ct)
    {
        var credential = _credentialStore.Load();
        var cachedPolicy = _policyCacheStore.Load();
        var servicePolicy = cachedPolicy?.Services.FirstOrDefault(s => s.ServiceCode == request.ServiceCode);
        var unit = servicePolicy?.Unit ?? "unit";

        if (credential is null)
        {
            return DenyLocally(request.ServiceCode, unit, "DEVICE_NOT_ENROLLED");
        }

        // 1) 온라인 우선: 짧은 타임아웃 안에 중앙이 최신 소비량으로 판단해주면 그 결과를 그대로 쓴다.
        try
        {
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

            var central = await _apiClient.CreateUsageAuthorizationAsync(credential.DeviceId, credential.Credential, request, linkedCts.Token);

            await _queueStore.SavePendingAuthorizationAsync(
                new PendingAuthorization(central.AuthorizationId, request.ServiceCode, unit, IsOfflineDecision: false, central.ExpiresAtUtc), ct);

            return central;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or ControlPlaneApiException)
        {
            _logger.LogWarning(ex,
                "Online usage authorization unavailable for {ServiceCode}; falling back to offline evaluation. errorCode={ErrorCode}",
                request.ServiceCode, HuboneErrorCodes.CentralApiUnreachable);
        }

        // 2) 오프라인 폴백: 캐시된 policy + 로컬 큐의 미확정 소비량.
        if (servicePolicy is null)
        {
            return DenyLocally(request.ServiceCode, unit, "NO_CACHED_USAGE_POLICY");
        }

        var entitlementActive = IsEntitlementActiveOffline(servicePolicy.RequiredFeatureCode);

        var snapshot = new UsagePolicySnapshot
        {
            ServiceCode = request.ServiceCode,
            Unit = unit,
            IsEnabled = servicePolicy.IsEnabled,
            IncludedQuantity = servicePolicy.IncludedQuantity,
            HardLimitQuantity = servicePolicy.HardLimitQuantity,
            OverageAllowed = servicePolicy.OverageAllowed,
            OfflineEmergencyAllowance = servicePolicy.OfflineEmergencyAllowance,
            SupportsOfflineAllowance = servicePolicy.SupportsOfflineAllowance,
            AlertThresholdPercents = servicePolicy.AlertThresholdPercents,
            RequiredFeatureCode = servicePolicy.RequiredFeatureCode,
        };

        var periodStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var localUnconfirmed = await _queueStore.SumUnconfirmedForPeriodAsync(request.ServiceCode, periodStart, ct);
        var consumedEstimate = servicePolicy.ConsumedQuantity + localUnconfirmed;

        var result = UsageAuthorizationEvaluator.Evaluate(
            request.ServiceCode, isCoreLocalOperations: false, entitlementActive, snapshot,
            consumedEstimate, request.RequestedQuantity, isOnlineDecision: false);

        var authorizationId = Guid.NewGuid();
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(_options.LocalUsageAuthorizationTtlMinutes);
        await _queueStore.SavePendingAuthorizationAsync(
            new PendingAuthorization(authorizationId, request.ServiceCode, unit, IsOfflineDecision: true, expiresAtUtc), ct);

        if (result.ReasonCode == UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceExceeded)
        {
            _logger.LogWarning(
                "Offline emergency allowance exceeded for {ServiceCode}. errorCode={ErrorCode}",
                request.ServiceCode, HuboneErrorCodes.UsageServiceCodeUnknown);
        }

        return new UsageAuthorizationResponse
        {
            AuthorizationId = authorizationId,
            Decision = result.Decision.ToString(),
            ApprovedQuantity = result.ApprovedQuantity,
            RemainingQuantity = result.RemainingIncludedQuantity,
            ReasonCode = result.ReasonCode,
            IsOfflineDecision = true,
            ExpiresAtUtc = expiresAtUtc,
        };
    }

    /// <summary>
    /// 실제 사용 성공/실패/취소를 로컬에 기록한다. 항상 로컬 큐를 거치며(온라인/오프라인 무관),
    /// 같은 authorizationId로 여러 번 호출돼도(HTTP 재시도 등) 결정적 EventId로 인해 한 번만 반영된다.
    /// </summary>
    public async Task<UsageCompletionResponse> ReportAsync(Guid authorizationId, UsageCompletionRequest request, CancellationToken ct)
    {
        var pending = await _queueStore.GetPendingAuthorizationAsync(authorizationId, ct);
        if (pending is null)
        {
            throw new LocalUsageAuthorizationNotFoundException(authorizationId);
        }

        var status = request.Outcome switch
        {
            "Succeeded" => "Accepted",
            "Cancelled" => "Cancelled",
            _ => "Rejected", // Failed 및 알 수 없는 값은 모두 미과금 Rejected로 취급
        };
        var countsTowardConsumption = status == "Accepted";

        // authorizationId로부터 결정적으로 파생 — 같은 authorizationId에 대한 재시도 report가
        // 서로 다른 EventId를 만들어 중복 청구되는 것을 원천 차단한다.
        var eventId = DeterministicGuid.FromName("hubone-usage-report", authorizationId.ToString());

        var item = new UsageQueueItem(
            eventId, pending.ServiceCode, request.OccurredAtUtc ?? DateTime.UtcNow, request.ActualQuantity, pending.Unit,
            status, authorizationId, MetadataJson: null, Attempts: 0, NextRetryAtUtc: null, CreatedAtUtc: DateTime.UtcNow);

        var enqueued = await _queueStore.TryEnqueueAsync(item, countsTowardConsumption, ct);
        if (!enqueued)
        {
            _logger.LogError(
                "Failed to enqueue usage report for authorization {AuthorizationId} — local queue is full. errorCode={ErrorCode}",
                authorizationId, HuboneErrorCodes.UsageQueuePersistenceFailure);
        }

        return new UsageCompletionResponse { EventId = eventId, Status = status };
    }

    private bool IsEntitlementActiveOffline(string? requiredFeatureCode)
    {
        if (requiredFeatureCode is null)
        {
            return true;
        }

        var signed = _entitlementCacheStore.LoadVerified();
        if (signed is null)
        {
            // 신뢰 가능한 entitlement 정보가 없으면 유료 기능은 보수적으로 거부한다 — core.local_operations는 무관.
            return false;
        }

        var evaluation = EntitlementEvaluator.Evaluate(signed.Payload, TimeSpan.FromDays(_options.GracePeriodDays), DateTime.UtcNow);
        return evaluation.EffectiveFeatures.TryGetValue(requiredFeatureCode, out var active) && active;
    }

    private static UsageAuthorizationResponse DenyLocally(string serviceCode, string unit, string reasonCode) => new()
    {
        AuthorizationId = Guid.NewGuid(),
        Decision = UsageAuthorizationDecision.Denied.ToString(),
        ApprovedQuantity = 0,
        RemainingQuantity = 0,
        ReasonCode = reasonCode,
        IsOfflineDecision = true,
        ExpiresAtUtc = DateTime.UtcNow,
    };
}

public sealed class LocalUsageAuthorizationNotFoundException : Exception
{
    public LocalUsageAuthorizationNotFoundException(Guid authorizationId)
        : base($"No pending local usage authorization found for {authorizationId} (expired or never issued by this agent).")
    {
    }
}
