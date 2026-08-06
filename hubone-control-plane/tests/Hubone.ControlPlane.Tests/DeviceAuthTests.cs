using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class DeviceAuthTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public DeviceAuthTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<EnrollResponse> EnrollNewDeviceAsync()
    {
        var admin = _factory.CreateAdminClient();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var siteResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/sites", new CreateSiteRequest { Name = "Main" });
        var site = (await siteResp.Content.ReadFromJsonAsync<SiteResponse>())!;

        var tokenResp = await admin.PostAsync($"api/admin/sites/{site.Id}/enrollment-tokens", content: null);
        var token = (await tokenResp.Content.ReadFromJsonAsync<IssueEnrollmentTokenResponse>())!.Token;

        var device = _factory.CreateClient();
        var enrollResp = await device.PostAsJsonAsync("api/devices/enroll", new EnrollRequest
        {
            EnrollmentToken = token,
            Hostname = $"host-{Guid.NewGuid():N}",
            DeviceType = "Server",
        });
        enrollResp.EnsureSuccessStatusCode();
        return (await enrollResp.Content.ReadFromJsonAsync<EnrollResponse>())!;
    }

    private static HttpClient WithDeviceAuth(HttpClient client, Guid deviceId, string credential)
    {
        client.DefaultRequestHeaders.Remove(DeviceAuthHeaders.DeviceId);
        client.DefaultRequestHeaders.Remove(DeviceAuthHeaders.DeviceCredential);
        client.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceId, deviceId.ToString());
        client.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceCredential, credential);
        return client;
    }

    [Fact]
    public async Task ValidCredential_CanSendHeartbeat()
    {
        var enrolled = await EnrollNewDeviceAsync();
        var client = WithDeviceAuth(_factory.CreateClient(), enrolled.DeviceId, enrolled.DeviceCredential);

        var response = await client.PostAsJsonAsync("api/devices/heartbeat", new HeartbeatRequest { HealthStatus = "Healthy" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task InvalidCredential_HeartbeatIsRejected()
    {
        var enrolled = await EnrollNewDeviceAsync();
        var client = WithDeviceAuth(_factory.CreateClient(), enrolled.DeviceId, "totally-wrong-credential");

        var response = await client.PostAsJsonAsync("api/devices/heartbeat", new HeartbeatRequest { HealthStatus = "Healthy" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RevokedDevice_HeartbeatAndEntitlementAreRejected()
    {
        var enrolled = await EnrollNewDeviceAsync();

        var admin = _factory.CreateAdminClient();
        var revokeResponse = await admin.PostAsync($"api/admin/devices/{enrolled.DeviceId}/revoke", content: null);
        Assert.Equal(HttpStatusCode.NoContent, revokeResponse.StatusCode);

        var client = WithDeviceAuth(_factory.CreateClient(), enrolled.DeviceId, enrolled.DeviceCredential);

        var heartbeatResponse = await client.PostAsJsonAsync("api/devices/heartbeat", new HeartbeatRequest { HealthStatus = "Healthy" });
        Assert.Equal(HttpStatusCode.Forbidden, heartbeatResponse.StatusCode);

        var entitlementResponse = await client.GetAsync("api/devices/entitlement");
        Assert.Equal(HttpStatusCode.Forbidden, entitlementResponse.StatusCode);
    }
}
