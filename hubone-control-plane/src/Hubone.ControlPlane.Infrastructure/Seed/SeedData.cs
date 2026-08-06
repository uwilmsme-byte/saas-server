using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Entitlements;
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
            new() { TenantId = tenant.Id, FeatureCode = FeatureCodes.MessagingAdvanced, IsEnabled = false, Source = EntitlementSource.Plan },
        };

        db.Tenants.Add(tenant);
        db.Sites.Add(site);
        db.Subscriptions.Add(subscription);
        db.FeatureEntitlements.AddRange(entitlements);

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Seeded demo tenant {TenantId} ({TenantName}) / site {SiteId} ({SiteName}) with plan {PlanCode}.",
            tenant.Id, tenant.Name, site.Id, site.Name, DemoPlanCode);
    }
}
