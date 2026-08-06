namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 사용량 관련 알림. 1단계에는 범용 AdminAlert가 없어 이번 단계에서 별도 엔터티로 둔다
/// (README에 기록: 향후 범용 AdminAlert가 생기면 통합 검토).
/// </summary>
public class UsageAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public string? ServiceCode { get; set; }

    public UsageAlertType AlertType { get; set; }
    public UsageAlertSeverity Severity { get; set; }

    /// <summary>임계치 알림(50/80/100%)의 경우 중복 발송 방지를 위한 키. 예: "80" 또는 null.</summary>
    public string? DedupeKey { get; set; }

    /// <summary>알림이 어떤 billing period에 대한 것인지 (월별 임계치 알림의 중복 방지 범위).</summary>
    public DateTime? PeriodStartUtc { get; set; }

    public required string Message { get; set; }
    public string? MetadataJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool Acknowledged { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
}
