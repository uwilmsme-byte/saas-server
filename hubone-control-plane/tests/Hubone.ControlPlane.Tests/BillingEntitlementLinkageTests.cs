using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Hubone.Shared.Entitlements;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 요구사항 11: grace 종료로 인한 구독 기능 제한이 core.local_operations에는 영향을 주지 않는다.
/// D3의 핵심 계약: IContractService.RestrictSubscriptionFeaturesAsync는 FeatureEntitlement만 건드리고,
/// EntitlementIssuer/EntitlementEvaluator는 기존 파이프라인을 그대로 통과한다.
/// </summary>
public class BillingEntitlementLinkageTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public BillingEntitlementLinkageTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task RestrictSubscriptionFeatures_DisablesNonCoreFeatures_CoreStaysTrue()
    {
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
        var entitlementIssuer = scope.ServiceProvider.GetRequiredService<IEntitlementIssuer>();

        db.FeatureEntitlements.Add(new FeatureEntitlement
        {
            TenantId = seeded.TenantId,
            FeatureCode = FeatureCodes.AiCloudFeatures,
            IsEnabled = true,
            Source = EntitlementSource.Beta,
        });
        await db.SaveChangesAsync();

        await contracts.ActivateAsync(seeded.ContractId, "test-admin");

        var now = DateTime.UtcNow;
        var (beforeFeatures, _, _) = await entitlementIssuer.ComputeTenantEntitlementBasisAsync(seeded.TenantId, now);
        Assert.True(beforeFeatures[FeatureCodes.AiCloudFeatures]);
        Assert.True(beforeFeatures[FeatureCodes.CoreLocalOperations]);

        await contracts.RestrictSubscriptionFeaturesAsync(seeded.ContractId, "test-admin");

        // restrict가 방금 EndsAtUtc=(restrict 호출 시점의 UtcNow)로 설정했으므로, 그보다 확실히 뒤인
        // 시점을 기준으로 조회해야 window 밖으로 벗어난 게 반영된다.
        var afterNow = DateTime.UtcNow.AddSeconds(1);
        var (afterFeatures, _, expiresAtUtc) = await entitlementIssuer.ComputeTenantEntitlementBasisAsync(seeded.TenantId, afterNow);
        // EntitlementEvaluator까지 통과시켜 최종 effective feature를 확인한다 — Active 상태에서는 raw 그대로 통과하므로
        // FeatureEntitlement.EndsAtUtc=(restrict 시점) 설정 자체가 이미 이 조회에서 false로 반영되어야 한다.
        var evaluated = EntitlementEvaluator.Evaluate(afterFeatures, expiresAtUtc, TimeSpan.FromDays(_factory.GracePeriodDays), afterNow);

        Assert.False(evaluated.EffectiveFeatures[FeatureCodes.AiCloudFeatures]);
        Assert.True(evaluated.EffectiveFeatures[FeatureCodes.CoreLocalOperations]); // 절대 꺼지지 않는다

        // 복원하면 다시 켜져야 한다.
        await contracts.RestoreSubscriptionFeaturesAsync(seeded.ContractId, "test-admin");
        var (restoredFeatures, _, _) = await entitlementIssuer.ComputeTenantEntitlementBasisAsync(seeded.TenantId, now.AddSeconds(2));
        Assert.True(restoredFeatures[FeatureCodes.AiCloudFeatures]);
    }

    [Fact]
    public async Task RestrictSubscriptionFeatures_WithoutAnyOverride_DoesNotThrow_CoreStillTrue()
    {
        // FeatureEntitlement row가 하나도 없는 tenant(순수 core만 활성)에도 안전하게 동작해야 한다.
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory);
        using var scope = _factory.Services.CreateScope();
        var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
        var entitlementIssuer = scope.ServiceProvider.GetRequiredService<IEntitlementIssuer>();

        await contracts.ActivateAsync(seeded.ContractId, "test-admin");
        await contracts.RestrictSubscriptionFeaturesAsync(seeded.ContractId, "test-admin");

        var (features, _, _) = await entitlementIssuer.ComputeTenantEntitlementBasisAsync(seeded.TenantId, DateTime.UtcNow);
        Assert.True(features[FeatureCodes.CoreLocalOperations]);
    }
}
