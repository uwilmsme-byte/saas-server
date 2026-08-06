using System.Net.Http.Json;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageIngestionTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UsageIngestionTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private static UsageEventDto MakeEvent(string serviceCode, Guid eventId, decimal quantity, DateTime occurredAtUtc, string status = "Accepted")
        => new()
        {
            EventId = eventId,
            ServiceCode = serviceCode,
            OccurredAtUtc = occurredAtUtc,
            Quantity = quantity,
            Unit = "count",
            Status = status,
        };

    [Fact]
    public async Task SameEventId_SubmittedMultipleTimes_IsOnlyAppliedOnce()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var eventId = Guid.NewGuid();
        var request = new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto> { MakeEvent(service.ServiceCode, eventId, 5, DateTime.UtcNow) },
        };

        var first = await client.PostAsJsonAsync("api/devices/usage-events/batch", request);
        first.EnsureSuccessStatusCode();
        var firstBody = (await first.Content.ReadFromJsonAsync<UsageEventBatchResponse>())!;
        Assert.Contains(eventId, firstBody.AcceptedEventIds);

        // 같은 EventId를 3번 더 재전송 (재시도를 흉내) — 매번 성공 응답이지만 반영은 처음 1번뿐이어야 한다.
        for (var i = 0; i < 3; i++)
        {
            var retry = await client.PostAsJsonAsync("api/devices/usage-events/batch", request);
            retry.EnsureSuccessStatusCode();
            var retryBody = (await retry.Content.ReadFromJsonAsync<UsageEventBatchResponse>())!;
            Assert.Contains(eventId, retryBody.AlreadyExistedEventIds);
        }

        var consumed = await UsageTestSupport.GetConsumedQuantityAsync(_factory, enrolled.TenantId, service.ServiceCode);
        Assert.Equal(5, consumed);
    }

    [Fact]
    public async Task FailedOrCancelledEvents_DoNotCountTowardConsumedQuantity()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var now = DateTime.UtcNow;
        var request = new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto>
            {
                MakeEvent(service.ServiceCode, Guid.NewGuid(), 10, now, status: "Rejected"),
                MakeEvent(service.ServiceCode, Guid.NewGuid(), 7, now, status: "Cancelled"),
                MakeEvent(service.ServiceCode, Guid.NewGuid(), 3, now, status: "Accepted"),
            },
        };

        var response = await client.PostAsJsonAsync("api/devices/usage-events/batch", request);
        response.EnsureSuccessStatusCode();

        var consumed = await UsageTestSupport.GetConsumedQuantityAsync(_factory, enrolled.TenantId, service.ServiceCode);
        Assert.Equal(3, consumed); // Rejected(10)/Cancelled(7)는 반영되지 않고 Accepted(3)만 반영
    }

    [Fact]
    public async Task NewBillingPeriod_CreatesSeparateSummary_WithIsolatedConsumedQuantity()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        var thisMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 15, 0, 0, 0, DateTimeKind.Utc);
        var lastMonth = thisMonth.AddMonths(-1);

        var request = new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto>
            {
                MakeEvent(service.ServiceCode, Guid.NewGuid(), 40, lastMonth),
                MakeEvent(service.ServiceCode, Guid.NewGuid(), 15, thisMonth),
            },
        };

        var response = await client.PostAsJsonAsync("api/devices/usage-events/batch", request);
        response.EnsureSuccessStatusCode();

        var admin = _factory.CreateAdminClient();
        var thisMonthResp = await admin.GetAsync($"api/admin/tenants/{enrolled.TenantId}/usage/summary?period={thisMonth:yyyy-MM}");
        var lastMonthResp = await admin.GetAsync($"api/admin/tenants/{enrolled.TenantId}/usage/summary?period={lastMonth:yyyy-MM}");

        var thisMonthSummary = (await thisMonthResp.Content.ReadFromJsonAsync<Hubone.ControlPlane.Api.Dto.TenantUsageSummaryResponse>())!;
        var lastMonthSummary = (await lastMonthResp.Content.ReadFromJsonAsync<Hubone.ControlPlane.Api.Dto.TenantUsageSummaryResponse>())!;

        var thisMonthQuantity = thisMonthSummary.Services.First(s => s.Policy.ServiceCode == service.ServiceCode).Policy.ConsumedQuantity;
        var lastMonthQuantity = lastMonthSummary.Services.First(s => s.Policy.ServiceCode == service.ServiceCode).Policy.ConsumedQuantity;

        Assert.Equal(15, thisMonthQuantity);
        Assert.Equal(40, lastMonthQuantity);
    }
}
