namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 운영자가 기록하는 입금 확인. 카드번호/계좌번호 등 민감정보는 저장하지 않는다
/// (PG 실제 연동 전까지는 IPaymentProvider의 ManualPaymentProvider 구현체가 이 테이블만으로 Paid 여부를 판단한다).
/// </summary>
public class PaymentRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAtUtc { get; set; }
    public string? ReferenceNumber { get; set; }
    public required string RecordedByAdminId { get; set; }
    public string? NotesInternal { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Invoice? Invoice { get; set; }
}
