using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 사용량 관련 테스트들이 공유하는 셋업 헬퍼. 매 호출마다 고유한 ServiceCode/PlanCode를 생성해
/// 같은 WebApplicationFactory(=같은 인메모리 DB)를 공유하는 여러 테스트 메서드끼리 데이터가
/// 충돌하지 않게 한다.
/// </summary>
internal static class UsageTestSupport
{
    public sealed record EnrolledDevice(Guid TenantId, Guid SiteId, Guid DeviceId, string DeviceCredential);

    public static async Task<EnrolledDevice> EnrollNewDeviceAsync(ControlPlaneWebApplicationFactory factory)
    {
        var admin = factory.CreateAdminClient();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var siteResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/sites", new CreateSiteRequest { Name = "Main" });
        var site = (await siteResp.Content.ReadFromJsonAsync<SiteResponse>())!;

        var tokenResp = await admin.PostAsync($"api/admin/sites/{site.Id}/enrollment-tokens", content: null);
        var token = (await tokenResp.Content.ReadFromJsonAsync<IssueEnrollmentTokenResponse>())!.Token;

        var device = factory.CreateClient();
        var enrollResp = await device.PostAsJsonAsync("api/devices/enroll", new EnrollRequest
        {
            EnrollmentToken = token,
            Hostname = $"host-{Guid.NewGuid():N}",
            DeviceType = "Server",
        });
        enrollResp.EnsureSuccessStatusCode();
        var enrolled = (await enrollResp.Content.ReadFromJsonAsync<EnrollResponse>())!;

        return new EnrolledDevice(tenant.Id, site.Id, enrolled.DeviceId, enrolled.DeviceCredential);
    }

    public static HttpClient WithDeviceAuth(this HttpClient client, Guid deviceId, string credential)
    {
        client.DefaultRequestHeaders.Remove(DeviceAuthHeaders.DeviceId);
        client.DefaultRequestHeaders.Remove(DeviceAuthHeaders.DeviceCredential);
        client.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceId, deviceId.ToString());
        client.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceCredential, credential);
        return client;
    }

    public sealed record SeededService(string ServiceCode, string PlanCode);

    public static async Task<SeededService> SeedUsageServiceAsync(
        ControlPlaneWebApplicationFactory factory,
        Guid tenantId,
        decimal includedQuantity = 100,
        decimal? hardLimitQuantity = 200,
        bool overageAllowed = true,
        decimal offlineEmergencyAllowance = 10,
        bool supportsOfflineAllowance = true,
        string? requiredFeatureCode = "messaging.advanced",
        bool featureEntitlementActive = true,
        DateTime? subscriptionEndsAtUtc = null)
    {
        var serviceCode = $"test.usage.{Guid.NewGuid():N}";
        var planCode = $"test-plan-{Guid.NewGuid():N}";

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        db.UsageServiceCatalogs.Add(new UsageServiceCatalog
        {
            ServiceCode = serviceCode,
            DisplayName = "Test Usage Service",
            Unit = "count",
            SupportsOfflineAllowance = supportsOfflineAllowance,
            RequiredFeatureCode = requiredFeatureCode,
        });

        db.Subscriptions.Add(new Subscription
        {
            TenantId = tenantId,
            PlanCode = planCode,
            Status = SubscriptionStatus.Active,
            StartsAtUtc = DateTime.UtcNow.AddDays(-1),
            EndsAtUtc = subscriptionEndsAtUtc ?? DateTime.UtcNow.AddDays(365),
        });

        db.UsagePlanAllowances.Add(new UsagePlanAllowance
        {
            PlanCode = planCode,
            ServiceCode = serviceCode,
            IncludedQuantity = includedQuantity,
            HardLimitQuantity = hardLimitQuantity,
            OverageAllowed = overageAllowed,
            OfflineEmergencyAllowance = offlineEmergencyAllowance,
        });

        if (requiredFeatureCode is not null)
        {
            db.FeatureEntitlements.Add(new FeatureEntitlement
            {
                TenantId = tenantId,
                FeatureCode = requiredFeatureCode,
                IsEnabled = featureEntitlementActive,
                Source = EntitlementSource.Plan,
            });
        }

        await db.SaveChangesAsync();
        return new SeededService(serviceCode, planCode);
    }

    public static async Task<decimal> GetConsumedQuantityAsync(ControlPlaneWebApplicationFactory factory, Guid tenantId, string serviceCode)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var summary = await db.UsageMonthlySummaries.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ServiceCode == serviceCode);
        return summary?.ConsumedQuantity ?? 0;
    }
}
