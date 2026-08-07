using Hubone.Shared.Billing;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>순수 함수 계층(DB 없음) 테스트 — 18개 청구 요구사항 중 2,3,4,15,17을 여기서 검증한다.</summary>
public class BillingCalculationEngineTests
{
    private static readonly BillingPeriodRange Month = new(
        new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));

    private static RateSnapshot Rate(decimal unitPrice, decimal vatRate = 0.10m, string rounding = RoundingPolicy.RoundUp,
        decimal? included = null, decimal? overagePrice = null) => new()
    {
        RateCardVersion = "2026.08-test",
        UnitPriceExcludingVat = unitPrice,
        VatRate = vatRate,
        RoundingRule = rounding,
        IncludedQuantity = included,
        OverageUnitPriceExcludingVat = overagePrice,
    };

    private static ContractLineSnapshot Line(string productCode = "hubone.subscription.base", decimal quantity = 1m,
        decimal? unitPriceOverride = null, decimal? includedOverride = null,
        DateTime? startsOn = null, DateTime? endsOn = null) => new()
    {
        ProductCode = productCode,
        Quantity = quantity,
        UnitPriceOverrideExcludingVat = unitPriceOverride,
        IncludedQuantityOverride = includedOverride,
        StartsOn = startsOn ?? Month.PeriodStartUtc,
        EndsOn = endsOn,
    };

    // ---- 요구사항 2: line item 유형별 정확한 생성 ----

    [Fact]
    public void CalculateRecurringLine_FullMonth_ReturnsFullAmount()
    {
        var result = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(Line(), Rate(100_000m), Month, prorationEnabled: true);

        Assert.Equal(100_000m, result.AmountExcludingVat);
        Assert.Equal(10_000m, result.VatAmount);
        Assert.Equal(110_000m, result.TotalIncludingVat);
    }

    [Fact]
    public void CalculateOneTimeLine_UsesQuantity()
    {
        var line = Line(productCode: "hubone.install.onetime", quantity: 2m);
        var result = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(line, Rate(50_000m), Month, prorationEnabled: false);

        Assert.Equal(100_000m, result.AmountExcludingVat);
    }

    [Fact]
    public void CalculateMeteredLine_ExceedsIncluded_ReturnsUsageLineWithOverageQuantity()
    {
        var result = BillingCalculationEngine.CalculateMeteredLine(Line(includedOverride: 100m), Rate(10m, included: 100m), consumedQuantityInPeriod: 150m);

        Assert.Equal(50m, result.OverageQuantity);
        Assert.Equal(500m, result.AmountExcludingVat);
    }

    // ---- 요구사항 3: included quantity 이내는 초과료 0원 ----

    [Fact]
    public void CalculateMeteredLine_WithinIncluded_ReturnsZeroOverage()
    {
        var result = BillingCalculationEngine.CalculateMeteredLine(Line(includedOverride: 1000m), Rate(10m, included: 1000m), consumedQuantityInPeriod: 500m);

        Assert.Equal(0m, result.OverageQuantity);
        Assert.Equal(0m, result.AmountExcludingVat);
        Assert.Equal(0m, result.TotalIncludingVat);
    }

    // ---- 요구사항 4: 초과분만 overage 단가로 계산 ----

    [Fact]
    public void CalculateMeteredLine_UsesOverageUnitPrice_NotBaseUnitPrice()
    {
        var result = BillingCalculationEngine.CalculateMeteredLine(
            Line(includedOverride: 100m),
            Rate(unitPrice: 10m, included: 100m, overagePrice: 3m),
            consumedQuantityInPeriod: 120m);

        Assert.Equal(20m, result.OverageQuantity);
        Assert.Equal(60m, result.AmountExcludingVat); // 20 * 3, not 20 * 10
    }

    [Fact]
    public void CalculateMeteredLine_NoOverageUnitPrice_FallsBackToBaseUnitPrice()
    {
        var result = BillingCalculationEngine.CalculateMeteredLine(
            Line(includedOverride: 100m),
            Rate(unitPrice: 10m, included: 100m, overagePrice: null),
            consumedQuantityInPeriod: 110m);

        Assert.Equal(100m, result.AmountExcludingVat); // 10 * 10
    }

    // ---- 요구사항 15: decimal 계산 일관 반올림 ----

    [Theory]
    [InlineData(RoundingPolicy.RoundUp, 100.01, 101)]
    [InlineData(RoundingPolicy.RoundDown, 100.99, 100)]
    [InlineData(RoundingPolicy.RoundToNearest, 100.5, 101)]
    [InlineData(RoundingPolicy.None, 100.5, 100.5)]
    public void RoundingPolicy_AppliesConsistently_ForAllRules(string rule, double amount, double expected)
    {
        var result = RoundingPolicy.Apply((decimal)amount, rule);
        Assert.Equal((decimal)expected, result);
    }

    [Fact]
    public void RoundingPolicy_UnknownRule_DefaultsToRoundUp()
    {
        Assert.Equal(11m, RoundingPolicy.Apply(10.1m, "SomeUnknownRule"));
    }

    // ---- 요구사항 17: 계약 중도시작/종료 일할계산 정책 적용 ----

    [Fact]
    public void CalculateRecurringLine_ProrationEnabled_ChargesPartialMonth()
    {
        // 8월 16일 시작, 8월 전체는 31일 → 절반가량만 청구되어야 함
        var midMonthStart = new DateTime(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
        var line = Line(startsOn: midMonthStart);

        var result = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(line, Rate(31_000m, rounding: RoundingPolicy.None), Month, prorationEnabled: true);

        // 31일 중 16일(8/16~8/31 반개구간)치만 청구 = 31000 * 16/31 = 16000
        Assert.Equal(16_000m, result.AmountExcludingVat);
    }

    [Fact]
    public void CalculateRecurringLine_ProrationDisabled_ChargesFullAmountRegardlessOfOverlap()
    {
        var midMonthStart = new DateTime(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
        var line = Line(startsOn: midMonthStart);

        var result = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(line, Rate(100_000m), Month, prorationEnabled: false);

        Assert.Equal(100_000m, result.AmountExcludingVat);
    }

    // ---- Discount ----

    [Fact]
    public void ApplyDiscount_Percentage100_ZerosOutBaseAmount()
    {
        var result = BillingCalculationEngine.ApplyDiscount(100_000m, DiscountKind.Percentage, 100m, RoundingPolicy.RoundUp);
        Assert.Equal(100_000m, result.AmountExcludingVat);
    }

    [Fact]
    public void ApplyDiscount_FixedAmountLargerThanBase_ClampsToBaseAmount()
    {
        var result = BillingCalculationEngine.ApplyDiscount(10_000m, DiscountKind.FixedAmount, 50_000m, RoundingPolicy.RoundUp);
        Assert.Equal(10_000m, result.AmountExcludingVat);
    }

    [Fact]
    public void ApplyDiscount_None_ReturnsZero()
    {
        var result = BillingCalculationEngine.ApplyDiscount(10_000m, DiscountKind.None, null, RoundingPolicy.RoundUp);
        Assert.Equal(0m, result.AmountExcludingVat);
    }

    // ---- 기간 계산: 월경계/짧은 달 보정 ----

    [Fact]
    public void NextPeriodStart_Monthly_ShortFebruary_ClampsAnchorDay()
    {
        var jan31 = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc);
        var next = BillingCalculationEngine.NextPeriodStart(jan31, anchorDay: 31, BillingCycleKind.Monthly);

        Assert.Equal(new DateTime(2026, 2, 28, 0, 0, 0, DateTimeKind.Utc), next); // 2026년은 평년
    }

    [Fact]
    public void NextPeriodStart_Monthly_AfterShortMonth_AnchorDayRecoversInLongerMonth()
    {
        // 2월(28일)에 클램프된 뒤에도, "원래" anchor(31)를 계속 명시적으로 넘겨야 3월엔 31일로 복귀한다
        // — periodStartUtc.Day(28)를 anchor로 잘못 추론하면 영구적으로 28일에 고정되는 버그가 생긴다.
        var feb28 = new DateTime(2026, 2, 28, 0, 0, 0, DateTimeKind.Utc);
        var next = BillingCalculationEngine.NextPeriodStart(feb28, anchorDay: 31, BillingCycleKind.Monthly);

        Assert.Equal(new DateTime(2026, 3, 31, 0, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void NextPeriodStart_Quarterly_AddsThreeMonths()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var next = BillingCalculationEngine.NextPeriodStart(start, anchorDay: 1, BillingCycleKind.Quarterly);
        Assert.Equal(new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void AnchoredPeriodStart_ContractStartsAfterAnchorDay_MovesToNextCycle()
    {
        // anchor=1, 계약은 8/16 시작 → 이번 달 anchor(8/1)는 이미 지났으므로 9/1부터 시작
        var contractStart = new DateTime(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
        var periodStart = BillingCalculationEngine.AnchoredPeriodStart(contractStart, anchorDay: 1, BillingCycleKind.Monthly);

        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), periodStart);
    }
}
