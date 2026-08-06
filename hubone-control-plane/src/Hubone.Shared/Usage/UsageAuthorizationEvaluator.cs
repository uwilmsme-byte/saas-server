namespace Hubone.Shared.Usage;

public enum UsageAuthorizationDecision
{
    Approved,
    ApprovedOffline,
    Denied,
    RequiresApproval,
}

/// <summary>
/// 한 서비스에 대한 "현재 적용 중인" 정책 스냅샷. Plan 기본값 + TenantUsagePolicy override가
/// 이미 합쳐진 값이어야 한다 (병합 자체는 Infrastructure의 UsagePolicyResolver가 담당).
/// Local Agent는 이 스냅샷을 GET /api/devices/usage-policy로 받아 그대로 캐시해 오프라인 때 재사용한다.
/// </summary>
public sealed class UsagePolicySnapshot
{
    public required string ServiceCode { get; set; }
    public required string Unit { get; set; }
    public bool IsEnabled { get; set; } = true;
    public decimal IncludedQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }
    public bool OverageAllowed { get; set; }
    public decimal OfflineEmergencyAllowance { get; set; }

    /// <summary>
    /// false면 이 서비스는 오프라인 상태에서 절대 승인되지 않는다 — 잔여 포함량이 남아있어도 마찬가지다.
    /// "중앙을 통해 대신 결제/중계되는" 서비스(예: 중앙이 대납하는 클라우드 AI 호출)에 대해 false로
    /// 설정해, 접속이 끊긴 동안에는 사용을 아예 허용하지 않도록 강제하기 위한 필드.
    /// 병원이 자체 API key로 직접 호출하는 경우는애초에 이 authorization을 거치지 않으므로 영향받지 않는다.
    /// </summary>
    public bool SupportsOfflineAllowance { get; set; }

    public int[] AlertThresholdPercents { get; set; } = { 50, 80, 100 };

    /// <summary>이 서비스 사용에 필요한 FeatureCode. Local Agent 오프라인 게이팅용.</summary>
    public string? RequiredFeatureCode { get; set; }
}

public sealed record UsageAuthorizationResult(
    UsageAuthorizationDecision Decision,
    string? ReasonCode,
    decimal ApprovedQuantity,
    decimal RemainingIncludedQuantity,
    bool IsOfflineDecision);

public static class UsageAuthorizationReasonCodes
{
    public const string CoreOperationAlwaysAllowed = "CORE_OPERATION_ALWAYS_ALLOWED";
    public const string EntitlementInactive = "ENTITLEMENT_INACTIVE";
    public const string ServiceDisabled = "SERVICE_DISABLED";
    public const string WithinIncludedQuantity = "WITHIN_INCLUDED_QUANTITY";
    public const string OverageApproved = "OVERAGE_APPROVED";
    public const string IncludedExceededNoOverage = "INCLUDED_QUANTITY_EXCEEDED_NO_OVERAGE";
    public const string HardLimitExceededRequiresApproval = "HARD_LIMIT_EXCEEDED_REQUIRES_APPROVAL";
    public const string HardLimitExceededDenied = "HARD_LIMIT_EXCEEDED_DENIED";
    public const string OfflineWithinIncludedQuantity = "OFFLINE_WITHIN_INCLUDED_QUANTITY";
    public const string OfflineEmergencyAllowanceUsed = "OFFLINE_EMERGENCY_ALLOWANCE_USED";
    public const string OfflineEmergencyAllowanceExceeded = "OFFLINE_EMERGENCY_ALLOWANCE_EXCEEDED";
    public const string OfflineNotSupportedForService = "OFFLINE_NOT_SUPPORTED_FOR_SERVICE";
}

