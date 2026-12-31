using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public sealed class ChartAppReleaseApiTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;
    public ChartAppReleaseApiTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task UploadPreservesOriginalManifestAndDerSignatureBytes()
    {
        var zip = Encoding.UTF8.GetBytes("chart zip fixture");
        var hash = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant();
        var manifest = Encoding.UTF8.GetBytes($"{{ \"product\":\"HuboneChart\",\"version\":\"{Guid.NewGuid():N}\",\"commit\":\"abc123\",\"made\":\"2026-12-31T00:00:00Z\",\"size\":{zip.Length},\"sha256\":\"{hash}\",\"server_level\":2,\"notes\":\"raw\" }}");
        var signature = new byte[] { 0x30, 0x06, 0x02, 0x01, 0x01, 0x02, 0x01, 0x02 };
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        var release = await service.CreateAsync(manifest, signature, new MemoryStream(zip), ReleaseChannel.Beta, "test", default);
        Assert.Equal(manifest, release.OriginalManifestBytes);
        Assert.Equal(signature, release.OriginalSignatureBytes);
        Assert.Equal(hash, release.ArtifactSha256);
        var published = await scope.ServiceProvider.GetRequiredService<IReleaseService>().PublishAsync(release.Id, "test");
        Assert.Equal(ReleaseStatus.Published, published.Status);
        Assert.Equal(manifest, published.OriginalManifestBytes);
        Assert.Equal(signature, published.OriginalSignatureBytes);
    }

    [Fact]
    public async Task UploadRejectsZipSizeOrHashMismatchAndDuplicateVersion()
    {
        var version = Guid.NewGuid().ToString("N");
        var zip = Encoding.UTF8.GetBytes("actual zip bytes");
        var manifest = Manifest(version, zip, "0");
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        await Assert.ThrowsAsync<ChartAppManifestException>(() => service.CreateAsync(manifest, [1, 2, 3], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));

        manifest = Manifest(version, zip, zip.Length.ToString());
        await service.CreateAsync(manifest, [1, 2, 3], new MemoryStream(zip), ReleaseChannel.Beta, "test", default);
        await Assert.ThrowsAsync<ReleaseVersionAlreadyExistsException>(() => service.CreateAsync(manifest, [1, 2, 3], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));
    }

    [Fact]
    public async Task ChartAndServerReleaseQueriesStaySeparateAndTenantScopedAndWithdrawalHidesChart()
    {
        var a = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var b = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, a.DeviceId);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, b.DeviceId);
        var zip = Encoding.UTF8.GetBytes("chart");
        var chart = await SeedChartAsync("chart-" + Guid.NewGuid().ToString("N"), zip, DeploymentTargetType.Tenant, a.TenantId, ReleaseStatus.Published);

        var clientA = _factory.CreateClient().WithDeviceAuth(a.DeviceId, a.DeviceCredential);
        var clientB = _factory.CreateClient().WithDeviceAuth(b.DeviceId, b.DeviceCredential);
        var chartA = await clientA.GetFromJsonAsync<ChartAppReleaseDto>("api/devices/chart-app-release");
        var chartB = await clientB.GetAsync("api/devices/chart-app-release");
        var serverPlan = await clientA.GetFromJsonAsync<Hubone.Shared.Dto.UpdatePlanResponse>("api/devices/update-plan");

        Assert.NotNull(chartA);
        Assert.Equal(chart.OriginalManifestBytes, Convert.FromBase64String(chartA!.ManifestBase64));
        Assert.Equal(chart.OriginalSignatureBytes, Convert.FromBase64String(chartA.SignatureBase64));
        Assert.False(string.IsNullOrWhiteSpace(chartA.ArtifactUrl));
        Assert.Equal(HttpStatusCode.NoContent, chartB.StatusCode);
        Assert.False(serverPlan!.HasPlan);

        using (var attemptScope = _factory.Services.CreateScope())
        {
            var db = attemptScope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var deployment = await db.Deployments.FirstAsync(d => d.ReleaseId == chart.Id);
            db.DeviceUpdateAttempts.Add(new DeviceUpdateAttempt
            {
                DeploymentId = deployment.Id, DeviceId = a.DeviceId, TargetVersion = chart.Version,
                Status = UpdateAttemptStatus.Stopping,
            });
            await db.SaveChangesAsync();
        }
        serverPlan = await clientA.GetFromJsonAsync<Hubone.Shared.Dto.UpdatePlanResponse>("api/devices/update-plan");
        Assert.False(serverPlan!.HasPlan); // committed chart attempt must not leak into the Linux server updater.

        await UpdateTestSupport.WithdrawReleaseAsync(_factory, chart.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await clientA.GetAsync("api/devices/chart-app-release")).StatusCode);
    }

    [Fact]
    public async Task HuboneServerReleaseDoesNotAppearInChartAppLookup()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        await UpdateTestSupport.SeedDeviceUpdatePolicyAsync(_factory, device.DeviceId);
        var release = await UpdateTestSupport.SeedPublishedReleaseAsync(_factory, "server-" + Guid.NewGuid().ToString("N"));
        await UpdateTestSupport.SeedDeviceDeploymentAsync(_factory, release.Id, device.DeviceId);
        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("api/devices/chart-app-release")).StatusCode);
    }

    private static byte[] Manifest(string version, byte[] zip, string size) => Encoding.UTF8.GetBytes(
        $"{{\"product\":\"HuboneChart\",\"version\":\"{version}\",\"commit\":\"c\",\"made\":\"2026-12-31T00:00:00Z\",\"size\":{size},\"sha256\":\"{Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant()}\",\"server_level\":1,\"notes\":\"\"}}");

    private async Task<SoftwareRelease> SeedChartAsync(string version, byte[] zip, DeploymentTargetType targetType, Guid targetId, ReleaseStatus status)
    {
        var hash = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant();
        var bytes = Manifest(version, zip, zip.Length.ToString());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var release = new SoftwareRelease
        {
            Product = "HuboneChart", Version = version, Channel = ReleaseChannel.Beta, Status = status,
            ArtifactUrl = "HuboneChart/test/artifact.zip", ArtifactSha256 = hash, ArtifactSizeBytes = zip.Length,
            ManifestJson = string.Empty, SignatureBase64 = string.Empty,
            OriginalManifestBytes = bytes, OriginalSignatureBytes = [0x30, 0x01, 0x00],
        };
        db.SoftwareReleases.Add(release);
        db.Deployments.Add(new Deployment { ReleaseId = release.Id, TargetType = targetType, TargetId = targetId, RequestedBy = "test", Status = DeploymentStatus.Active });
        await db.SaveChangesAsync();
        return release;
    }

    private sealed class ChartAppReleaseDto
    {
        public required string Version { get; set; }
        public required string ManifestBase64 { get; set; }
        public required string SignatureBase64 { get; set; }
        public required string ArtifactUrl { get; set; }
    }
}
