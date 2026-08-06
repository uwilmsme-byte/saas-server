using Hubone.Shared.Usage;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageAuthorizationEvaluatorTests
{
    private static UsagePolicySnapshot Policy(
        decimal included = 1000, decimal? hardLimit = 2000, bool overageAllowed = true,
        decimal offlineAllowance = 50, bool supportsOffline = true, bool isEnabled = true) => new()
    {
        ServiceCode = "messaging.sms.count",
        Unit = "count",
        IsEnabled = isEnabled,
        IncludedQuantity = included,
        HardLimitQuantity = hardLimit,
        OverageAllowed = overageAllowed,
        OfflineEmergencyAllowance = offlineAllowance,
        SupportsOfflineAllowance = supportsOffline,
    };

    [Fact]
    public void EntitlementInactive_IsDenied()
    {
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: false,
            Policy(), consumedQuantityThisPeriod: 0, requestedQuantity: 1, isOnlineDecision: true);

        Assert.Equal(UsageAuthorizationDecision.Denied, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.EntitlementInactive, result.ReasonCode);
    }

    [Fact]
    public void WithinIncludedQuantity_IsApproved()
    {
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            Policy(included: 1000), consumedQuantityThisPeriod: 500, requestedQuantity: 100, isOnlineDecision: true);

        Assert.Equal(UsageAuthorizationDecision.Approved, result.Decision);
        Assert.Equal(100, result.ApprovedQuantity);
    }

    [Fact]
    public void ExceedsIncludedQuantity_WithoutOverage_IsDenied()
    {
        var policy = Policy(included: 1000, overageAllowed: false);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 1000, requestedQuantity: 1, isOnlineDecision: true);

        Assert.Equal(UsageAuthorizationDecision.Denied, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.IncludedExceededNoOverage, result.ReasonCode);
    }

    [Fact]
    public void ExceedsHardLimit_RequiresApproval()
    {
        var policy = Policy(included: 1000, hardLimit: 1500, overageAllowed: true);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 1490, requestedQuantity: 50, isOnlineDecision: true);

        Assert.Equal(UsageAuthorizationDecision.RequiresApproval, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.HardLimitExceededRequiresApproval, result.ReasonCode);
        Assert.Equal(0, result.ApprovedQuantity);
    }

    [Fact]
    public void OverageWithinHardLimit_IsApproved()
    {
        var policy = Policy(included: 1000, hardLimit: 1500, overageAllowed: true);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 1000, requestedQuantity: 200, isOnlineDecision: true);

        Assert.Equal(UsageAuthorizationDecision.Approved, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.OverageApproved, result.ReasonCode);
    }

    [Fact]
    public void Offline_WithinEmergencyAllowance_IsApprovedOffline()
    {
        var policy = Policy(included: 1000, offlineAllowance: 50, supportsOffline: true);
        // 이미 포함량을 다 쓴 상태(consumed=1000)에서 30건 추가 요청 -> emergency allowance(50) 안쪽.
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 1000, requestedQuantity: 30, isOnlineDecision: false);

        Assert.Equal(UsageAuthorizationDecision.ApprovedOffline, result.Decision);
        Assert.True(result.IsOfflineDecision);
    }

    [Fact]
    public void Offline_ExceedsEmergencyAllowance_IsDenied_ButOnlyThisService()
    {
        var policy = Policy(included: 1000, offlineAllowance: 50, supportsOffline: true);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "messaging.sms.count", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 1040, requestedQuantity: 20, isOnlineDecision: false);

        Assert.Equal(UsageAuthorizationDecision.Denied, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceExceeded, result.ReasonCode);
    }

    [Fact]
    public void Offline_ServiceDoesNotSupportOfflineAllowance_IsAlwaysDenied_EvenWithinIncluded()
    {
        // "중앙이 대신 결제/중계"하는 서비스는 잔여 포함량이 있어도 오프라인에서는 무조건 거부되어야 한다.
        var policy = Policy(included: 1000, supportsOffline: false);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "ai.llm.input_tokens", isCoreLocalOperations: false, entitlementFeatureActive: true,
            policy, consumedQuantityThisPeriod: 10, requestedQuantity: 5, isOnlineDecision: false);

        Assert.Equal(UsageAuthorizationDecision.Denied, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.OfflineNotSupportedForService, result.ReasonCode);
    }

    [Fact]
    public void CoreLocalOperations_IsAlwaysApproved_RegardlessOfUsageOrEntitlement()
    {
        var policy = Policy(included: 0, offlineAllowance: 0, supportsOffline: false, isEnabled: false);
        var result = UsageAuthorizationEvaluator.Evaluate(
            "core.local_operations", isCoreLocalOperations: true, entitlementFeatureActive: false,
            policy, consumedQuantityThisPeriod: 999_999, requestedQuantity: 999_999, isOnlineDecision: false);

        Assert.Equal(UsageAuthorizationDecision.Approved, result.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.CoreOperationAlwaysAllowed, result.ReasonCode);
    }
}
