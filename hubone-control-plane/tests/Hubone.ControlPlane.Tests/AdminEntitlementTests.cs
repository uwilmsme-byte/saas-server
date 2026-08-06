using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.Shared.Entitlements;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class AdminEntitlementTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public AdminEntitlementTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task UpdatingFeatureEntitlement_WritesAuditLogEntry()
    {
        var admin = _factory.CreateAdminClient();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var updateResponse = await admin.PutAsJsonAsync(
            $"api/admin/tenants/{tenant.Id}/entitlements/{FeatureCodes.RemoteUpdates}",
            new UpdateEntitlementRequest { IsEnabled = true, Source = "ManualOverride" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var auditResponse = await admin.GetAsync($"api/admin/audit-logs?tenantId={tenant.Id}");
        auditResponse.EnsureSuccessStatusCode();
        var logs = (await auditResponse.Content.ReadFromJsonAsync<List<AuditLogResponse>>())!;

        Assert.Contains(logs, l => l.Action == AuditActions.EntitlementChanged && l.TargetId == FeatureCodes.RemoteUpdates);
    }

    [Fact]
    public async Task CoreLocalOperations_CannotBeDisabledViaAdminApi()
    {
        var admin = _factory.CreateAdminClient();
        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;

        var response = await admin.PutAsJsonAsync(
            $"api/admin/tenants/{tenant.Id}/entitlements/{FeatureCodes.CoreLocalOperations}",
            new UpdateEntitlementRequest { IsEnabled = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoints_RequireApiKey()
    {
        var anonymous = _factory.CreateClient();
        var response = await anonymous.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = "Should Not Work" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
