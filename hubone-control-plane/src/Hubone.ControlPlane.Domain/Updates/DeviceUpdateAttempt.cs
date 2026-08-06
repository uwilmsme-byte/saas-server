namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>
/// 장비별 실제 업데이트 시도 이력. 상세 로그 원문은 여기 저장하지 않는다 — 안전한 오류 코드와
/// 상태 전이만 남기고, 상세 로그는 향후 진단 로그 번들 기능(사용자 승인형)으로 연결한다.
/// </summary>
public class DeviceUpdateAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeploymentId { get; set; }
    public Guid DeviceId { get; set; }

    public string? FromVersion { get; set; }
    public required string TargetVersion { get; set; }

    public UpdateAttemptStatus Status { get; set; } = UpdateAttemptStatus.Pending;

    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public string? RollbackReason { get; set; }
    public string? ErrorCode { get; set; }

    /// <summary>환자 데이터/비밀값이 섞이지 않았음을 이름으로도 드러내기 위한 필드 — 안전한 요약 메시지만.</summary>
    public string? ErrorMessageSafe { get; set; }

    public Guid? DiagnosticsBundleId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public static readonly HashSet<UpdateAttemptStatus> TerminalStatuses = new()
    {
        UpdateAttemptStatus.Succeeded,
        UpdateAttemptStatus.RolledBack,
        UpdateAttemptStatus.Failed,
        UpdateAttemptStatus.Cancelled,
        UpdateAttemptStatus.PreflightFailed,
    };

    public bool IsTerminal => TerminalStatuses.Contains(Status);
}
