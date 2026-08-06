using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageAlertDedupeTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UsageAlertDedupeTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ThresholdAlerts_AreNotDuplicated_AcrossMultipleIngestionsInSamePeriod()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, includedQuantity: 100);
        var client = _factory.CreateClient().WithDeviceAuth(enrolled.DeviceId, enrolled.DeviceCredential);

        // 1차: 55% 도달 -> 50% 임계치 알림 1건 발생해야 함.
        await client.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto> { NewEvent(service.ServiceCode, 55) },
        });

        // 2차, 3차: 여전히 50%~79% 구간 — 50% 알림이 또 발생하면 안 된다.
        await client.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto> { NewEvent(service.ServiceCode, 5) },
        });
        await client.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto> { NewEvent(service.ServiceCode, 5) },
        });

        var admin = _factory.CreateAdminClient();
        var alerts = await admin.GetFromJsonAsync<List<UsageAlertResponse>>($"api/admin/tenants/{enrolled.TenantId}/usage/alerts?serviceCode={service.ServiceCode}");

        var fiftyPercentAlerts = alerts!.Where(a => a.AlertType == "ThresholdReached" && a.Message.Contains("50%")).ToList();
        Assert.Single(fiftyPercentAlerts);

        // 4차: 80%를 넘기면 80% 알림이 "새로" 하나 더 생겨야 한다 (50%와는 별개 dedupe 키).
        await client.PostAsJsonAsync("api/devices/usage-events/batch", new UsageEventBatchRequest
        {
            Events = new List<UsageEventDto> { NewEvent(service.ServiceCode, 20) },
        });

        var alertsAfter80 = await admin.GetFromJsonAsync<List<UsageAlertResponse>>($"api/admin/tenants/{enrolled.TenantId}/usage/alerts?serviceCode={service.ServiceCode}");
        var eightyPercentAlerts = alertsAfter80!.Where(a => a.AlertType == "ThresholdReached" && a.Message.Contains("80%")).ToList();
        Assert.Single(eightyPercentAlerts);

        // 50% 알림은 여전히 1건 그대로 (누적 재발송 없음).
        Assert.Single(alertsAfter80!.Where(a => a.AlertType == "ThresholdReached" && a.Message.Contains("50%")));
    }

    private static UsageEventDto NewEvent(string serviceCode, decimal quantity) => new()
    {
        EventId = Guid.NewGuid(),
        ServiceCode = serviceCode,
        OccurredAtUtc = DateTime.UtcNow,
        Quantity = quantity,
        Unit = "count",
        Status = "Accepted",
    };
}
