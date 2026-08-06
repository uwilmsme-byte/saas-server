namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>
/// 업데이트 관련 알림. 2단계의 UsageAlert와 같은 이유로 별도 엔터티다 — 아직 범용 AdminAlert가
/// 없어서다(README에 기록). 향후 통합 시 두 테이블을 함께 검토해야 한다.
/// </summary>
public class UpdateAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public Guid? DeviceUpdateAttemptId { get; set; }

    public UpdateAlertType AlertType { get; set; }
    public UpdateAlertSeverity Severity { get; set; }

    /// <summary>반복 알림 중복 방지 키 (예: attemptId, 또는 날짜).</summary>
    public string? DedupeKey { get; set; }

    public required string Message { get; set; }
    public string? MetadataJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool Acknowledged { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
}
