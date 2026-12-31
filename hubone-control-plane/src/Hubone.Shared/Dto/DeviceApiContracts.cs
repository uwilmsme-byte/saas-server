namespace Hubone.Shared.Dto;

/// <summary>
/// Device API(로컬 에이전트 ↔ 중앙 API) 요청/응답 계약.
/// Api와 LocalAgent가 같은 타입을 참조해 필드가 어긋나지 않도록 Shared에 둔다.
/// </summary>
public sealed class EnrollRequest
{
    public required string EnrollmentToken { get; set; }
    public required string Hostname { get; set; }
    public string? OsDescription { get; set; }
    public string? AgentVersion { get; set; }

    /// <summary>"Server" | "WindowsClient".</summary>
    public required string DeviceType { get; set; }
    public string? DisplayName { get; set; }
}

public sealed class EnrollResponse
{
    public Guid DeviceId { get; set; }
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }

    /// <summary>이 응답에서 딱 한 번만 평문으로 반환된다. Local Agent는 즉시 안전한 위치에 저장해야 한다.</summary>
    public required string DeviceCredential { get; set; }
    public required string EnrollmentStatus { get; set; }
}

public sealed class HeartbeatRequest
{
    public string? HuboneServiceStatus { get; set; }
    public string? PbxServiceStatus { get; set; }
    public string? DatabaseServiceStatus { get; set; }

    public long? DiskFreeBytes { get; set; }
    public long? MemoryAvailableBytes { get; set; }
    public long? UptimeSeconds { get; set; }

    public string? AgentVersion { get; set; }
    public string? AppVersion { get; set; }
    public string? ChartAppVersion { get; set; }

    /// <summary>"Healthy" | "Warning" | "Critical".</summary>
    public string HealthStatus { get; set; } = "Healthy";

    public List<string>? ErrorCodes { get; set; }

    /// <summary>2단계 추가: Local Agent 사용량 큐 요약. 큐가 없거나 비어있으면 모두 null/0.</summary>
    public int? UsageQueueLength { get; set; }
    public DateTime? UsageQueueOldestPendingAtUtc { get; set; }
    public DateTime? UsageLastSyncSuccessAtUtc { get; set; }
}

public sealed class HeartbeatResponse
{
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// 비민감 운영 설정. 향후 업데이트 정책/기능 플래그 확장 지점.
/// 환자 데이터, 비밀값은 절대 포함하지 않는다.
/// </summary>
public sealed class DeviceConfigResponse
{
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
    public int HeartbeatIntervalSeconds { get; set; }
    public int EntitlementRefreshIntervalSeconds { get; set; }
    public int GracePeriodDays { get; set; }
}
