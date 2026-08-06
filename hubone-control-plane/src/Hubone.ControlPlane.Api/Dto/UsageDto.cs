using Hubone.Shared.Dto;

namespace Hubone.ControlPlane.Api.Dto;

/// <summary>
/// 운영자/포털용 서비스별 사용량 요약. Device usage API의 UsageServicePolicyDto(Shared)를
/// 확장해 "추정 비용"까지 포함한다. 추정 비용은 법적 청구 데이터가 아니라는 점을 Estimated 접두로 명시한다.
/// </summary>
public sealed class UsageServiceSummaryResponse
{
    public required UsageServicePolicyDto Policy { get; set; }
    public decimal OverageQuantity { get; set; }

    /// <summary>단순 추정치. 실제 청구서가 아니다 — RateCard가 없으면 null.</summary>
    public decimal? EstimatedOverageCostAmount { get; set; }
    public string? EstimatedOverageCostCurrency { get; set; }
    public string? RateCardVersion { get; set; }
}

public sealed class TenantUsageSummaryResponse
{
    public Guid TenantId { get; set; }
    public DateTime PeriodStartUtc { get; set; }
    public string? PlanCode { get; set; }
    public required List<UsageServiceSummaryResponse> Services { get; set; }
}

public sealed class UsageEventAdminResponse
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public Guid? DeviceId { get; set; }
    public required string ServiceCode { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public DateTime ReceivedAtUtc { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }
    public required string Status { get; set; }
    public required string Source { get; set; }
    public Guid? CorrelationId { get; set; }
}

public sealed class UpdateUsagePolicyRequest
{
    public decimal? IncludedQuantityOverride { get; set; }
    public decimal? HardLimitQuantityOverride { get; set; }
    public bool? OverageAllowedOverride { get; set; }
    public decimal? OfflineEmergencyAllowanceOverride { get; set; }
    public int[]? AlertThresholdPercents { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime? EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
}

public sealed class UsageAlertResponse
{
    public Guid Id { get; set; }
    public string? ServiceCode { get; set; }
    public Guid? DeviceId { get; set; }
    public required string AlertType { get; set; }
    public required string Severity { get; set; }
    public required string Message { get; set; }
    public DateTime? PeriodStartUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool Acknowledged { get; set; }
}

public sealed class UsageAdjustmentRequest
{
    public required string ServiceCode { get; set; }

    /// <summary>양수면 추가 소비량 반영, 음수면 감액 보정. 원장을 직접 수정하지 않고 새 이벤트로 남는다.</summary>
    public decimal QuantityDelta { get; set; }

    public required string Reason { get; set; }
    public DateTime? OccurredAtUtc { get; set; }
}

public sealed class UsageAdjustmentResponse
{
    public Guid EventId { get; set; }
    public decimal NewConsumedQuantity { get; set; }
}

public sealed class IssuePortalApiKeyResponse
{
    public Guid TenantId { get; set; }

    /// <summary>이 응답에서만 평문으로 반환된다.</summary>
    public required string ApiKey { get; set; }
}
