namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 계약의 한 청구 주기. (CustomerContractId, PeriodStartUtc) unique index가 "동일 계약·동일 기간
/// Invoice 중복 생성 금지"의 최종 DB 방어선이다.
/// </summary>
public class BillingPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerContractId { get; set; }
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    public BillingPeriodStatus Status { get; set; } = BillingPeriodStatus.Open;
    public DateTime? CalculatedAtUtc { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public CustomerContract? CustomerContract { get; set; }
}
