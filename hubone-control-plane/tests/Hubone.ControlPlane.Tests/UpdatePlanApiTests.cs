using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class UpdatePlanApiTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public UpdatePlanApiTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Device_OnlySeesItsOwnAssignedPlan()
    {
        var deviceA = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var deviceB = await UsageTestSupport.EnrollNewDeviceAsync(_factory);

        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, deviceA.DeviceId);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, deviceB.DeviceId);

        var release = await UpdateTestSupport.SeedPublishedReleaseAsync(_factory, "1.1.0");
        await UpdateTestSupport.SeedDeviceDeploymentAsync(_factory, release.Id, deviceA.DeviceId); // deviceA에게만 배포

        var clientA = _factory.CreateClient().WithDeviceAuth(deviceA.DeviceId, deviceA.DeviceCredential);
        var clientB = _factory.CreateClient().WithDeviceAuth(deviceB.DeviceId, deviceB.DeviceCredential);

        var planA = await clientA.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");
        var planB = await clientB.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");

        Assert.True(planA!.HasPlan);
        Assert.Equal("1.1.0", planA.TargetVersion);
        Assert.False(planB!.HasPlan); // deviceB에게는 배포된 게 없다 — deviceId를 바꿔치기할 방법 자체가 API에 없음
    }

    [Fact]
    public async Task WithdrawnRelease_IsNotServedToDeviceThatHasNotStartedInstalling()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, device.DeviceId);
        var release = await UpdateTestSupport.SeedPublishedReleaseAsync(_factory, "1.2.0");
        await UpdateTestSupport.SeedDeviceDeploymentAsync(_factory, release.Id, device.DeviceId);

        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);

        var beforeWithdraw = await client.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");
        Assert.True(beforeWithdraw!.HasPlan);

        await UpdateTestSupport.WithdrawReleaseAsync(_factory, release.Id);

        var afterWithdraw = await client.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");
        Assert.False(afterWithdraw!.HasPlan);
    }

    [Fact]
    public async Task SameFailedTargetVersion_IsNotOfferedAgainWithoutOperatorAction()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, device.DeviceId);
        var release = await UpdateTestSupport.SeedPublishedReleaseAsync(_factory, "1.3.0");
        await UpdateTestSupport.SeedDeviceDeploymentAsync(_factory, release.Id, device.DeviceId);

        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);

        var firstPlan = await client.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");
        Assert.True(firstPlan!.HasPlan);

        var completeResponse = await client.PostAsJsonAsync(
            $"api/devices/update-attempts/{firstPlan.AttemptId}/complete",
            new UpdateAttemptCompleteRequest { Status = "Failed", ErrorCode = "GRACEFUL_STOP_TIMEOUT" });
        completeResponse.EnsureSuccessStatusCode();

        var secondPlan = await client.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");
        Assert.False(secondPlan!.HasPlan); // 같은 deployment가 같은 실패 버전을 다시 제시하지 않는다.
    }

    [Fact]
    public async Task CompletionIsReflectedInDeviceVersionAndAdminHistory()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, device.DeviceId);
        var release = await UpdateTestSupport.SeedPublishedReleaseAsync(_factory, "1.4.0");
        await UpdateTestSupport.SeedDeviceDeploymentAsync(_factory, release.Id, device.DeviceId);

        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var plan = await client.GetFromJsonAsync<UpdatePlanResponse>("api/devices/update-plan");

        await client.PostAsJsonAsync($"api/devices/update-attempts/{plan!.AttemptId}/complete",
            new UpdateAttemptCompleteRequest { Status = "Succeeded", InstalledVersion = "1.4.0" });

        var admin = _factory.CreateAdminClient();
        var history = await admin.GetFromJsonAsync<List<DeviceUpdateAttemptResponse>>($"api/admin/devices/{device.DeviceId}/update-history");
        Assert.Contains(history!, a => a.TargetVersion == "1.4.0" && a.Status == "Succeeded");

        var deviceDetail = await admin.GetFromJsonAsync<DeviceDetailResponse>($"api/admin/devices/{device.DeviceId}");
        Assert.Equal("1.4.0", deviceDetail!.CurrentAppVersion);
    }
}
