using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class EnrollmentTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public EnrollmentTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<(Guid TenantId, Guid SiteId)> CreateTenantAndSiteAsync(HttpClient admin)
    {
        var tenant = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        tenant.EnsureSuccessStatusCode();
        var tenantDto = await tenant.Content.ReadFromJsonAsync<TenantResponse>();

        var site = await admin.PostAsJsonAsync($"api/admin/tenants/{tenantDto!.Id}/sites", new CreateSiteRequest { Name = "Main" });
        site.EnsureSuccessStatusCode();
        var siteDto = await site.Content.ReadFromJsonAsync<SiteResponse>();

        return (tenantDto.Id, siteDto!.Id);
    }

    [Fact]
    public async Task EnrollmentToken_CannotBeUsedTwice()
    {
        var admin = _factory.CreateAdminClient();
        var (_, siteId) = await CreateTenantAndSiteAsync(admin);

        var tokenResponse = await admin.PostAsync($"api/admin/sites/{siteId}/enrollment-tokens", content: null);
        tokenResponse.EnsureSuccessStatusCode();
        var token = (await tokenResponse.Content.ReadFromJsonAsync<IssueEnrollmentTokenResponse>())!.Token;

        var device = _factory.CreateClient();
        var enrollRequest = new EnrollRequest
        {
            EnrollmentToken = token,
            Hostname = "hubone-server-1",
            DeviceType = "Server",
        };

        var first = await device.PostAsJsonAsync("api/devices/enroll", enrollRequest);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await device.PostAsJsonAsync("api/devices/enroll", enrollRequest);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task ExpiredEnrollmentToken_FailsEnrollment()
    {
        var admin = _factory.CreateAdminClient();
        var (_, siteId) = await CreateTenantAndSiteAsync(admin);

        var tokenResponse = await admin.PostAsync($"api/admin/sites/{siteId}/enrollment-tokens", content: null);
        tokenResponse.EnsureSuccessStatusCode();
        var issued = (await tokenResponse.Content.ReadFromJsonAsync<IssueEnrollmentTokenResponse>())!;

        // 토큰을 강제로 과거 시점 만료로 변경한다 (DB 직접 조작 — API에는 만료 단축 기능이 없음).
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var tokenEntity = await db.EnrollmentTokens.FirstAsync(t => t.SiteId == issued.SiteId && t.UsedAtUtc == null);
            tokenEntity.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var device = _factory.CreateClient();
        var response = await device.PostAsJsonAsync("api/devices/enroll", new EnrollRequest
        {
            EnrollmentToken = issued.Token,
            Hostname = "hubone-server-2",
            DeviceType = "Server",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UnknownEnrollmentToken_IsRejected()
    {
        var device = _factory.CreateClient();
        var response = await device.PostAsJsonAsync("api/devices/enroll", new EnrollRequest
        {
            EnrollmentToken = "not-a-real-token",
            Hostname = "hubone-server-3",
            DeviceType = "Server",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
