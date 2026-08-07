namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 내부 청구서/청구 관리 문서. 전자세금계산서와 동일시하지 않는다 — 금액 산정과 내부 청구 관리까지만 담당.
/// </summary>
public class Invoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string InvoiceNumber { get; set; }
    public Guid TenantId { get; set; }
    public Guid CustomerContractId { get; set; }

    /// <summary>Non-unique — void 후 같은 기간에 새 Draft invoice가 다시 만들어질 수 있다(이력 보존).</summary>
    public Guid BillingPeriodId { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public string Currency { get; set; } = "KRW";

    public decimal SubtotalExcludingVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal OutstandingAmount { get; set; }

    public DateTime? IssuedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<InvoiceLineItem> LineItems { get; set; } = new();
    public List<PaymentRecord> Payments { get; set; } = new();
}
