namespace Hubone.ControlPlane.Api.Dto;

public sealed class CreateTenantRequest
{
    public required string Name { get; set; }
}

public sealed class SiteResponse
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string TimeZone { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class TenantResponse
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>운영자 대시보드가 한 화면에 표시할 수 있도록 정리한 tenant 상세 응답.</summary>
public sealed class TenantDetailResponse
{
    public required TenantResponse Tenant { get; set; }
    public required List<SiteResponse> Sites { get; set; }
    public int DeviceCount { get; set; }
    public string? ActivePlanCode { get; set; }
    public string? SubscriptionStatus { get; set; }
    public DateTime? SubscriptionEndsAtUtc { get; set; }
}

public sealed class CreateSiteRequest
{
    public required string Name { get; set; }
    public string? TimeZone { get; set; }
}

public sealed class IssueEnrollmentTokenResponse
{
    /// <summary>평문 토큰 — 이 응답에서 한 번만 반환된다. DB에는 해시만 저장된다.</summary>
    public required string Token { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public Guid SiteId { get; set; }
    public Guid TenantId { get; set; }
}

public class DeviceSummaryResponse
{
    public Guid Id { get; set; }
    public required string DisplayName { get; set; }
    public required string DeviceType { get; set; }
    public required string EnrollmentStatus { get; set; }
    public string? Hostname { get; set; }
    public string? AgentVersion { get; set; }
    public string? CurrentAppVersion { get; set; }
    public string? CurrentChartAppVersion { get; set; }
    public DateTime? LastSeenAtUtc { get; set; }
    public string? LatestHealthStatus { get; set; }

    /// <summary>운영 콘솔이 이 장비 소속 지점으로 바로 진단/원격조치 요청을 만들 수 있도록 요약에도 포함.</summary>
    public Guid SiteId { get; set; }
}

public sealed class DeviceDetailResponse : DeviceSummaryResponse
{
    public Guid TenantId { get; set; }
    public DateTime RegisteredAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public List<string>? LatestErrorCodes { get; set; }
}

public sealed class DeviceHeartbeatResponse
{
    public long Id { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public string? HuboneServiceStatus { get; set; }
    public string? PbxServiceStatus { get; set; }
    public string? DatabaseServiceStatus { get; set; }
    public long? DiskFreeBytes { get; set; }
    public long? MemoryAvailableBytes { get; set; }
    public long? UptimeSeconds { get; set; }
    public string? AgentVersion { get; set; }
    public string? AppVersion { get; set; }
    public required string HealthStatus { get; set; }
    public List<string>? ErrorCodes { get; set; }
    public int? UsageQueueLength { get; set; }
    public DateTime? UsageQueueOldestPendingAtUtc { get; set; }
    public DateTime? UsageLastSyncSuccessAtUtc { get; set; }
}

public sealed class FeatureEntitlementResponse
{
    public required string FeatureCode { get; set; }
    /// <summary>DB에 저장된 원본 on/off (grace/만료 미반영).</summary>
    public bool RawIsEnabled { get; set; }
    /// <summary>현재 시각 기준, grace/만료를 반영한 실제 적용값.</summary>
    public bool EffectiveIsEnabled { get; set; }
    public required string Source { get; set; }
    public DateTime? StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
}

public sealed class TenantEntitlementsResponse
{
    public Guid TenantId { get; set; }
    public required string PlanCode { get; set; }
    /// <summary>Active / Grace / Expired — Shared.EntitlementEvaluator 기준.</summary>
    public required string EvaluatedStatus { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public required List<FeatureEntitlementResponse> Features { get; set; }
}

public sealed class UpdateEntitlementRequest
{
    public bool IsEnabled { get; set; }
    /// <summary>"Plan" | "ManualOverride" | "Beta". 생략 시 ManualOverride.</summary>
    public string? Source { get; set; }
    public DateTime? StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
}

/// <summary>가입병원 목록 화면(카드/표)용 요약 항목.</summary>
public sealed class TenantListItemResponse
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Status { get; set; }
    public int SiteCount { get; set; }
    public int DeviceCount { get; set; }
    public string? ActivePlanCode { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>운영 콘솔 대시보드 첫 화면 요약. 가입병원/병원 서버 수와 미확인 알림 건수만 담는다.</summary>
public sealed class DashboardSummaryResponse
{
    public int TenantCount { get; set; }
    public int ActiveDeviceCount { get; set; }
    public int RevokedDeviceCount { get; set; }

    /// <summary>최근 24시간 heartbeat가 없는 활성 병원 서버 수 — "연락 끊김" 후보.</summary>
    public int StaleDeviceCount { get; set; }

    public int UnacknowledgedUsageAlertCount { get; set; }
    public int UnacknowledgedUpdateAlertCount { get; set; }
    public int UnacknowledgedSupportAlertCount { get; set; }

    public int PendingDiagnosticApprovalCount { get; set; }
    public int PendingRemoteActionApprovalCount { get; set; }
    public int PendingSignupRequestCount { get; set; }

    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
}

public sealed class AuditLogResponse
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public required string ActorType { get; set; }
    public required string ActorId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public required string TargetId { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
