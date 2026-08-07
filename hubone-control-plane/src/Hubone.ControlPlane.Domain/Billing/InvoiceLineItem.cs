namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 청구서 상세 한 줄. Invoice가 Issued 상태로 전이된 후에는 절대 수정하지 않는다
/// — 이 라인을 쓰는 코드 경로는 BillingCalculationService.CalculateDraftInvoiceAsync 하나뿐이며,
/// 그 메서드는 BillingPeriod.Status가 Open/Draft가 아니면 즉시 차단한다.
/// </summary>
public class InvoiceLineItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public InvoiceLineType LineType { get; set; }
    public required string ProductCode { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }
    public decimal UnitPriceExcludingVat { get; set; }
    public decimal LineAmountExcludingVat { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }

    public DateTime? UsagePeriodStartUtc { get; set; }
    public DateTime? UsagePeriodEndUtc { get; set; }

    public string? SourceReferenceType { get; set; }
    public string? SourceReferenceId { get; set; }

    /// <summary>계산 시점의 RateCard.Version 스냅샷 — 이후 가격표가 바뀌어도 이 라인 금액은 불변.</summary>
    public required string RateCardVersion { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Invoice? Invoice { get; set; }
}
