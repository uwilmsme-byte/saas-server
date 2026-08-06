namespace Hubone.ControlPlane.Domain.Support;

/// <summary>
/// 4단계 알림. UsageAlert(2단계)/UpdateAlert(3단계)와 같은 이유로 별도 엔터티다 — 이 코드베이스에는
/// 아직 범용 AdminAlert가 없다(README "기존 코드와의 관계/가정" 절 참고). 세 알림 테이블 모두
/// 향후 통합 시 함께 검토해야 한다.
/// </summary>
public class SupportAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public Guid? DiagnosticRequestId { get; set; }
    public Guid? RemoteActionRequestId { get; set; }

    public SupportAlertType AlertType { get; set; }
    public SupportAlertSeverity Severity { get; set; }

    public string? DedupeKey { get; set; }

    public required string Message { get; set; }
    public string? MetadataJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool Acknowledged { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
}
