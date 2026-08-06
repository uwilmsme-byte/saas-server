using Hubone.Shared.Entitlements;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class EntitlementEvaluatorTests
{
    private static Dictionary<string, bool> AllFeaturesEnabled() =>
        FeatureCodes.All.ToDictionary(code => code, _ => true);

    [Fact]
    public void WithinActivePeriod_SubscriptionFeaturesAreEnabled()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var expiresAtUtc = now.AddDays(10);

        var result = EntitlementEvaluator.Evaluate(AllFeaturesEnabled(), expiresAtUtc, TimeSpan.FromDays(30), now);

        Assert.Equal(EvaluatedEntitlementStatus.Active, result.Status);
        Assert.True(result.EffectiveFeatures[FeatureCodes.RemoteUpdates]);
    }

    [Fact]
    public void WithinGracePeriod_SubscriptionFeaturesRemainEnabled()
    {
        var expiresAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var gracePeriod = TimeSpan.FromDays(30);
        var now = expiresAtUtc.AddDays(15); // 만료 후 15일 — 30일 grace 안쪽

        var result = EntitlementEvaluator.Evaluate(AllFeaturesEnabled(), expiresAtUtc, gracePeriod, now);

        Assert.Equal(EvaluatedEntitlementStatus.Grace, result.Status);
        Assert.True(result.EffectiveFeatures[FeatureCodes.AiCloudFeatures]);
        Assert.True(result.EffectiveFeatures[FeatureCodes.Multilingual]);
    }

    [Fact]
    public void AfterGracePeriod_SubscriptionFeaturesAreDisabled()
    {
        var expiresAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var gracePeriod = TimeSpan.FromDays(30);
        var now = expiresAtUtc.AddDays(31); // grace 종료 이후

        var result = EntitlementEvaluator.Evaluate(AllFeaturesEnabled(), expiresAtUtc, gracePeriod, now);

        Assert.Equal(EvaluatedEntitlementStatus.Expired, result.Status);
        Assert.False(result.EffectiveFeatures[FeatureCodes.AiCloudFeatures]);
        Assert.False(result.EffectiveFeatures[FeatureCodes.RemoteUpdates]);
        Assert.False(result.EffectiveFeatures[FeatureCodes.Multilingual]);
    }

    [Theory]
    [InlineData(0)]   // Active
    [InlineData(15)]  // Grace
    [InlineData(45)]  // Expired
    public void CoreLocalOperations_IsAlwaysEnabled_RegardlessOfStatus(int daysAfterExpiry)
    {
        var expiresAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var now = expiresAtUtc.AddDays(daysAfterExpiry);

        var result = EntitlementEvaluator.Evaluate(AllFeaturesEnabled(), expiresAtUtc, TimeSpan.FromDays(30), now);

        Assert.True(result.EffectiveFeatures[FeatureCodes.CoreLocalOperations]);
    }

    [Fact]
    public void CoreLocalOperations_IsForcedTrueEvenIfRawMapDisablesIt()
    {
        var raw = AllFeaturesEnabled();
        raw[FeatureCodes.CoreLocalOperations] = false; // 실수/버그로 꺼졌다고 가정해도

        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var result = EntitlementEvaluator.Evaluate(raw, now.AddDays(-100), TimeSpan.FromDays(30), now); // 이미 완전히 만료

        Assert.Equal(EvaluatedEntitlementStatus.Expired, result.Status);
        Assert.True(result.EffectiveFeatures[FeatureCodes.CoreLocalOperations]);
    }
}
