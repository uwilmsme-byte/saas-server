using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageTenantIsolationTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UsageTenantIsolationTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task DeviceOfTenantA_CannotAffectOrLeakIntoTenantB_UsageData()
    {
        var deviceA = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var deviceB = await UsageTestSupport.EnrollNewDeviceAsync(_factory);

        var serviceA = await UsageTestSupport.SeedUsageServiceAsync(_factory, deviceA.TenantId, includedQuantity: 1000);
        var serviceB = await UsageTestSupport.SeedUsageServiceAsync(_factory, deviceB.TenantId, includedQuantity: 1000);

        var clientA = _factory.CreateClient().WithDeviceAuth(deviceA.DeviceId, deviceA.DeviceCredential);
        var clientB = _factory.CreateClient().WithDeviceAuth(deviceB.DeviceId, deviceB.DeviceCredential);

        // Device API 요청 본문에는 tenantId가 아예 없다 — device credential이 곧 tenant 소속을 결정한다.
        await clientA.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto>
            {
                new() { EventId = Guid.NewGuid(), ServiceCode = serviceA.ServiceCode, OccurredAtUtc = DateTime.UtcNow, Quantity = 77, Unit = "count", Status = "Accepted" },
            },
        });
        await clientB.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto>
            {
                new() { EventId = Guid.NewGuid(), ServiceCode = serviceB.ServiceCode, OccurredAtUtc = DateTime.UtcNow, Quantity = 33, Unit = "count", Status = "Accepted" },
            },
        });

        var admin = _factory.CreateAdminClient();

        var eventsA = await admin.GetFromJsonAsync<List<UsageEventAdminResponse>>($"api/admin/tenants/{deviceA.TenantId}/usage/events");
        var eventsB = await admin.GetFromJsonAsync<List<UsageEventAdminResponse>>($"api/admin/tenants/{deviceB.TenantId}/usage/events");

        Assert.All(eventsA!, e => Assert.Equal(serviceA.ServiceCode, e.ServiceCode));
        Assert.All(eventsB!, e => Assert.Equal(serviceB.ServiceCode, e.ServiceCode));
        Assert.DoesNotContain(eventsA!, e => e.ServiceCode == serviceB.ServiceCode);
        Assert.DoesNotContain(eventsB!, e => e.ServiceCode == serviceA.ServiceCode);

        var consumedA = await UsageTestSupport.GetConsumedQuantityAsync(_factory, deviceA.TenantId, serviceA.ServiceCode);
        var consumedB = await UsageTestSupport.GetConsumedQuantityAsync(_factory, deviceB.TenantId, serviceB.ServiceCode);
        Assert.Equal(77, consumedA);
        Assert.Equal(33, consumedB);
    }
}
