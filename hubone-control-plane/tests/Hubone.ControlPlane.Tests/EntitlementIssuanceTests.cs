using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class EntitlementIssuanceTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public EntitlementIssuanceTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task IssuedEntitlement_IsSignedWithControlPlanePublicKey()
    {
        var admin = _factory.CreateAdminClient();

        var tenantResp = await admin.PostAsJsonAsync("api/admin/tenants", new CreateTenantRequest { Name = $"Clinic-{Guid.NewGuid():N}" });
        var tenant = (await tenantResp.Content.ReadFromJsonAsync<TenantResponse>())!;
        var siteResp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenant.Id}/sites", new CreateSiteRequest { Name = "Main" });
        var site = (await siteResp.Content.ReadFromJsonAsync<SiteResponse>())!;
        var tokenResp = await admin.PostAsync($"api/admin/sites/{site.Id}/enrollment-tokens", content: null);
        var token = (await tokenResp.Content.ReadFromJsonAsync<IssueEnrollmentTokenResponse>())!.Token;

        var deviceHttp = _factory.CreateClient();
        var enrollResp = await deviceHttp.PostAsJsonAsync("api/devices/enroll", new EnrollRequest
        {
            EnrollmentToken = token,
            Hostname = "hubone-server",
            DeviceType = "Server",
        });
        var enrolled = (await enrollResp.Content.ReadFromJsonAsync<EnrollResponse>())!;

        deviceHttp.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceId, enrolled.DeviceId.ToString());
        deviceHttp.DefaultRequestHeaders.Add(DeviceAuthHeaders.DeviceCredential, enrolled.DeviceCredential);

        var entitlementResp = await deviceHttp.GetAsync("api/devices/entitlement");
        entitlementResp.EnsureSuccessStatusCode();
        var signed = await entitlementResp.Content.ReadFromJsonAsync<SignedEntitlement>(EntitlementJson.Options);

        Assert.NotNull(signed);
        Assert.Equal(enrolled.DeviceId, signed!.Payload.DeviceId);
        Assert.True(signed.Payload.Features[FeatureCodes.CoreLocalOperations]);

        var verifier = Ed25519Verifier.FromPublicKeyBase64(_factory.PublicKeyBase64);
        var bytes = EntitlementJson.GetCanonicalBytes(signed.Payload);
        Assert.True(verifier.VerifyBase64(bytes, signed.SignatureBase64));
    }
}
