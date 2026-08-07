namespace Hubone.ControlPlane.Domain;

/// <summary>
/// 정액제/종량제/월정액+종량제 하이브리드는 전부 <see cref="PlanBillingType.Standard"/> 하나로 표현한다 —
/// MonthlyPriceKrw가 0/null이면 순수 종량제, 0보다 크면 정액 또는(플랜 기본값에 포함 수량 제한이 있으면)
/// 하이브리드가 된다. 종량 부분의 실제 계산은 UsagePlanAllowance(포함 수량)+RateCard(초과분 단가)가
/// 기존에 이미 담당한다 — Plan은 그 위에 "월 정액료가 얼마인가"만 얹는다.
/// </summary>
public enum PlanBillingType
{
    Standard,
    TimeLimitedDemo,
}

public enum PlanStatus
{
    Draft,
    Active,
    Retired,
}

public class Plan
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Subscription.PlanCode / UsagePlanAllowance.PlanCode와 연결되는 키. 대소문자 구분 없이 유일.</summary>
    public required string PlanCode { get; set; }

    public required string DisplayName { get; set; }

    public PlanBillingType BillingType { get; set; } = PlanBillingType.Standard;

    /// <summary>원 단위 월 정액료. Standard에서 0/null이면 순수 종량제, TimeLimitedDemo는 보통 0.</summary>
    public decimal? MonthlyPriceKrw { get; set; }

    /// <summary>TimeLimitedDemo 전용 — 구독 배정 시 이 값으로 EndsAtUtc를 자동 계산한다.</summary>
    public int? DemoDurationDays { get; set; }

    public PlanStatus Status { get; set; } = PlanStatus.Draft;

    public string? Description { get; set; }

    /// <summary>운영 콘솔 목록/가입 포털 노출 순서.</summary>
    public int SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
