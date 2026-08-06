namespace Hubone.Shared.Dto;

/// <summary>
/// Local Agent(중앙과 HTTP로 통신) ↔ Updater(파일 교체 실행) 사이의 로컬 파일 기반 인계 계약.
/// 서로 다른 systemd 서비스이므로 네트워크/IPC 대신 공유 디렉터리의 JSON 파일로 느슨하게 연결한다 —
/// Updater는 device credential을 전혀 갖지 않아도 되고(파일만 읽고 쓰면 됨), Local Agent만 중앙과 통신한다.
/// </summary>
public static class UpdateHandoffFileNames
{
    public const string Plan = "update-plan.json";
    public const string Progress = "update-progress.json";
}

/// <summary>
/// Updater가 진행 상태가 바뀔 때마다 기록하는 파일. Local Agent가 이 파일을 관찰해
/// 변경분을 중앙(progress/complete API)으로 전달한다.
/// </summary>
public sealed class UpdateProgressState
{
    public Guid AttemptId { get; set; }

    /// <summary>UpdateAttemptStatus 문자열.</summary>
    public required string Status { get; set; }

    public string? ErrorCode { get; set; }
    public string? ErrorMessageSafe { get; set; }
    public string? RollbackReason { get; set; }
    public string? InstalledVersion { get; set; }

    /// <summary>true면 이 상태가 최종 결과다 — Local Agent는 progress가 아니라 complete API를 호출해야 한다.</summary>
    public bool IsTerminal { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
