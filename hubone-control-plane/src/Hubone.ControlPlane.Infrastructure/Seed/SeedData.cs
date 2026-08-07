using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Billing;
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

        var rateCard = SeedUsageCatalogAndPlan(db);
        SeedUpdateRings(db);
        SeedDiagnosticProfiles(db);
        SeedBilling(db, tenant.Id, rateCard);

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Seeded demo tenant {TenantId} ({TenantName}) / site {SiteId} ({SiteName}) with plan {PlanCode}.",
            tenant.Id, tenant.Name, site.Id, site.Name, DemoPlanCode);
    }

    /// <summary>2단계: 사용량 서비스 Catalog + beta plan 기본 포함량 + 예시 RateCard. 5단계가 실제 청구에 쓸 RateCard를 반환한다.</summary>
    private static RateCard SeedUsageCatalogAndPlan(ControlPlaneDbContext db)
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

        // 5단계 gap 해소: Subscription.PlanCode="beta"에 대응하는 실제 Plan row가 그동안 없었다.
        db.Plans.Add(new Plan
        {
            PlanCode = DemoPlanCode,
            DisplayName = "Beta",
            BillingType = PlanBillingType.Standard,
            MonthlyPriceKrw = 0m,
            Status = PlanStatus.Active,
            Description = "베타 기간 무료 플랜 — 5단계 CustomerContract가 실제 구독료를 대신 관리한다.",
        });

        var rateCard = new RateCard
        {
            Version = "2026.08-dev",
            EffectiveFromUtc = DateTime.UtcNow,
            Status = RateCardStatus.Active,
        };
        var rateCardItems = new List<RateCardItem>
        {
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiSttSeconds, UnitPriceExcludingVat = 5m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Seconds, IncludedQuantity = 36_000 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiLlmInputTokens, UnitPriceExcludingVat = 0.01m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Tokens, IncludedQuantity = 2_000_000 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.AiLlmOutputTokens, UnitPriceExcludingVat = 0.03m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Tokens, IncludedQuantity = 500_000 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingSmsCount, UnitPriceExcludingVat = 9m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Messages, IncludedQuantity = 1_000 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingLmsCount, UnitPriceExcludingVat = 30m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Messages, IncludedQuantity = 300 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingMmsCount, UnitPriceExcludingVat = 200m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Messages, IncludedQuantity = 100 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingAlimtalkCount, UnitPriceExcludingVat = 8m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Messages, IncludedQuantity = 500 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.MessagingWhatsappTemplateCount, UnitPriceExcludingVat = 15m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Messages, IncludedQuantity = 200 },
            new() { RateCardId = rateCard.Id, ServiceCode = UsageServiceCodes.StorageDiagnosticLogMb, UnitPriceExcludingVat = 1m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Each, IncludedQuantity = 500 },
            // 5단계: 종량 상품과 별개로 구독/일회성 상품 가격도 같은 RateCard(=PriceBook 역할)에 함께 둔다.
            new() { RateCardId = rateCard.Id, ProductCode = BillingProductCodes.BaseSubscription, UnitPriceExcludingVat = 300_000m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Month },
            new() { RateCardId = rateCard.Id, ProductCode = BillingProductCodes.InitialInstallation, UnitPriceExcludingVat = 500_000m, Currency = "KRW", VatRate = 0.10m, BillingUnit = BillingUnit.Each },
        };
        db.RateCards.Add(rateCard);
        db.RateCardItems.AddRange(rateCardItems);

        return rateCard;
    }

    /// <summary>5단계: ProductCatalogItem 카탈로그 + 서울프라임치과 shadow billing용 CustomerContract.</summary>
    private static void SeedBilling(ControlPlaneDbContext db, Guid tenantId, RateCard rateCard)
    {
        db.ProductCatalogItems.AddRange(
            new ProductCatalogItem { ProductCode = BillingProductCodes.BaseSubscription, DisplayName = "HUBONE 기본 구독", ProductType = ProductType.Recurring, BillingUnit = BillingUnit.Month },
            new ProductCatalogItem { ProductCode = BillingProductCodes.InitialInstallation, DisplayName = "초기 설치비", ProductType = ProductType.OneTime, BillingUnit = BillingUnit.Each },
            new ProductCatalogItem { ProductCode = "usage.ai.stt", DisplayName = "AI STT (초)", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Seconds, ServiceCode = UsageServiceCodes.AiSttSeconds },
            new ProductCatalogItem { ProductCode = "usage.ai.llm.input", DisplayName = "LLM 입력 토큰", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Tokens, ServiceCode = UsageServiceCodes.AiLlmInputTokens },
            new ProductCatalogItem { ProductCode = "usage.ai.llm.output", DisplayName = "LLM 출력 토큰", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Tokens, ServiceCode = UsageServiceCodes.AiLlmOutputTokens },
            new ProductCatalogItem { ProductCode = "usage.messaging.sms", DisplayName = "SMS 발송", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Messages, ServiceCode = UsageServiceCodes.MessagingSmsCount },
            new ProductCatalogItem { ProductCode = "usage.messaging.lms", DisplayName = "LMS 발송", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Messages, ServiceCode = UsageServiceCodes.MessagingLmsCount },
            new ProductCatalogItem { ProductCode = "usage.messaging.mms", DisplayName = "MMS 발송", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Messages, ServiceCode = UsageServiceCodes.MessagingMmsCount },
            new ProductCatalogItem { ProductCode = "usage.messaging.alimtalk", DisplayName = "알림톡 발송", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Messages, ServiceCode = UsageServiceCodes.MessagingAlimtalkCount },
            new ProductCatalogItem { ProductCode = "usage.messaging.whatsapp", DisplayName = "WhatsApp 템플릿 발송", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Messages, ServiceCode = UsageServiceCodes.MessagingWhatsappTemplateCount },
            new ProductCatalogItem { ProductCode = "usage.diagnostics.storage", DisplayName = "진단 로그 보관", ProductType = ProductType.Metered, BillingUnit = BillingUnit.Each, ServiceCode = UsageServiceCodes.StorageDiagnosticLogMb });

        // 서울프라임치과 shadow billing: 계약은 Active로 시딩하되 Invoice는 만들지 않는다 —
        // BillingWorker 최초 tick(또는 운영자의 수동 /billing-periods/generate 호출)이 자연스럽게
        // Draft invoice를 만드는 흐름을 그대로 데모로 보여주기 위함이다. 병원명은 코드에 하드코딩하지
        // 않는다 — 할인은 아래 ContractLineItem.DiscountType override로만 표현된다.
        var now = DateTime.UtcNow;
        var contractNumber = "CTR-DEMO-0001";
        var contract = new CustomerContract
        {
            TenantId = tenantId,
            ContractNumber = contractNumber,
            Status = ContractStatus.Active,
            StartsOn = now.AddDays(-1),
            BillingCycle = BillingCycle.Monthly,
            BillingAnchorDay = 1,
            RateCardId = rateCard.Id,
            PaymentTermsDays = 15,
            GraceDays = 14,
            ProrationEnabled = true,
        };
        contract.LineItems.Add(new ContractLineItem
        {
            CustomerContractId = contract.Id,
            ProductCode = BillingProductCodes.BaseSubscription,
            Quantity = 1m,
            BillingType = ContractLineBillingType.Recurring,
            DiscountType = DiscountType.Percentage,
            DiscountValue = 100m, // 베타 기간 100% 할인 — 특정 병원명이 아닌 계약 override로만 표현
            StartsOn = contract.StartsOn,
        });
        contract.LineItems.Add(new ContractLineItem
        {
            CustomerContractId = contract.Id,
            ProductCode = BillingProductCodes.InitialInstallation,
            Quantity = 1m,
            BillingType = ContractLineBillingType.OneTime,
            DiscountType = DiscountType.Percentage,
            DiscountValue = 100m,
            StartsOn = contract.StartsOn,
        });
        db.CustomerContracts.Add(contract);

        // CustomerContract.Activate()(IContractService)와 동일하게 Subscription row를 만들어야
        // entitlement 파이프라인이 이 계약을 "현재 구독"으로 인식한다(가장 최근 CreatedAtUtc 기준).
        db.Subscriptions.Add(new Subscription
        {
            TenantId = tenantId,
            PlanCode = $"contract:{contractNumber}",
            Status = SubscriptionStatus.Active,
            StartsAtUtc = contract.StartsOn,
            EndsAtUtc = contract.EndsOn,
        });
    }

    /// <summary>3단계: 점진 배포 ring. Internal(서울프라임치과 검증용) → Beta → Stable 순서.</summary>
    private static void SeedUpdateRings(ControlPlaneDbContext db)
    {
        db.UpdateRings.AddRange(
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Internal", Description = "서울프라임치과 검증용", SortOrder = 0 },
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Beta", Description = "초기 베타 병원", SortOrder = 1 },
            new Hubone.ControlPlane.Domain.Updates.UpdateRing { Name = "Stable", Description = "일반 설치 병원", SortOrder = 2 });
    }

    /// <summary>4단계: 5개 사전 정의 진단 수집 프로필. "폴더 전체 수집"은 이 카탈로그 밖에 있어 애초에 불가능하다.</summary>
    private static void SeedDiagnosticProfiles(ControlPlaneDbContext db)
    {
        db.DiagnosticProfiles.AddRange(
            new DiagnosticProfile
            {
                ProfileCode = "system.snapshot",
                DisplayName = "시스템 스냅샷",
                Description = "OS/디스크/메모리/네트워크 등 기본 시스템 상태 요약.",
                DefaultRetentionDays = 7,
                MaxRetentionDays = 30,
                MaxBundleSizeBytes = 10 * 1024 * 1024,
                AllowedCollectorsJson = "[\"system.disk_usage\",\"system.memory\",\"system.network_interfaces\",\"system.os_version\"]",
            },
            new DiagnosticProfile
            {
                ProfileCode = "hubone.application",
                DisplayName = "HUBONE 애플리케이션 로그",
                Description = "HUBONE 서버/Local Agent 애플리케이션 로그(마스킹 적용, 최근 구간).",
                DefaultRetentionDays = 7,
                MaxRetentionDays = 30,
                MaxBundleSizeBytes = 50 * 1024 * 1024,
                AllowedCollectorsJson = "[\"hubone.application_log\",\"hubone.local_agent_log\",\"hubone.startup_checks\"]",
            },
            new DiagnosticProfile
            {
                ProfileCode = "pbx.status",
                DisplayName = "PBX 상태",
                Description = "Asterisk/ARI 연결 상태 및 오류 레벨 로그(통화 상세/전화번호/녹취/SIP 인증정보 제외).",
                DefaultRetentionDays = 7,
                MaxRetentionDays = 30,
                MaxBundleSizeBytes = 30 * 1024 * 1024,
                AllowedCollectorsJson = "[\"pbx.ari_connection_status\",\"pbx.asterisk_error_log\"]",
            },
            new DiagnosticProfile
            {
                ProfileCode = "updater.failure",
                DisplayName = "업데이트 실패 진단",
                Description = "Hubone.Updater 실패/롤백 로그 및 preflight/healthcheck 결과.",
                DefaultRetentionDays = 14,
                MaxRetentionDays = 30,
                MaxBundleSizeBytes = 30 * 1024 * 1024,
                AllowedCollectorsJson = "[\"updater.attempt_log\",\"updater.healthcheck_result\",\"updater.preflight_result\"]",
            },
            new DiagnosticProfile
            {
                ProfileCode = "full.safe.bundle",
                DisplayName = "전체 안전 번들",
                Description = "위 4개 프로필을 모두 포함한 종합 번들(그래도 allowlist 밖 데이터는 수집하지 않음).",
                DefaultRetentionDays = 7,
                MaxRetentionDays = 30,
                MaxBundleSizeBytes = 80 * 1024 * 1024,
                AllowedCollectorsJson = "[\"system.disk_usage\",\"system.memory\",\"system.network_interfaces\",\"system.os_version\"," +
                    "\"hubone.application_log\",\"hubone.local_agent_log\",\"hubone.startup_checks\"," +
                    "\"pbx.ari_connection_status\",\"pbx.asterisk_error_log\"," +
                    "\"updater.attempt_log\",\"updater.healthcheck_result\",\"updater.preflight_result\"]",
            });
    }
}
