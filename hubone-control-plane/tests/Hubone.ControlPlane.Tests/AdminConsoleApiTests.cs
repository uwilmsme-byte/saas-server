using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>운영 콘솔 UI가 쓰는 신규 관리자 엔드포인트(tenant 목록, 대시보드 요약) 검증.</summary>
public class AdminConsoleApiTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;
    public AdminConsoleApiTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ListTenants_ReturnsCreatedTenantWithCounts()
    {
        var admin = _factory.CreateAdminClient();
        var name = $"AdminConsole Clinic {Guid.NewGuid():N}";
        var createResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = name });
        createResp.EnsureSuccessStatusCode();
        var tenant = (await createResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/sites", new CreateSiteRequest { Name = "본원" });

        var listResp = await admin.GetAsync("api/admin/tenants" + $"?search={Uri.EscapeDataString(name)}");
        listResp.EnsureSuccessStatusCode();
        var list = (await listResp.Content.ReadFromJsonAsync<List<TenantListItemResponse>>())!;

        var found = Assert.Single(list, t => t.Id == tenant.Id);
        Assert.Equal(1, found.SiteCount);
        Assert.Equal(0, found.DeviceCount);
    }

    [Fact]
    public async Task DashboardSummary_ReflectsEnrolledDevice()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var admin = _factory.CreateAdminClient();

        var resp = await admin.GetAsync("api/admin/dashboard-summary");
        resp.EnsureSuccessStatusCode();
        var summary = (await resp.Content.ReadFromJsonAsync<DashboardSummaryResponse>())!;

        Assert.True(summary.TenantCount >= 1);
        Assert.True(summary.ActiveDeviceCount >= 1);
        _ = device; // 등록된 장비가 최소 하나 이상 있음을 전제로 한 요약값 검증
    }

    [Fact]
    public async Task StaticAdminConsole_IsServedFromWwwroot()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/admin/index.html");
        resp.EnsureSuccessStatusCode();
        Assert.Contains("HUBONE Control Plane", await resp.Content.ReadAsStringAsync());
    }
}