/// <summary>
/// 사용 전 허용 여부 판단 순수 함수. Control Plane API(온라인, 서버가 authoritative한 소비량 보유)와
/// Local Agent(오프라인, 마지막 동기화된 소비량 + 로컬 미전송분 기준)가 동일한 로직을 공유한다.
/// 이 함수는 DB/파일/네트워크에 전혀 접근하지 않는다 — 호출부가 필요한 값을 모두 인자로 넘긴다.
/// </summary>
public static class UsageAuthorizationEvaluator
{
    public static UsageAuthorizationResult Evaluate(
        string serviceCode,
        bool isCoreLocalOperations,
        bool entitlementFeatureActive,
        UsagePolicySnapshot policy,
        decimal consumedQuantityThisPeriod,
        decimal requestedQuantity,
        bool isOnlineDecision)
    {
        if (isCoreLocalOperations)
        {
            // 이 경로로 core.local_operations가 넘어올 일은 없어야 하지만, 방어적으로 항상 허용한다.
            return new UsageAuthorizationResult(
                UsageAuthorizationDecision.Approved, UsageAuthorizationReasonCodes.CoreOperationAlwaysAllowed,
                requestedQuantity, decimal.MaxValue, IsOfflineDecision: false);
        }

        if (!entitlementFeatureActive)
        {
            return Denied(UsageAuthorizationReasonCodes.EntitlementInactive, policy, consumedQuantityThisPeriod, isOnlineDecision);
        }

        if (!policy.IsEnabled)
        {
            return Denied(UsageAuthorizationReasonCodes.ServiceDisabled, policy, consumedQuantityThisPeriod, isOnlineDecision);
        }

        var remainingIncluded = policy.IncludedQuantity - consumedQuantityThisPeriod;

        if (!isOnlineDecision)
        {
            // 중앙을 통해 대신 결제/중계되는 서비스는 접속이 끊기면 잔여 포함량과 무관하게 무조건 거부한다.
            if (!policy.SupportsOfflineAllowance)
            {
                return Denied(UsageAuthorizationReasonCodes.OfflineNotSupportedForService, policy, consumedQuantityThisPeriod, isOnlineDecision: false);
            }

            if (requestedQuantity <= Math.Max(remainingIncluded, 0))
            {
                return new UsageAuthorizationResult(
                    UsageAuthorizationDecision.ApprovedOffline, UsageAuthorizationReasonCodes.OfflineWithinIncludedQuantity,
                    requestedQuantity, remainingIncluded - requestedQuantity, IsOfflineDecision: true);
            }

            var offlineEmergencyUsedSoFar = Math.Max(0, -remainingIncluded);
            if (offlineEmergencyUsedSoFar + requestedQuantity <= policy.OfflineEmergencyAllowance)
            {
                return new UsageAuthorizationResult(
                    UsageAuthorizationDecision.ApprovedOffline, UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceUsed,
                    requestedQuantity, remainingIncluded - requestedQuantity, IsOfflineDecision: true);
            }

            return Denied(UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceExceeded, policy, consumedQuantityThisPeriod, isOnlineDecision: false);
        }

        // 온라인 판단: included → (overage 허용 시) hard limit까지 → hard limit 초과 시 정책에 따라 거부/승인대기.
        var newTotal = consumedQuantityThisPeriod + requestedQuantity;

        if (newTotal <= policy.IncludedQuantity)
        {
            return new UsageAuthorizationResult(
                UsageAuthorizationDecision.Approved, UsageAuthorizationReasonCodes.WithinIncludedQuantity,
                requestedQuantity, remainingIncluded - requestedQuantity, IsOfflineDecision: false);
        }

        if (!policy.OverageAllowed)
        {
            return Denied(UsageAuthorizationReasonCodes.IncludedExceededNoOverage, policy, consumedQuantityThisPeriod, isOnlineDecision: true);
        }

        if (policy.HardLimitQuantity.HasValue && newTotal > policy.HardLimitQuantity.Value)
        {
            return new UsageAuthorizationResult(
                UsageAuthorizationDecision.RequiresApproval, UsageAuthorizationReasonCodes.HardLimitExceededRequiresApproval,
                ApprovedQuantity: 0, RemainingIncludedQuantity: Math.Max(remainingIncluded, 0), IsOfflineDecision: false);
        }

        return new UsageAuthorizationResult(
            UsageAuthorizationDecision.Approved, UsageAuthorizationReasonCodes.OverageApproved,
            requestedQuantity, remainingIncluded - requestedQuantity, IsOfflineDecision: false);
    }

    private static UsageAuthorizationResult Denied(string reason, UsagePolicySnapshot policy, decimal consumed, bool isOnlineDecision)
        => new(UsageAuthorizationDecision.Denied, reason, 0, Math.Max(policy.IncludedQuantity - consumed, 0), isOnlineDecision);
}
