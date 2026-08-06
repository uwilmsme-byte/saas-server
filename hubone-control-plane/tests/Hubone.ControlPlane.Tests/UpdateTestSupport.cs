using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Updates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 3단계(원격 업데이트) 테스트 공용 셋업. Api는 manifest 서명 원문을 재검증하지 않으므로
/// (검증은 Updater 쪽 책임이며 Hubone.Updater.Tests에서 별도로 다룬다) 여기서는 자리표시자
/// ManifestJson/SignatureBase64로 충분하다.
/// </summary>
internal static class UpdateTestSupport
{
    public static async Task<SoftwareRelease> SeedPublishedReleaseAsync(
        ControlPlaneWebApplicationFactory factory, string version, string product = "HuboneServer", string? minimumSupportedVersion = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        // Api는 저장된 ManifestJson을 그대로 역직렬화해 device에게 돌려주므로(서명 재검증은 Updater 책임),
        // required 필드를 갖춘 유효한 manifest 형태여야 한다 — 서명 자체는 이 통합 테스트 범위 밖(Hubone.Updater.Tests에서 별도 검증).
        var manifest = new ReleaseManifest
        {
            Product = product,
            Version = version,
            Channel = "Beta",
            PublishedAtUtc = DateTime.UtcNow,
            ArtifactSha256 = new string('a', 64),
            ArtifactSizeBytes = 100,
            MinimumSupportedVersion = minimumSupportedVersion,
            RollbackCompatible = true,
        };

        var release = new SoftwareRelease
        {
            Product = product,
            Version = version,
            Channel = Domain.ReleaseChannel.Beta,
            Status = Domain.ReleaseStatus.Published,
            ArtifactUrl = $"test/{product}/{version}/artifact.bin",
            ArtifactSha256 = manifest.ArtifactSha256,
            ArtifactSizeBytes = manifest.ArtifactSizeBytes,
            ManifestJson = ReleaseManifestJson.Serialize(manifest),
            SignatureBase64 = "test-signature",
            MinimumSupportedVersion = minimumSupportedVersion,
            IsRollbackCompatible = true,
            PublishedAtUtc = DateTime.UtcNow,
        };
        db.SoftwareReleases.Add(release);
        await db.SaveChangesAsync();
        return release;
    }

    public static async Task WithdrawReleaseAsync(ControlPlaneWebApplicationFactory factory, Guid releaseId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var release = await db.SoftwareReleases.FirstAsync(r => r.Id == releaseId);
        release.Status = Domain.ReleaseStatus.Withdrawn;
        await db.SaveChangesAsync();
    }

    public static async Task<Deployment> SeedDeviceDeploymentAsync(ControlPlaneWebApplicationFactory factory, Guid releaseId, Guid deviceId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var deployment = new Deployment
        {
            ReleaseId = releaseId,
            TargetType = Domain.DeploymentTargetType.Device,
            TargetId = deviceId,
            RequestedBy = "test",
            Mode = Domain.DeploymentMode.Manual,
            Status = Domain.DeploymentStatus.Active,
        };
        db.Deployments.Add(deployment);
        await db.SaveChangesAsync();
        return deployment;
    }

    public static async Task<Guid> SeedDeviceUpdatePolicyAsync(
        ControlPlaneWebApplicationFactory factory, Guid deviceId, bool requireManualApproval = false,
        string windowStart = "00:00", string windowEnd = "23:59")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var ring = new UpdateRing { Name = $"ring-{Guid.NewGuid():N}" };
        db.UpdateRings.Add(ring);

        db.DeviceUpdatePolicies.Add(new DeviceUpdatePolicy
        {
            DeviceId = deviceId,
            UpdateRingId = ring.Id,
            AutoUpdateEnabled = true,
            RequireManualApproval = requireManualApproval,
            MaintenanceWindowStartLocalTime = windowStart,
            MaintenanceWindowEndLocalTime = windowEnd,
            AllowedDaysOfWeekCsv = "Mon,Tue,Wed,Thu,Fri,Sat,Sun",
        });
        await db.SaveChangesAsync();
        return ring.Id;
    }
}
