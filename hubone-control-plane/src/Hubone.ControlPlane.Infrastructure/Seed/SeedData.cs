using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Entitlements;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hubone.ControlPlane.Infrastructure.Seed;

/// <summary>로컬 개발환경용 seed data: 테스트 Tenant 1개, Site 1개, beta plan, 예시 entitlement.</summary>
public static class SeedData
{
    public const string DemoTenantName = "Demo Dental Clinic";
    public const string DemoSiteName = "Main Site";
    public const string DemoPlanCode = "beta";

    public static async Task EnsureSeedAsync(ControlPlaneDbContext db, ILogger logger, CancellationToken ct = default)
    {
        if (await db.Tenants.AnyAsync(ct))
        {
            logger.LogInformation("Seed skipped: tenants already exist.");
            return;
        }

        var now = DateTime.UtcNow;

        var tenant = new Tenant { Name = DemoTenantName, Status = TenantStatus.Active };
        var site = new Site { TenantId = tenant.Id, Name = DemoSiteName, TimeZone = "Asia/Seoul", Status = SiteStatus.Active };
        tenant.Sites.Add(site);

        var subscription = new Subscription
        {
            TenantId = tenant.Id,
            PlanCode = DemoPlanCode,
            Status = SubscriptionStatus.Active,
            StartsAtUtc = now,
            EndsAtUtc = now.AddDays(365),
        };

        var entitlements = new List<FeatureEntitlement>
        {
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.CoreLocalOperations, IsEnabled = true, Source = EntitlementSource.Plan },
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.RemoteStatusMonitoring, IsEnabled = true, Source = EntitlementSource.Beta },
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.AiCloudFeatures, IsEnabled = true, Source = EntitlementSource.Beta },
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.Multilingual, IsEnabled = true, Source = EntitlementSource.Beta },
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.RemoteUpdates, IsEnabled = false, Source = EntitlementSource.Plan },
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.RemoteDiagnostics, IsEnabled = false, Source = EntitlementSource.Plan },
            // messaging.advanced는 활성으로 둔다 — README의 SMS 사용량 흐름 예시가 바로 동작하도록.
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.MessagingAdvanced, IsEnabled = true, Source = EntitlementSource.Beta },
        };

        db.Tenants.Add(tenant);
        db.Sites.Add(site);
        db.Subscriptions.Add(subscription);
        db.FeatureEntitlements.AddRange(entitlements);

        SeedUsageCatalogAndPlan(db);
        SeedUpdateRings(db);

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Seeded demo tenant {TenantId} ({TenantName}) / site {SiteId} ({SiteName}) with plan {PlanCode}.",
            tenant.Id, tenant.Name, site.Id, site.Name, DemoPlanCode);
    }

    /// <summary>2단계: 사용량 서비스 Catalog + beta plan 기본 포함량 + 예시 RateCard.</summary>
    private static void SeedUsageCatalogAndPlan(ControlPlaneDbContext db)
    {
        var catalog = new List<UsageServiceCatalog>
        {
            new() { ServiceCode = UsageServiceCodes.AiSttSeconds, DisplayName = "AI STT (초)", Unit = "seconds", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.AiCloudFeatures },
            new() { ServiceCode = UsageServiceCodes.AiLlmInputTokens, DisplayName = "LLM 입력 토큰", Unit = "tokens", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.AiCloudFeatures },
            new() { ServiceCode = UsageServiceCodes.AiLlmOutputTokens, DisplayName = "LLM 출력 토큰", Unit = "tokens", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.AiCloudFeatures },
            new() { ServiceCode = UsageServiceCodes.MessagingSmsCount, DisplayName = "SMS 발송", Unit = "count", SupportsOfflineAllowance = true, RequiredFeatureCode = FeatureCodes.MessagingAdvanced },
            new() { ServiceCode = UsageServiceCodes.MessagingLmsCount, DisplayName = "LMS 발송", Unit = "count", SupportsOfflineAllowance = true, RequiredFeatureCode = FeatureCodes.MessagingAdvanced },
            new() { ServiceCode = UsageServiceCodes.MessagingMmsCount, DisplayName = "MMS 발송", Unit = "count", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.MessagingAdvanced },
            new() { ServiceCode = UsageServiceCodes.MessagingAlimtalkCount, DisplayName = "알림톡 발송", Unit = "count", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.MessagingAdvanced },
            new() { ServiceCode = UsageServiceCodes.MessagingWhatsappTemplateCount, DisplayName = "WhatsApp 템플릿 발송", Unit = "count", SupportsOfflineAllowance = false, RequiredFeatureCode = FeatureCodes.MessagingAdvanced },
            new() { ServiceCode = UsageServiceCodes.StorageDiagnosticLogMb, DisplayName = "진단 로그 보관", Unit = "MB", SupportsOfflineAllowance = true, RequiredFeatureCode = FeatureCodes.RemoteDiagnostics },
        };
        db.UsageServiceCatalogs.AddRange(catalog);

        // 수치는 예시값이며 운영자가 UsagePlanAllowance/TenantUsagePolicy로 조정 가능하다.
        var planAllowances = new List<UsagePlanAllowance>
        {
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.AiSttSeconds, IncludedQuantity = 36_000, HardLimitQuantity = 72_000, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.AiLlmInputTokens, IncludedQuantity = 2_000_000, HardLimitQuantity = 4_000_000, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.AiLlmOutputTokens, IncludedQuantity = 500_000, HardLimitQuantity = 1_000_000, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.MessagingSmsCount, IncludedQuantity = 1_000, HardLimitQuantity = 3_000, OverageAllowed = true, OfflineEmergencyAllowance = 50 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.MessagingLmsCount, IncludedQuantity = 300, HardLimitQuantity = 1_000, OverageAllowed = true, OfflineEmergencyAllowance = 20 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.MessagingMmsCount, IncludedQuantity = 100, HardLimitQuantity = 300, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.MessagingAlimtalkCount, IncludedQuantity = 500, HardLimitQuantity = 1_500, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.MessagingWhatsappTemplateCount, IncludedQuantity = 200, HardLimitQuantity = 600, OverageAllowed = true, OfflineEmergencyAllowance = 0 },
            new() { PlanCode = DemoPlanCode, ServiceCode = UsageServiceCodes.StorageDiagnosticLogMb, IncludedQuantity = 500, HardLimitQuantity = null, OverageAllowed = true, OfflineEmergencyAllowance = 50 },
        };
        db.UsagePlanAllowances.AddRange(planAllowances);

        var rateCard = new RateCard
        {
            Version = "2026.08-dev",
            EffectiveFromUtc = DateTime.UtcNow,
            Status = RateCardStatus.Active,
        };
        var rateCardItems = new List<RateCardItem>
        {
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiSttSeconds, UnitPrice = 5m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiLlmInputTokens, UnitPrice = 0.01m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiLlmOutputTokens, UnitPrice = 0.03m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingSmsCount, UnitPrice = 9m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingLmsCount, UnitPrice = 30m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingMmsCount, UnitPrice = 200m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingAlimtalkCount, UnitPrice = 8m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingWhatsappTemplateCount, UnitPrice = 15m, Currency = "KRW" },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.StorageDiagnosticLogMb, UnitPrice = 1m, Currency = "KRW" },
        };
        db.RateCards.Add(rateCard);
        db.RateCardItems.AddRange(rateCardItems);
    }

    /// <summary>3단계: 점진 배포 ring. Internal(서울프라임치과 검증용) → Beta → Stable 순서.</summary>
    private static void SeedUpdateRings(ControlPlaneDbContext db)
    {
        db.UpdateRings.AddRange(
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Internal", Description = "서울프라임치과 검증용", SortOrder = 0 },
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Beta", Description = "초기 베타 병원", SortOrder = 1 },
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Stable", Description = "일반 설치 병원", SortOrder = 2 });
    }
}
