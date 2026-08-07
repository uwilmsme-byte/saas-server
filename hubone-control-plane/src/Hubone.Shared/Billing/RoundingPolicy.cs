namespace Hubone.Shared.Billing;

/// <summary>
/// RateCardItem.RoundingRule 문자열을 실제 반올림 연산으로 적용한다. KRW는 정수 통화이므로
/// 청구서 라인 합계 시점에 항상 원 단위 정수로 맞춘다(decimal(18,2)에 저장되지만 소수부는 항상 .00).
/// </summary>
public static class RoundingPolicy
{
    public const string RoundUp = "RoundUp";
    public const string RoundDown = "RoundDown";
    public const string RoundToNearest = "RoundToNearest";
    public const string None = "None";

    public static decimal Apply(decimal amount, string? rule)
    {
        return rule switch
        {
            RoundDown => Math.Floor(amount),
            RoundToNearest => Math.Round(amount, 0, MidpointRounding.AwayFromZero),
            None => amount,
            // RoundUp을 포함해 알 수 없는/누락된 규칙은 안전한 기본값(RoundUp)으로 처리한다.
            _ => Math.Ceiling(amount),
        };
    }
}
