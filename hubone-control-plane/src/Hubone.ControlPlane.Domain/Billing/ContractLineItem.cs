namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 계약에 포함된 상품 한 줄. 초기멤버/베타/장기계약 할인은 여기 override로 처리한다
/// — 코드에 특정 병원 이름을 하드코딩하지 않는다.
/// </summary>
public class ContractLineItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerContractId { get; set; }
    public required string ProductCode { get; set; }
    public decimal Quantity { get; set; } = 1m;
    public ContractLineBillingType BillingType { get; set; }

    public decimal? UnitPriceOverrideExcludingVat { get; set; }
    public decimal? IncludedQuantityOverride { get; set; }

    public DiscountType DiscountType { get; set; } = DiscountType.None;
    public decimal? DiscountValue { get; set; }

    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public CustomerContract? CustomerContract { get; set; }
}
