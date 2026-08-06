namespace Hubone.Shared.Dto;

/// <summary>
/// Device usage API 및 Local Agent 로컬(loopback) usage API 공용 계약.
/// MetadataJson에는 절대 환자명/전화번호/메시지 원문/통화 내용을 넣지 않는다 — Local Agent가
/// 이벤트를 만들 때부터 이 규약을 지켜야 하고, 중앙은 검증 없이 그대로 저장하므로 신뢰 경계는
/// Local Agent 쪽에 있다(운영자가 사후 감사로 위반을 발견할 수 있도록 MetadataJson은 짧게 유지 권장).
/// </summary>
public sealed class UsageEventDto
{
    public Guid EventId { get; set; }
    public required string ServiceCode { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }

    /// <summary>"Pending" | "Accepted" | "Rejected" | "Cancelled" — 실패/취소는 과금 소비량에 포함되지 않는다.</summary>
    public required string Status { get; set; }

    public Guid? CorrelationId { get; set; }
    public string MeteringVersion { get; set; } = "1.0";
    public string? MetadataJson { get; set; }
}

public sealed class UsageEventBatchRequest
{
    public required List<UsageEventDto> Events { get; set; }
}

public sealed class UsageEventRejection
{
    public Guid EventId { get; set; }
    public required string ReasonCode { get; set; }
}

public sealed class UsageServicePolicyDto
{
    public required string ServiceCode { get; set; }
    public required string Unit { get; set; }
    public bool IsEnabled { get; set; }
    public decimal IncludedQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }
    public bool OverageAllowed { get; set; }
    public decimal OfflineEmergencyAllowance { get; set; }
    public bool SupportsOfflineAllowance { get; set; }
    public int[] AlertThresholdPercents { get; set; } = Array.Empty<int>();

    /// <summary>이 서비스 사용에 필요한 FeatureCode. Local Agent가 오프라인일 때 entitlement 캐시로 직접 게이팅하기 위함.</summary>
    public string? RequiredFeatureCode { get; set; }

    public decimal ConsumedQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public required string Status { get; set; } // Normal/Warning/LimitReached/Blocked
}

public sealed class UsageEventBatchResponse
{
    public List<Guid> AcceptedEventIds { get; set; } = new();
    public List<Guid> AlreadyExistedEventIds { get; set; } = new();
    public List<UsageEventRejection> Rejected { get; set; } = new();
    public List<UsageServicePolicyDto> PolicySummary { get; set; } = new();
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
}

public sealed class UsagePolicyResponse
{
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
    public DateTime PeriodStartUtc { get; set; }
    public List<UsageServicePolicyDto> Services { get; set; } = new();
}

/// <summary>
/// Control Plane API의 POST /api/devices/usage-authorizations 요청 본문과,
/// Local Agent의 로컬 POST /local/usage/authorize 요청 본문이 동일한 형태를 쓴다.
/// </summary>
public sealed class UsageAuthorizationRequest
{
    public required string ServiceCode { get; set; }
    public decimal RequestedQuantity { get; set; }
    public Guid? CorrelationId { get; set; }
}

public sealed class UsageAuthorizationResponse
{
    public Guid AuthorizationId { get; set; }
    public required string Decision { get; set; } // Approved/ApprovedOffline/Denied/RequiresApproval
    public decimal ApprovedQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public string? ReasonCode { get; set; }
    public bool IsOfflineDecision { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

/// <summary>실제 사용 성공/실패/취소를 보고한다. 성공만 UsageEvent의 확정 소비량에 반영된다.</summary>
public sealed class UsageCompletionRequest
{
    public decimal ActualQuantity { get; set; }

    /// <summary>"Succeeded" | "Failed" | "Cancelled".</summary>
    public required string Outcome { get; set; }

    public DateTime? OccurredAtUtc { get; set; }
    public Guid? CorrelationId { get; set; }
}

public sealed class UsageCompletionResponse
{
    public Guid EventId { get; set; }
    public required string Status { get; set; }
}
