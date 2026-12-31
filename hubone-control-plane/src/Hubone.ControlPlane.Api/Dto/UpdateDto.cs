namespace Hubone.ControlPlane.Api.Dto;

public sealed class CreateReleaseFormRequest
{
    public required IFormFile Artifact { get; set; }
    public required string Product { get; set; }
    public required string Version { get; set; }

    /// <summary>"Beta" | "Stable".</summary>
    public required string Channel { get; set; }

    public string? ReleaseNotes { get; set; }
    public string? MinimumSupportedVersion { get; set; }
    public int MinimumDatabaseSchemaVersion { get; set; }
    public int MaximumDatabaseSchemaVersion { get; set; }
    public bool RollbackCompatible { get; set; } = true;
    public int HealthCheckTimeoutSeconds { get; set; } = 180;

    /// <summary>쉼표로 구분. 비어있으면 "/healthz,/readyz" 기본값.</summary>
    public string? HealthCheckRequiredEndpoints { get; set; }
}

public sealed class CreateChartAppReleaseFormRequest
{
    public required IFormFile Manifest { get; set; }
    public required IFormFile Signature { get; set; }
    public required IFormFile Artifact { get; set; }
    public required string Channel { get; set; }
}

public sealed class ChartAppReleaseResponse
{
    public required string Version { get; set; }
    public required string ManifestBase64 { get; set; }
    public required string SignatureBase64 { get; set; }
    public required string ArtifactUrl { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public sealed class SoftwareReleaseResponse
{
    public Guid Id { get; set; }
    public required string Product { get; set; }
    public required string Version { get; set; }
    public required string Channel { get; set; }
    public required string Status { get; set; }
    public string? ReleaseNotes { get; set; }
    public required string ArtifactSha256 { get; set; }
    public long ArtifactSizeBytes { get; set; }
    public string? MinimumSupportedVersion { get; set; }
    public bool IsRollbackCompatible { get; set; }
    public int MinimumDatabaseSchemaVersion { get; set; }
    public int MaximumDatabaseSchemaVersion { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class CreateDeploymentRequest
{
    public Guid ReleaseId { get; set; }

    /// <summary>"Device" | "UpdateRing" | "Tenant".</summary>
    public required string TargetType { get; set; }
    public Guid TargetId { get; set; }

    /// <summary>"Manual" | "Scheduled" | "Auto". 생략 시 Manual.</summary>
    public string? Mode { get; set; }
    public DateTime? ScheduledAtUtc { get; set; }
}

public sealed class DeploymentResponse
{
    public Guid Id { get; set; }
    public Guid ReleaseId { get; set; }
    public string? ReleaseVersion { get; set; }
    public required string TargetType { get; set; }
    public Guid TargetId { get; set; }
    public required string RequestedBy { get; set; }
    public required string Mode { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime? ScheduledAtUtc { get; set; }
    public required string Status { get; set; }

    /// <summary>이 배포 대상 장비 중 성공/실패/진행중 건수 요약 (운영자 화면용).</summary>
    public int SucceededCount { get; set; }
    public int FailedCount { get; set; }
    public int InProgressCount { get; set; }
}

public sealed class DeviceUpdatePolicyResponse
{
    public Guid DeviceId { get; set; }
    public Guid UpdateRingId { get; set; }
    public string? UpdateRingName { get; set; }
    public bool AutoUpdateEnabled { get; set; }
    public required string MaintenanceWindowStartLocalTime { get; set; }
    public required string MaintenanceWindowEndLocalTime { get; set; }
    public string[] AllowedDaysOfWeek { get; set; } = Array.Empty<string>();
    public bool RequireManualApproval { get; set; }
    public int MaxDeferralDays { get; set; }
}

public sealed class UpdateDeviceUpdatePolicyRequest
{
    public Guid UpdateRingId { get; set; }
    public bool AutoUpdateEnabled { get; set; }
    public string MaintenanceWindowStartLocalTime { get; set; } = "03:00";
    public string MaintenanceWindowEndLocalTime { get; set; } = "05:00";
    public string[]? AllowedDaysOfWeek { get; set; }
    public bool RequireManualApproval { get; set; } = true;
    public int MaxDeferralDays { get; set; } = 7;
}

public sealed class DeviceUpdateAttemptResponse
{
    public Guid Id { get; set; }
    public Guid DeploymentId { get; set; }
    public string? FromVersion { get; set; }
    public required string TargetVersion { get; set; }
    public required string Status { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? RollbackReason { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessageSafe { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class DeviceUpdateSummaryResponse
{
    public Guid DeviceId { get; set; }
    public string? CurrentVersion { get; set; }
    public string? UpdateRingName { get; set; }
    public DeviceUpdateAttemptResponse? LastSuccessfulAttempt { get; set; }
    public DeviceUpdateAttemptResponse? LastFailedAttempt { get; set; }
    public DeviceUpdateAttemptResponse? ActiveAttempt { get; set; }
}

public sealed class IssueDeviceUpdateCommandResponse
{
    public Guid CommandId { get; set; }
    public required string Status { get; set; }
}
