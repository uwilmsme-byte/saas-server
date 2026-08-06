using System.Net.Http.Json;
using Hubone.Shared.Dto;
using Hubone.Shared.Usage;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageAuthorizationApiTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UsageAuthorizationApiTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Authorize_WhenRequiredFeatureEntitlementInactive_IsDenied()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, featureEntitlementActive: false);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var response = await client.PostAsJsonAsync("api/devices/usage-authorizations", new UsageAuthorizationRequest
        {
            ServiceCode = service.ServiceCode,
            RequestedQuantity = 1,
        });
        response.EnsureSuccessStatusCode();
        var body = (await response.Content.ReadFromJsonAsync<UsageAuthorizationResponse>())!;

        Assert.Equal(nameof(UsageAuthorizationDecision.Denied), body.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.EntitlementInactive, body.ReasonCode);
    }

    [Fact]
    public async Task Authorize_WithinIncludedQuantity_IsApproved()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, includedQuantity: 100);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var response = await client.PostAsJsonAsync("api/devices/usage-authorizations", new UsageAuthorizationRequest
        {
            ServiceCode = service.ServiceCode,
            RequestedQuantity = 10,
        });
        var body = (await response.Content.ReadFromJsonAsync<UsageAuthorizationResponse>())!;

        Assert.Equal(nameof(UsageAuthorizationDecision.Approved), body.Decision);
        Assert.Equal(10, body.ApprovedQuantity);
    }

    [Fact]
    public async Task Complete_WithFailedOutcome_DoesNotCountTowardConsumedQuantity()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, includedQuantity: 100);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var authResp = await client.PostAsJsonAsync("api/devices/usage-authorizations", new UsageAuthorizationRequest
        {
            ServiceCode = service.ServiceCode,
            RequestedQuantity = 20,
        });
        var auth = (await authResp.Content.ReadFromJsonAsync<UsageAuthorizationResponse>())!;
        Assert.Equal(nameof(UsageAuthorizationDecision.Approved), auth.Decision);

        // 실제 외부 호출은 실패했다고 보고 — 승인되었더라도 확정 소비량에는 반영되면 안 된다.
        var completeResp = await client.PostAsJsonAsync(
            $"api/devices/usage-authorizations/{auth.AuthorizationId}/complete",
            new UsageCompletionRequest { ActualQuantity = 20, Outcome = "Failed" });
        completeResp.EnsureSuccessStatusCode();
        var completion = (await completeResp.Content.ReadFromJsonAsync<UsageCompletionResponse>())!;
        Assert.Equal("Rejected", completion.Status);

        var consumed = await UsageTestSupport.GetConsumedQuantityAsync(_factory, enrolled.TenantId, service.ServiceCode);
        Assert.Equal(0, consumed);
    }

    [Fact]
    public async Task Complete_WithSucceededOutcome_CountsTowardConsumedQuantity()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, includedQuantity: 100);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var authResp = await client.PostAsJsonAsync("api/devices/usage-authorizations", new UsageAuthorizationRequest
        {
            ServiceCode = service.ServiceCode,
            RequestedQuantity = 12,
        });
        var auth = (await authResp.Content.ReadFromJsonAsync<UsageAuthorizationResponse>())!;

        var completeResp = await client.PostAsJsonAsync(
            $"api/devices/usage-authorizations/{auth.AuthorizationId}/complete",
            new UsageCompletionRequest { ActualQuantity = 12, Outcome = "Succeeded" });
        completeResp.EnsureSuccessStatusCode();

        var consumed = await UsageTestSupport.GetConsumedQuantityAsync(_factory, enrolled.TenantId, service.ServiceCode);
        Assert.Equal(12, consumed);
    }
}
