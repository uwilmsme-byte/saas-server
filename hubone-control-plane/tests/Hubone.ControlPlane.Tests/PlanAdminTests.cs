using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>판매 플랜(Plan) 마스터 관리 + 병원(Tenant)에 플랜 배정하는 "요금 정책" 화면 API.</summary>
public class PlanAdminTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;
    public PlanAdminTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task CreatePlan_StartsAsDraft_ThenActivate()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.plan.{Guid.NewGuid():N}";

        var createResp = await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest
        {
            PlanCode = code, DisplayName = "베이직", MonthlyPriceKrw = 33000m,
        });
        createResp.EnsureSuccessStatusCode();
        var created = (await createResp.Content.ReadFromJsonAsync<PlanResponse>())!;
        Assert.Equal("Draft", created.Status);
        Assert.Equal("Standard", created.BillingType);
        Assert.Equal(33000m, created.MonthlyPriceKrw);

        var activateResp = await admin.PostAsync($"api/admin/plans/{code}/activate", content: null);
        activateResp.EnsureSuccessStatusCode();
        var activated = (await activateResp.Content.ReadFromJsonAsync<PlanResponse>())!;
        Assert.Equal("Active", activated.Status);
    }

    [Fact]
    public async Task CreatePlan_DuplicatePlanCode_Conflicts()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.plan.{Guid.NewGuid():N}";
        var body = new CreatePlanRequest { PlanCode = code, DisplayName = "A" };

        (await admin.PostAsJsonAsync("api/admin/plans", body)).EnsureSuccessStatusCode();
        var second = await admin.PostAsJsonAsync("api/admin/plans", body);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task TimeLimitedDemoPlan_RequiresDemoDurationDays()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.plan.{Guid.NewGuid():N}";

        var resp = await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest
        {
            PlanCode = code, DisplayName = "14일 데모", BillingType = "TimeLimitedDemo",
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task StandardPlan_RejectsDemoDurationDays()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.plan.{Guid.NewGuid():N}";

        var resp = await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest
        {
            PlanCode = code, DisplayName = "정액제", BillingType = "Standard", DemoDurationDays = 14,
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task RetiredPlan_CannotBeReactivated()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.plan.{Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest { PlanCode = code, DisplayName = "A" }))
            .EnsureSuccessStatusCode();
        (await admin.PostAsync($"api/admin/plans/{code}/retire", content: null)).EnsureSuccessStatusCode();

        var reactivate = await admin.PostAsync($"api/admin/plans/{code}/activate", content: null);
        Assert.Equal(HttpStatusCode.Conflict, reactivate.StatusCode);
    }

    [Fact]
    public async Task AssignDemoSubscription_AutoComputesEndsAtFromPlanDuration()
    {
        var admin = _factory.CreateAdminClient();
        var planCode = $"test.plan.{Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest
        {
            PlanCode = planCode, DisplayName = "14일 데모", BillingType = "TimeLimitedDemo", DemoDurationDays = 14,
        })).EnsureSuccessStatusCode();
        (await admin.PostAsync($"api/admin/plans/{planCode}/activate", content: null)).EnsureSuccessStatusCode();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = "테스트병원" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var before = DateTime.UtcNow;
        var subResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/subscription",
            new AssignTenantSubscriptionRequest { PlanCode = planCode });
        subResp.EnsureSuccessStatusCode();
        var sub = (await subResp.Content.ReadFromJsonAsync<SubscriptionResponse>())!;

        Assert.NotNull(sub.EndsAtUtc);
        Assert.InRange(sub.EndsAtUtc!.Value, before.AddDays(14).AddMinutes(-1), before.AddDays(14).AddMinutes(1));

        var tenantDetail = (await (await admin.GetAsync($"api/admin/tenants/{tenant.Id}"))
            .Content.ReadFromJsonAsync<TenantDetailResponse>())!;
        Assert.Equal(planCode, tenantDetail.ActivePlanCode);
    }

    [Fact]
    public async Task AssignSubscription_StandardPlan_HasNoAutoExpiry()
    {
        var admin = _factory.CreateAdminClient();
        var planCode = $"test.plan.{Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest
        {
            PlanCode = planCode, DisplayName = "월정액", MonthlyPriceKrw = 200000m,
        })).EnsureSuccessStatusCode();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = "테스트병원2" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var subResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/subscription",
            new AssignTenantSubscriptionRequest { PlanCode = planCode });
        subResp.EnsureSuccessStatusCode();
        var sub = (await subResp.Content.ReadFromJsonAsync<SubscriptionResponse>())!;

        Assert.Null(sub.EndsAtUtc);
    }

    [Fact]
    public async Task AssignSubscription_RetiredPlan_Rejected()
    {
        var admin = _factory.CreateAdminClient();
        var planCode = $"test.plan.{Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("api/admin/plans", new CreatePlanRequest { PlanCode = planCode, DisplayName = "A" }))
            .EnsureSuccessStatusCode();
        (await admin.PostAsync($"api/admin/plans/{planCode}/retire", content: null)).EnsureSuccessStatusCode();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = "테스트병원3" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var subResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/subscription",
            new AssignTenantSubscriptionRequest { PlanCode = planCode });
        Assert.Equal(HttpStatusCode.BadRequest, subResp.StatusCode);
    }
}
