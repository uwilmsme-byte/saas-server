namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// UsageAlert/SupportAlert와 동일한 패턴의 과금 전용 알림. 이 알림이 발생해도 entitlement는 자동으로
/// 바뀌지 않는다 — 실제 기능 제한은 운영자가 AdminContractsController의 restrict 엔드포인트를 호출해야만 반영된다.
/// </summary>
public class BillingAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? CustomerContractId { get; set; }
    public Guid? InvoiceId { get; set; }
    public BillingAlertType AlertType { get; set; }
    public BillingAlertSeverity Severity { get; set; }
    public string DedupeKey { get; set; } = string.Empty;
    public required string Message { get; set; }
    public string? MetadataJson { get; set; }
    public bool Acknowledged { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
