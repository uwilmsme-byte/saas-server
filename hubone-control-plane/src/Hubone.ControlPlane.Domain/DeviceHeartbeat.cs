namespace Hubone.ControlPlane.Domain;

/// <summary>
/// 장비 상태 요약 스냅샷. 환자명/전화번호/메시지 본문/진료 데이터/통화 내용은
/// 절대 포함하지 않는다 (필드 목록 자체가 그런 값을 담을 수 없도록 설계).
/// </summary>
public class DeviceHeartbeat
{
    public long Id { get; set; }
    public Guid DeviceId { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;

    public string? HuboneServiceStatus { get; set; }
    public string? PbxServiceStatus { get; set; }
    public string? DatabaseServiceStatus { get; set; }

    public long? DiskFreeBytes { get; set; }
    public long? MemoryAvailableBytes { get; set; }
    public long? UptimeSeconds { get; set; }

    public string? AgentVersion { get; set; }
    public string? AppVersion { get; set; }

    public HealthStatus HealthStatus { get; set; } = HealthStatus.Healthy;

    /// <summary>최근 오류 코드 요약 (예: ["PBX_UNIT_INACTIVE","DISK_LOW"]) — JSON 배열 문자열.</summary>
    public string? ErrorCodesJson { get; set; }

    /// <summary>Local Agent 사용량 큐 요약 (2단계 추가) — 큐 길이/가장 오래된 미전송 시각/마지막 동기화 성공 시각.</summary>
    public int? UsageQueueLength { get; set; }
    public DateTime? UsageQueueOldestPendingAtUtc { get; set; }
    public DateTime? UsageLastSyncSuccessAtUtc { get; set; }

    public Device? Device { get; set; }
}
