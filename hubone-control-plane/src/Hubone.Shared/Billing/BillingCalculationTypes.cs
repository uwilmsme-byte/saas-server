namespace Hubone.Shared.Billing;

/// <summary>ContractLineItem에서 계산에 필요한 값만 뽑아낸 스냅샷 — DB 접근 없이 순수 계산이 가능하도록.</summary>
public sealed class ContractLineSnapshot
{
    public required string ProductCode { get; init; }
    public decimal Quantity { get; init; } = 1m;
    public decimal? UnitPriceOverrideExcludingVat { get; init; }
    public decimal? IncludedQuantityOverride { get; init; }
    public DateTime StartsOn { get; init; }
    public DateTime? EndsOn { get; init; }
}

/// <summary>RateCardItem에서 계산에 필요한 값만 뽑아낸 스냅샷.</summary>
public sealed class RateSnapshot
{
    public required string RateCardVersion { get; init; }
    public decimal UnitPriceExcludingVat { get; init; }
    public decimal VatRate { get; init; }
    public string RoundingRule { get; init; } = RoundingPolicy.RoundUp;
    public decimal? IncludedQuantity { get; init; }
    public decimal? OverageUnitPriceExcludingVat { get; init; }
}

/// <summary>Recurring/OneTime 한 줄의 계산 결과. 세 금액은 항상 decimal(18,2) 원 단위 정수.</summary>
public readonly record struct LineAmountResult(
    decimal AmountExcludingVat,
    decimal VatAmount,
    decimal TotalIncludingVat);

/// <summary>Metered(종량) 한 줄의 계산 결과. OverageQuantity==0이면 호출자는 라인 자체를 만들지 않는다.</summary>
public readonly record struct MeteredLineResult(
    decimal OverageQuantity,
    decimal AmountExcludingVat,
    decimal VatAmount,
    decimal TotalIncludingVat);

/// <summary>할인 라인 계산 결과. AmountExcludingVat이 0이면 호출자는 Discount 라인을 만들지 않는다.</summary>
public readonly record struct DiscountResult(decimal AmountExcludingVat);

/// <summary>청구 주기 하나의 [시작, 끝) 반개구간.</summary>
public readonly record struct BillingPeriodRange(DateTime PeriodStartUtc, DateTime PeriodEndUtc);

/// <summary>
/// Hubone.Shared는 Domain을 참조하지 않으므로(EntitlementEvaluator 등 기존 패턴과 동일),
/// Domain.DiscountType/BillingCycle과 1:1 대응하는 값만 별도로 갖는다 — Infrastructure가 매핑한다.
/// </summary>
public enum DiscountKind
{
    None,
    FixedAmount,
    Percentage
}

public enum BillingCycleKind
{
    Monthly,
    Quarterly,
    Yearly
}
