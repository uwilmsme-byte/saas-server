namespace Hubone.Shared.Billing;

/// <summary>
/// 청구 금액 계산의 순수 함수 계층. DB/시간(DateTime.UtcNow)에 접근하지 않으며, 모든 입력은
/// 호출자(Infrastructure의 BillingCalculationService/BillingWorker)가 스냅샷으로 주입한다.
/// 전부 decimal 연산이며 float/double은 사용하지 않는다.
/// </summary>
public static class BillingCalculationEngine
{
    /// <summary>
    /// 정기구독/일회성 한 줄 계산. proration이 켜져 있고 라인이 이 기간의 일부만 겹치면
    /// 겹치는 일수 비율만큼 금액을 줄인다. 반올림은 최종 금액 산출 시 딱 한 번만 적용한다.
    /// </summary>
    public static LineAmountResult CalculateRecurringOrOneTimeLine(
        ContractLineSnapshot line,
        RateSnapshot rate,
        BillingPeriodRange period,
        bool prorationEnabled)
    {
        var baseUnitPrice = line.UnitPriceOverrideExcludingVat ?? rate.UnitPriceExcludingVat;
        var rawAmount = baseUnitPrice * line.Quantity;

        if (prorationEnabled)
        {
            var effectiveStart = line.StartsOn > period.PeriodStartUtc ? line.StartsOn : period.PeriodStartUtc;
            var effectiveEnd = line.EndsOn.HasValue && line.EndsOn.Value < period.PeriodEndUtc
                ? line.EndsOn.Value
                : period.PeriodEndUtc;

            var periodDays = (decimal)(period.PeriodEndUtc - period.PeriodStartUtc).TotalDays;
            var overlapDays = effectiveEnd > effectiveStart
                ? (decimal)(effectiveEnd - effectiveStart).TotalDays
                : 0m;

            if (periodDays > 0 && overlapDays < periodDays)
            {
                rawAmount = rawAmount * overlapDays / periodDays;
            }
        }

        var amount = RoundingPolicy.Apply(rawAmount, rate.RoundingRule);
        var vat = RoundingPolicy.Apply(amount * rate.VatRate, rate.RoundingRule);
        return new LineAmountResult(amount, vat, amount + vat);
    }

    /// <summary>
    /// 종량(Metered) 한 줄 계산. included quantity를 먼저 차감하고 초과분만 과금한다.
    /// consumedQuantityInPeriod는 호출자가 이미 Accepted UsageEvent만 합산한 값이어야 한다.
    /// </summary>
    public static MeteredLineResult CalculateMeteredLine(
        ContractLineSnapshot line,
        RateSnapshot rate,
        decimal consumedQuantityInPeriod)
    {
        var included = line.IncludedQuantityOverride ?? rate.IncludedQuantity ?? 0m;
        var overageQuantity = Math.Max(0m, consumedQuantityInPeriod - included);

        if (overageQuantity == 0m)
        {
            return new MeteredLineResult(0m, 0m, 0m, 0m);
        }

        var overageUnitPrice = rate.OverageUnitPriceExcludingVat ?? rate.UnitPriceExcludingVat;
        var rawAmount = overageQuantity * overageUnitPrice;
        var amount = RoundingPolicy.Apply(rawAmount, rate.RoundingRule);
        var vat = RoundingPolicy.Apply(amount * rate.VatRate, rate.RoundingRule);
        return new MeteredLineResult(overageQuantity, amount, vat, amount + vat);
    }

    /// <summary>
    /// 할인 라인 계산. 원본 라인 금액은 절대 바꾸지 않고, 별도 음수 Discount 라인으로 반영할 금액만 돌려준다.
    /// FixedAmount는 원본 금액을 넘지 않도록 clamp한다(음수 순금액 라인이 되지 않도록).
    /// </summary>
    public static DiscountResult ApplyDiscount(
        decimal baseAmountExcludingVat,
        DiscountKind discountType,
        decimal? discountValue,
        string roundingRule)
    {
        if (discountType == DiscountKind.None || discountValue is null || discountValue <= 0m || baseAmountExcludingVat <= 0m)
        {
            return new DiscountResult(0m);
        }

        var discountAmount = discountType switch
        {
            DiscountKind.FixedAmount => Math.Min(discountValue.Value, baseAmountExcludingVat),
            DiscountKind.Percentage => RoundingPolicy.Apply(baseAmountExcludingVat * (discountValue.Value / 100m), roundingRule),
            _ => 0m,
        };

        discountAmount = Math.Min(discountAmount, baseAmountExcludingVat);
        return new DiscountResult(discountAmount);
    }

    /// <summary>
    /// 계약 시작일(anchor 기준으로 보정된) 기준 첫 청구 주기의 시작일. 짧은 달(2월 등)에서는
    /// anchorDay가 해당 월 일수를 넘지 않도록 자동 보정한다. 항상 DateTimeKind.Utc로 반환.
    /// </summary>
    public static DateTime AnchoredPeriodStart(DateTime contractStartsOnUtc, int anchorDay, BillingCycleKind cycle)
    {
        var y = contractStartsOnUtc.Year;
        var m = contractStartsOnUtc.Month;
        var day = Math.Clamp(anchorDay, 1, DateTime.DaysInMonth(y, m));
        var candidate = new DateTime(y, m, day, 0, 0, 0, DateTimeKind.Utc);

        // 계약 시작일이 이번 달 anchor보다 늦으면 다음 주기부터 시작한다.
        if (candidate < contractStartsOnUtc.Date)
        {
            candidate = NextPeriodStart(candidate, anchorDay, cycle);
        }

        return candidate;
    }

    /// <summary>
    /// 주어진 기간 시작일 다음 주기의 시작일. anchorDay는 항상 계약의 "원래" anchor day를 명시적으로
    /// 받는다 — 짧은 달(2월 등)에서 클램프된 날짜(예: 28일)를 다음 호출의 anchor로 잘못 재사용하면
    /// anchor day가 영구적으로 줄어드는 버그가 생기므로, periodStartUtc.Day를 anchor로 추론하지 않는다.
    /// </summary>
    public static DateTime NextPeriodStart(DateTime periodStartUtc, int anchorDay, BillingCycleKind cycle)
    {
        var monthsToAdd = cycle switch
        {
            BillingCycleKind.Monthly => 1,
            BillingCycleKind.Quarterly => 3,
            BillingCycleKind.Yearly => 12,
            _ => 1,
        };

        var next = periodStartUtc.AddMonths(monthsToAdd);
        var clampedDay = Math.Clamp(anchorDay, 1, DateTime.DaysInMonth(next.Year, next.Month));
        return new DateTime(next.Year, next.Month, clampedDay, 0, 0, 0, DateTimeKind.Utc);
    }
}
