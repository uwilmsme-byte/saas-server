using System.Net.Http.Json;
using System.Text.Json;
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

    // TestServer로 직접 붙는 요청은 리버스 프록시(X-Forwarded-Proto)를 거치지 않으므로 평문으로 잡혀야
    // 하고, 그 헤더를 직접 실어 보내면(nginx가 하는 일을 흉내) true로 뒤집혀야 한다 — ForwardedHeaders
    // 미들웨어가 실제로 적용되고 있는지에 대한 회귀 테스트.
    [Fact]
    public async Task Health_ReportsInsecureConnection_WithoutForwardedProtoHeader()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/health");
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("isSecureConnection").GetBoolean());
    }

    [Fact]
    public async Task Metrics_IsExposed_WithDomainGauges()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/metrics");
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync();

        // gauge 이름 자체는 Testing 환경에서도 나타나야 한다(MetricsUpdaterWorker.EnsureMetricsRegistered
        // 가 워커 실행 여부와 무관하게 정적 필드 초기화를 강제하기 때문) — 값은 0일 수 있다.
        Assert.Contains("hubone_tenants_total", body);
        Assert.Contains("hubone_devices_active", body);
        Assert.Contains("hubone_diagnostic_requests_pending_approval", body);
        // prometheus-net의 UseHttpMetrics()가 자동으로 붙이는 기본 HTTP 계측도 함께 확인한다.
        Assert.Contains("http_requests_received_total", body);
    }

    [Fact]
    public async Task Health_ReportsSecureConnection_WhenForwardedProtoHeaderPresent()
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Forwarded-Proto", "https");
        var resp = await client.SendAsync(request);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("isSecureConnection").GetBoolean());
    }
}
