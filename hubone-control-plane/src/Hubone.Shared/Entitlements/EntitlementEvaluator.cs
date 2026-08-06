namespace Hubone.Shared.Entitlements;

public enum EvaluatedEntitlementStatus
{
    Active,
    Grace,
    Expired,
}

public sealed record EntitlementEvaluationResult(
    EvaluatedEntitlementStatus Status,
    IReadOnlyDictionary<string, bool> EffectiveFeatures);

/// <summary>
/// entitlement 만료/grace period/핵심 기능 강제 활성 규칙을 담은 순수 함수 계층.
/// Control Plane API(발급 시)와 Local Agent(오프라인 캐시 재평가 시) 양쪽에서 동일하게 사용해
/// 판단 로직이 두 곳에서 따로 구현되어 어긋나는 것을 막는다.
/// </summary>
public static class EntitlementEvaluator
{
    /// <summary>
    /// 기준 시각(<paramref name="expiresAtUtc"/>) 이전은 Active, 이후 grace 기간까지는 Grace,
    /// 그 이후는 Expired. Expired에서는 core.local_operations를 제외한 모든 기능이 꺼진다.
    /// core.local_operations는 어떤 상태에서도 항상 true.
    /// </summary>
    public static EntitlementEvaluationResult Evaluate(
        IReadOnlyDictionary<string, bool> rawFeatures,
        DateTime expiresAtUtc,
        TimeSpan gracePeriod,
        DateTime nowUtc)
    {
        if (gracePeriod < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(gracePeriod), "Grace period must not be negative.");
        }

        var graceEndsAtUtc = expiresAtUtc + gracePeriod;
        var status = nowUtc <= expiresAtUtc
            ? EvaluatedEntitlementStatus.Active
            : nowUtc <= graceEndsAtUtc
                ? EvaluatedEntitlementStatus.Grace
                : EvaluatedEntitlementStatus.Expired;

        var effective = new Dictionary<string, bool>(rawFeatures.Count + 1);
        foreach (var (code, enabled) in rawFeatures)
        {
            effective[code] = status != EvaluatedEntitlementStatus.Expired && enabled;
        }

        // 어떤 경로로 들어오든 마지막에 core 기능을 강제로 켠다 — 상위 규칙이 실수로 꺼도 안전.
        effective[FeatureCodes.CoreLocalOperations] = true;

        return new EntitlementEvaluationResult(status, effective);
    }

    /// <summary>서명된 payload 자체(IssuedAt/ExpiresAt/Features)로부터 바로 평가한다.</summary>
    public static EntitlementEvaluationResult Evaluate(
        EntitlementPayload payload,
        TimeSpan gracePeriod,
        DateTime nowUtc)
        => Evaluate(payload.Features, payload.ExpiresAtUtc, gracePeriod, nowUtc);
}
