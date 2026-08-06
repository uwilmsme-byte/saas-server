using Hubone.Shared.Updates;

namespace Hubone.Shared.Dto;

public sealed class UpdateExecutionPolicyDto
{
    /// <summary>지금 다운로드/준비를 시작해도 되는가 (maintenance window와 무관).</summary>
    public bool AllowDownloadNow { get; set; }

    /// <summary>지금 실제 전환(current 링크 교체)을 해도 되는가 — window/승인 조건을 모두 반영한 최종 판단.</summary>
    public bool AllowInstallNow { get; set; }

    public string MaintenanceWindowStartLocalTime { get; set; } = "03:00";
    public string MaintenanceWindowEndLocalTime { get; set; } = "05:00";
    public string[] AllowedDaysOfWeek { get; set; } = Array.Empty<string>();

    public bool RequireNoActiveCalls { get; set; } = true;
    public int MaxDeferralDays { get; set; } = 7;
}

public sealed class DeviceUpdateCommandDto
{
    public Guid CommandId { get; set; }

    /// <summary>"CheckNow" | "InstallNow".</summary>
    public required string CommandType { get; set; }
}

/// <summary>GET /api/devices/update-plan 응답. 배정된 plan이 없으면 HasPlan=false + 이유만 담긴다.</summary>
public sealed class UpdatePlanResponse
{
    public bool HasPlan { get; set; }
    public string? NoPlanReason { get; set; }

    public Guid? DeviceId { get; set; }
    public Guid? AttemptId { get; set; }
    public Guid? DeploymentId { get; set; }
    public string? TargetVersion { get; set; }

    /// <summary>짧은 유효기간의 presigned URL. 실패 시 재조회하면 새 URL을 받는다.</summary>
    public string? ArtifactUrl { get; set; }
    public DateTime? ArtifactUrlExpiresAtUtc { get; set; }

    public ReleaseManifest? Manifest { get; set; }
    public string? ManifestSignatureBase64 { get; set; }
    public UpdateExecutionPolicyDto? ExecutionPolicy { get; set; }

    public List<DeviceUpdateCommandDto> PendingCommands { get; set; } = new();
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>진행 중간 상태 보고. 완료/실패/롤백은 complete로 별도 보고한다.</summary>
public sealed class UpdateAttemptProgressRequest
{
    /// <summary>UpdateAttemptStatus 문자열.</summary>
    public required string Status { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessageSafe { get; set; }
}

public sealed class UpdateAttemptCompleteRequest
{
    /// <summary>"Succeeded" | "RolledBack" | "Failed".</summary>
    public required string Status { get; set; }
    public string? RollbackReason { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessageSafe { get; set; }
    public string? InstalledVersion { get; set; }
}
