using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>4단계 필수 시나리오: 승인 게이팅, 체크섬 검증, 격리, 감사 로그, 원격조치 허용목록.</summary>
public class SupportDiagnosticFlowTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public SupportDiagnosticFlowTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    // 시나리오 #1: 승인 전에는 업로드 URL을 절대 내주지 않는다.
    [Fact]
    public async Task UploadUrl_IsRejected_WhenRequestNotApproved()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, device.TenantId, device.SiteId, device.DeviceId, profileCode);

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var resp = await deviceClient.PostAsJsonAsync(
            $"api/devices/diagnostic-requests/{request.Id}/upload-url", new DiagnosticUploadUrlRequest { ExpectedSizeBytes = 100 });

        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.False(await db.DiagnosticBundles.AnyAsync(b => b.DiagnosticRequestId == request.Id));
    }

    // 시나리오 #2: Rejected/Expired 상태에서도 수집(업로드 URL 발급)으로 넘어갈 수 없다.
    [Theory]
    [InlineData(DiagnosticRequestStatus.Rejected)]
    [InlineData(DiagnosticRequestStatus.Expired)]
    public async Task UploadUrl_IsRejected_ForTerminalNonApprovedStates(DiagnosticRequestStatus terminalStatus)
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, device.TenantId, device.SiteId, device.DeviceId, profileCode);
        await SupportTestSupport.SetDiagnosticRequestStatusDirectlyAsync(_factory, request.Id, terminalStatus);

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var resp = await deviceClient.PostAsJsonAsync(
            $"api/devices/diagnostic-requests/{request.Id}/upload-url", new DiagnosticUploadUrlRequest { ExpectedSizeBytes = 100 });

        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    // 시나리오 #9: 체크섬이 다르면 번들이 Available로 전환되지 않는다.
    [Fact]
    public async Task Complete_WithMismatchedChecksum_DoesNotMakeBundleAvailable()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, device.TenantId, device.SiteId, device.DeviceId, profileCode);
        await SupportTestSupport.SetDiagnosticRequestStatusDirectlyAsync(_factory, request.Id, DiagnosticRequestStatus.Approved);

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var uploadUrlResp = await deviceClient.PostAsJsonAsync(
            $"api/devices/diagnostic-requests/{request.Id}/upload-url", new DiagnosticUploadUrlRequest { ExpectedSizeBytes = 5 });
        uploadUrlResp.EnsureSuccessStatusCode();
        var uploadUrl = (await uploadUrlResp.Content.ReadFromJsonAsync<DiagnosticUploadUrlResponse>())!;

        var putResp = await deviceClient.PutAsync(uploadUrl.UploadUrl, new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("hello")));
        putResp.EnsureSuccessStatusCode();

        var completeResp = await deviceClient.PostAsJsonAsync($"api/devices/diagnostic-requests/{request.Id}/complete", new DiagnosticCompleteRequest
        {
            Outcome = "Succeeded",
            StorageObjectKey = uploadUrl.StorageObjectKey,
            Sha256 = new string('0', 64), // 일부러 틀린 체크섬
            SizeBytes = 5,
        });
        completeResp.EnsureSuccessStatusCode();
        var complete = (await completeResp.Content.ReadFromJsonAsync<DiagnosticCompleteResponse>())!;
        Assert.Equal(nameof(DiagnosticRequestStatus.Failed), complete.Status);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.False(await db.DiagnosticBundles.AnyAsync(b => b.DiagnosticRequestId == request.Id && b.Status == DiagnosticBundleStatus.Available));
    }

    // 시나리오 #13: 만료된 presigned 다운로드 URL은 더 이상 사용할 수 없다.
    [Fact]
    public void DownloadToken_ExpiredSignature_IsRejected()
    {
        var storage = _factory.Services.GetRequiredService<Hubone.ControlPlane.Infrastructure.Services.Updates.IArtifactStorage>();
        var url = storage.CreatePresignedDownloadUrl("diagnostics/whatever/bundle.zip", TimeSpan.FromSeconds(-1));
        var query = new Uri("http://localhost" + url).Query;
        var parsed = System.Web.HttpUtility.ParseQueryString(query);

        var ok = storage.TryValidateDownloadToken(parsed["key"]!, long.Parse(parsed["exp"]!), parsed["sig"]!, out var reason);
        Assert.False(ok);
        Assert.Equal("EXPIRED", reason);
    }

    // 시나리오 #3: device는 자기 앞으로 온 요청만 볼 수 있다.
    [Fact]
    public async Task PendingSupportRequests_OnlyReturnsRequestsForThatDevice()
    {
        var deviceA = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var deviceB = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, deviceA.TenantId, deviceA.SiteId, deviceA.DeviceId, profileCode);

        var clientA = _factory.CreateClient().WithDeviceAuth(deviceA.DeviceId, deviceA.DeviceCredential);
        var clientB = _factory.CreateClient().WithDeviceAuth(deviceB.DeviceId, deviceB.DeviceCredential);

        var pendingA = (await (await clientA.GetAsync("api/devices/support-requests")).Content.ReadFromJsonAsync<PendingSupportRequestsResponse>())!;
        var pendingB = (await (await clientB.GetAsync("api/devices/support-requests")).Content.ReadFromJsonAsync<PendingSupportRequestsResponse>())!;

        Assert.Contains(pendingA.DiagnosticRequests, r => r.RequestId == request.Id);
        Assert.DoesNotContain(pendingB.DiagnosticRequests, r => r.RequestId == request.Id);
    }

    // 시나리오 #4: 번들 조회/다운로드-URL 발급/삭제는 tenant로 스코프된다 — 다른 tenant는 404.
    [Fact]
    public async Task AdminBundleAccess_IsIsolatedByTenant()
    {
        var deviceA = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var deviceB = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, deviceA.TenantId, deviceA.SiteId, deviceA.DeviceId, profileCode);
        var bundleId = await UploadCompletedBundleAsync(deviceA, request.Id);

        // deviceB의 tenant로 같은 bundleId를 조회하면 404여야 한다(다른 tenant 소속이므로).
        var resp = await admin.PostAsync($"api/admin/tenants/{deviceB.TenantId}/diagnostics/bundles/{bundleId}/download-url", content: null);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);

        var okResp = await admin.PostAsync($"api/admin/tenants/{deviceA.TenantId}/diagnostics/bundles/{bundleId}/download-url", content: null);
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
    }

    // 시나리오 #14: request 생성→승인→업로드→download-url 발급까지 전체 흐름이 감사 로그에 남는다.
    [Fact]
    public async Task FullFlow_ProducesCompleteAuditTrail()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var profileCode = await SupportTestSupport.SeedDiagnosticProfileAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var request = await SupportTestSupport.CreateDiagnosticRequestAsync(admin, device.TenantId, device.SiteId, device.DeviceId, profileCode);

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        // Requested→DeliveredToDevice는 polling(GET support-requests) 시 서버가 자동으로 전이시킨다.
        (await deviceClient.GetAsync("api/devices/support-requests")).EnsureSuccessStatusCode();
        (await deviceClient.PostAsJsonAsync($"api/devices/diagnostic-requests/{request.Id}/status",
            new DiagnosticRequestStatusUpdateRequest { Status = "AwaitingClinicApproval" })).EnsureSuccessStatusCode();
        (await deviceClient.PostAsJsonAsync($"api/devices/diagnostic-requests/{request.Id}/status",
            new DiagnosticRequestStatusUpdateRequest { Status = "Approved", DecidedBy = "staff1" })).EnsureSuccessStatusCode();

        var bundleId = await UploadCompletedBundleAsync(device, request.Id);
        await admin.PostAsync($"api/admin/tenants/{device.TenantId}/diagnostics/bundles/{bundleId}/download-url", content: null);
        await admin.DeleteAsync($"api/admin/tenants/{device.TenantId}/diagnostics/bundles/{bundleId}");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var actions = await db.AuditLogs.Where(a => a.TenantId == device.TenantId).Select(a => a.Action).ToListAsync();

        Assert.Contains(AuditActions.DiagnosticRequestCreated, actions);
        Assert.Contains(AuditActions.DiagnosticRequestApproved, actions);
        Assert.Contains(AuditActions.DiagnosticBundleUploaded, actions);
        Assert.Contains(AuditActions.DiagnosticBundleDownloadUrlIssued, actions);
        Assert.Contains(AuditActions.DiagnosticBundleDeleted, actions);
    }

    // 시나리오 #15: shell.execute류 임의 문자열은 애초에 RemoteActionRequest를 만들 수 없다.
    [Theory]
    [InlineData("shell.execute")]
    [InlineData("file.read.arbitrary")]
    [InlineData("database.query.arbitrary")]
    [InlineData("asterisk.command.arbitrary")]
    public async Task RemoteAction_DisallowedActionCode_CannotBeCreated(string forbiddenCode)
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var admin = _factory.CreateAdminClient();

        var resp = await admin.PostAsJsonAsync($"api/admin/tenants/{device.TenantId}/remote-actions",
            new CreateRemoteActionRequestRequest { DeviceId = device.DeviceId, ActionCode = forbiddenCode });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.False(await db.RemoteActionRequests.AnyAsync(a => a.DeviceId == device.DeviceId));
    }

    // 시나리오 #16: 허용된 5개 action이라도 병원 승인(Approved→Executing) 전에는 complete를 받아주지 않는다.
    [Fact]
    public async Task RemoteAction_Complete_IsRejected_BeforeApprovalAndExecution()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var admin = _factory.CreateAdminClient();
        var createResp = await admin.PostAsJsonAsync($"api/admin/tenants/{device.TenantId}/remote-actions",
            new CreateRemoteActionRequestRequest { DeviceId = device.DeviceId, ActionCode = "ServiceStatusRefresh" });
        createResp.EnsureSuccessStatusCode();
        var action = (await createResp.Content.ReadFromJsonAsync<RemoteActionRequestResponse>())!;

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var completeResp = await deviceClient.PostAsJsonAsync($"api/devices/remote-actions/{action.Id}/complete",
            new RemoteActionCompleteRequest { Outcome = "Succeeded" });

        Assert.Equal(HttpStatusCode.Conflict, completeResp.StatusCode);
    }

    private async Task<Guid> UploadCompletedBundleAsync(UsageTestSupport.EnrolledDevice device, Guid requestId)
    {
        await SupportTestSupport.SetDiagnosticRequestStatusDirectlyAsync(_factory, requestId, DiagnosticRequestStatus.Approved);

        var deviceClient = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var uploadUrlResp = await deviceClient.PostAsJsonAsync(
            $"api/devices/diagnostic-requests/{requestId}/upload-url", new DiagnosticUploadUrlRequest { ExpectedSizeBytes = 5 });
        uploadUrlResp.EnsureSuccessStatusCode();
        var uploadUrl = (await uploadUrlResp.Content.ReadFromJsonAsync<DiagnosticUploadUrlResponse>())!;

        var bytes = System.Text.Encoding.UTF8.GetBytes("hello");
        var putResp = await deviceClient.PutAsync(uploadUrl.UploadUrl, new ByteArrayContent(bytes));
        putResp.EnsureSuccessStatusCode();

        var sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        var completeResp = await deviceClient.PostAsJsonAsync($"api/devices/diagnostic-requests/{requestId}/complete", new DiagnosticCompleteRequest
        {
            Outcome = "Succeeded",
            StorageObjectKey = uploadUrl.StorageObjectKey,
            Sha256 = sha256,
            SizeBytes = bytes.Length,
        });
        completeResp.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var bundle = await db.DiagnosticBundles.FirstAsync(b => b.DiagnosticRequestId == requestId);
        return bundle.Id;
    }
}
