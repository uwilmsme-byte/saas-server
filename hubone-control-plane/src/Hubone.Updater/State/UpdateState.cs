namespace Hubone.Updater.State;

/// <summary>
/// update-state.json에 그대로 직렬화되는 상태. 전환마다 즉시(원자적으로) 디스크에 기록해야
/// 전원 장애 후 재부팅해도 "마지막으로 확인된 정상 버전"과 "중단된 단계"를 복구할 수 있다.
/// </summary>
public sealed class UpdateState
{
    public Guid? AttemptId { get; set; }
    public Guid? DeploymentId { get; set; }
    public string? FromVersion { get; set; }
    public string? TargetVersion { get; set; }

    /// <summary>Hubone.ControlPlane.Domain.UpdateAttemptStatus 문자열, 또는 "Idle".</summary>
    public string Status { get; set; } = "Idle";

    /// <summary>가장 최근에 정상 동작이 확인된 버전. 복구 시 최종적으로 되돌아갈 안전한 목표.</summary>
    public string? LastKnownGoodVersion { get; set; }

    public string? RollbackReason { get; set; }
    public string? ErrorCode { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool IsIdle => Status == "Idle";
}
