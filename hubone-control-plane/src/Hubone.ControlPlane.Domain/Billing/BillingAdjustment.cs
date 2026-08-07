namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 요금 변경·할인·수동 조정. 확정된(Issued) InvoiceLineItem은 절대 수정하지 않고, 이 엔티티로만
/// credit/debit/waiver를 남긴다.
/// </summary>
public class BillingAdjustment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? InvoiceId { get; set; }
    public BillingAdjustmentType AdjustmentType { get; set; }
    public decimal AmountExcludingVat { get; set; }
    public decimal VatRate { get; set; }
    public required string ReasonCode { get; set; }
    public required string ReasonDescription { get; set; }
    public required string ApprovedByAdminId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Invoice? Invoice { get; set; }
}
