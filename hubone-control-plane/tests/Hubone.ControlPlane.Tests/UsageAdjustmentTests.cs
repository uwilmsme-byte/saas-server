using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UsageAdjustmentTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UsageAdjustmentTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ManualAdjustment_CreatesSeparateEvent_AndDoesNotRewriteLedger()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId, includedQuantity: 100);
        var admin = _factory.CreateAdminClient();

        var before = await admin.GetFromJsonAsync<List<UsageEventAdminResponse>>($"api/admin/tenants/{enrolled.TenantId}/usage/events");
        var beforeCount = before!.Count;

        var response = await admin.PostAsJsonAsync($"api/admin/tenants/{enrolled.TenantId}/usage/adjustments", new UsageAdjustmentRequest
        {
            ServiceCode = service.ServiceCode,
            QuantityDelta = 25,
            Reason = "고객 문의로 사용량 재계산 반영",
        });
        response.EnsureSuccessStatusCode();
        var result = (await response.Content.ReadFromJsonAsync<UsageAdjustmentResponse>())!;
        Assert.Equal(25, result.NewConsumedQuantity);

        var after = await admin.GetFromJsonAsync<List<UsageEventAdminResponse>>($"api/admin/tenants/{enrolled.TenantId}/usage/events");
        Assert.Equal(beforeCount + 1, after!.Count);

        var adjustmentEvent = after.First(e => e.EventId == result.EventId);
        Assert.Equal("ManualAdjustment", adjustmentEvent.Source);
        Assert.Equal(25, adjustmentEvent.Quantity);

        // 기존 이벤트(있었다면)는 그대로 — 새 이벤트가 하나 "추가"된 것이지 원장을 고친 게 아니다.
        Assert.All(before, e => Assert.Contains(after, a => a.EventId == e.EventId));
    }

    [Fact]
    public async Task ManualAdjustment_WithoutReason_IsRejected()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId);
        var admin = _factory.CreateAdminClient();

        var response = await admin.PostAsJsonAsync($"api/admin/tenants/{enrolled.TenantId}/usage/adjustments", new UsageAdjustmentRequest
        {
            ServiceCode = service.ServiceCode,
            QuantityDelta = 10,
            Reason = "",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ManualAdjustment_And_PolicyChange_AreBothRecordedInAuditLog()
    {
        var enrolled = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var service = await UsageTestSupport.SeedUsageServiceAsync(_factory, enrolled.TenantId);
        var admin = _factory.CreateAdminClient();

        await admin.PostAsJsonAsync($"api/admin/tenants/{enrolled.TenantId}/usage/adjustments", new UsageAdjustmentRequest
        {
            ServiceCode = service.ServiceCode,
            QuantityDelta = 5,
            Reason = "테스트 보정",
        });

        await admin.PutAsJsonAsync($"api/admin/tenants/{enrolled.TenantId}/usage/policies/{service.ServiceCode}", new UpdateUsagePolicyRequest
        {
            IncludedQuantityOverride = 500,
            IsEnabled = true,
        });

        var logs = await admin.GetFromJsonAsync<List<AuditLogResponse>>($"api/admin/audit-logs?tenantId={enrolled.TenantId}");

        Assert.Contains(logs!, l => l.Action == AuditActions.UsageManualAdjustment);
        Assert.Contains(logs!, l => l.Action == AuditActions.UsagePolicyChanged);
    }
}
