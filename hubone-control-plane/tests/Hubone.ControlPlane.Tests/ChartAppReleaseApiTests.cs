using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http.Headers;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.ControlPlane.Infrastructure.Options;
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
        const string made = "2026-12-31T12:00:00+09:00";
        var manifest = Encoding.UTF8.GetBytes($"{{ \"product\":\"HuboneChart\",\"version\":\"{UniqueVersion()}\",\"commit\":\"abc123\",\"made\":\"{made}\",\"size\":{zip.Length},\"sha256\":\"{hash}\",\"server_level\":2,\"notes\":\"raw\" }}");
        var signature = new byte[] { 0x30, 0x06, 0x02, 0x01, 0x01, 0x02, 0x01, 0x02 };
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        var release = await service.CreateAsync(manifest, signature, new MemoryStream(zip), ReleaseChannel.Beta, "test", default);
        Assert.Equal(manifest, release.OriginalManifestBytes);
        Assert.Equal(signature, release.OriginalSignatureBytes);
        Assert.Equal(hash, release.ArtifactSha256);
        Assert.Equal(DateTimeOffset.Parse(made).UtcDateTime, release.MadeAtUtc);
        var published = await scope.ServiceProvider.GetRequiredService<IReleaseService>().PublishAsync(release.Id, "test");
        Assert.Equal(ReleaseStatus.Published, published.Status);
        Assert.Equal(manifest, published.OriginalManifestBytes);
        Assert.Equal(signature, published.OriginalSignatureBytes);
    }

    [Fact]
    public async Task HttpUploadAcceptsArchiveLargerThanDefaultMultipartLimit()
    {
        const int length = 129 * 1024 * 1024;
        var artifact = new byte[length];
        var hash = Convert.ToHexString(SHA256.HashData(artifact)).ToLowerInvariant();
        var version = UniqueVersion();
        var manifest = Encoding.UTF8.GetBytes($"{{\"product\":\"HuboneChart\",\"version\":\"{version}\",\"commit\":\"large\",\"made\":\"2026-12-31T00:00:00Z\",\"size\":{length},\"sha256\":\"{hash}\",\"server_level\":1,\"notes\":\"large fixture\"}}");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Beta"), "channel");
        form.Add(new ByteArrayContent(manifest), "manifest", $"HuboneChart-{version}.json");
        form.Add(new ByteArrayContent([0x30, 0x01, 0x00]), "signature", $"HuboneChart-{version}.sig");
        form.Add(new ByteArrayContent(artifact), "artifact", $"HuboneChart-{version}.zip");
        using var response = await _factory.CreateAdminClient().PostAsync("api/admin/releases/hubone-chart", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task InterruptedUploadCleansTemporaryFileAndCanRetrySameVersion()
    {
        var version = UniqueVersion();
        var zip = Encoding.UTF8.GetBytes("retryable archive content");
        var manifest = Manifest(version, zip, zip.Length.ToString());
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        await Assert.ThrowsAsync<IOException>(() => service.CreateAsync(manifest, [0x30, 0x01], new FailingStream(), ReleaseChannel.Beta, "test", default));
        var root = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ControlPlaneOptions>>().Value.ArtifactStorageRootPath;
        var versionDirectory = Path.Combine(root, "HuboneChart", version);
        Assert.Empty(Directory.EnumerateFiles(versionDirectory, "*", SearchOption.TopDirectoryOnly));
        var release = await service.CreateAsync(manifest, [0x30, 0x01], new MemoryStream(zip), ReleaseChannel.Beta, "test", default);
        Assert.Equal(version, release.Version);

        var serverService = scope.ServiceProvider.GetRequiredService<IReleaseService>();
        var serverRequest = new CreateReleaseRequest("HuboneServer", "7.8.9", ReleaseChannel.Beta, null, null, 0, 0, true, 180, ["/healthz"], "test");
        await Assert.ThrowsAsync<IOException>(() => serverService.CreateDraftAsync(serverRequest, new FailingStream()));
        var serverRelease = await serverService.CreateDraftAsync(serverRequest, new MemoryStream(zip));
        Assert.Equal("7.8.9", serverRelease.Version);
    }

    [Fact]
    public async Task ConcurrentSameVersionUploadsHaveOneWinnerAndOneConflict()
    {
        var version = UniqueVersion();
        var zip = Encoding.UTF8.GetBytes("concurrent archive");
        var manifest = Manifest(version, zip, zip.Length.ToString());
        async Task<bool> Upload()
        {
            using var scope = _factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
            try
            {
                await service.CreateAsync(manifest, [0x30, 0x01], new MemoryStream(zip), ReleaseChannel.Beta, "test", default);
                return true;
            }
            catch (ReleaseVersionAlreadyExistsException) { return false; }
        }
        var outcomes = await Task.WhenAll(Task.Run(Upload), Task.Run(Upload));
        Assert.Single(outcomes.Where(x => x));
        Assert.Single(outcomes.Where(x => !x));
    }

    [Fact]
    public async Task HighestNumericVersionWinsAcrossChannelsWithoutUpdatePolicy()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var zip = Encoding.UTF8.GetBytes("tiny chart archive");
        await SeedChartAsync("0.9.0", zip, DeploymentTargetType.Tenant, device.TenantId, ReleaseStatus.Published, ReleaseChannel.Beta);
        await SeedChartAsync("0.10.0", zip, DeploymentTargetType.Tenant, device.TenantId, ReleaseStatus.Published, ReleaseChannel.Stable);
        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var release = await client.GetFromJsonAsync<ChartAppReleaseDto>("api/devices/chart-app-release");
        Assert.Equal("0.10.0", release!.Version);
    }

    [Fact]
    public async Task ChartDownloadSupportsRangeAndExpiredUrlCanBeRenewed()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);
        var zip = Encoding.UTF8.GetBytes("range capable artifact payload");
        var manifest = Manifest(UniqueVersion(), zip, zip.Length.ToString());
        using var scope = _factory.Services.CreateScope();
        var release = await scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>()
            .CreateAsync(manifest, [0x30, 0x01], new MemoryStream(zip), ReleaseChannel.Stable, "test", default);
        release = await scope.ServiceProvider.GetRequiredService<IReleaseService>().PublishAsync(release.Id, "test");
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        db.Deployments.Add(new Deployment { ReleaseId = release.Id, TargetType = DeploymentTargetType.Tenant, TargetId = device.TenantId, RequestedBy = "test", Status = DeploymentStatus.Active });
        await db.SaveChangesAsync();

        var client = _factory.CreateClient().WithDeviceAuth(device.DeviceId, device.DeviceCredential);
        var published = await client.GetFromJsonAsync<ChartAppReleaseDto>("api/devices/chart-app-release");
        Assert.InRange(published!.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));
        using var range = new HttpRequestMessage(HttpMethod.Get, published.ArtifactUrl);
        range.Headers.Range = new RangeHeaderValue(0, 3);
        using var partial = await _factory.CreateClient().SendAsync(range);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(4, (await partial.Content.ReadAsByteArrayAsync()).Length);

        var storage = scope.ServiceProvider.GetRequiredService<IArtifactStorage>();
        var expiredUrl = storage.CreatePresignedDownloadUrl(release.ArtifactUrl, TimeSpan.FromMinutes(-1));
        using var expired = await _factory.CreateClient().GetAsync(expiredUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        var renewed = await client.GetFromJsonAsync<ChartAppReleaseDto>("api/devices/chart-app-release");
        using var renewedResponse = await _factory.CreateClient().GetAsync(renewed!.ArtifactUrl);
        Assert.Equal(HttpStatusCode.OK, renewedResponse.StatusCode);
    }

    [Fact]
    public async Task UploadRejectsZipSizeOrHashMismatchAndDuplicateVersion()
    {
        var version = UniqueVersion();
        var zip = Encoding.UTF8.GetBytes("actual zip bytes");
        var manifest = Manifest(version, zip, "0");
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        await Assert.ThrowsAsync<ChartAppManifestException>(() => service.CreateAsync(manifest, [1, 2, 3], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));

        var wrongHash = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Manifest(version, zip, zip.Length.ToString()))
            .Replace(Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(), new string('0', 64), StringComparison.Ordinal));
        await Assert.ThrowsAsync<ChartAppManifestException>(() => service.CreateAsync(wrongHash, [1, 2, 3], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));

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
        var chart = await SeedChartAsync(UniqueVersion(), zip, DeploymentTargetType.Tenant, a.TenantId, ReleaseStatus.Published);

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

    [Fact]
    public async Task LegacyReleasePostRejectsHuboneChart()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("HuboneChart"), "product" },
            { new StringContent("1.2.3"), "version" },
            { new StringContent("Beta"), "channel" },
            { new ByteArrayContent([1, 2, 3]), "artifact", "chart.zip" },
        };
        using var response = await _factory.CreateAdminClient().PostAsync("api/admin/releases", form);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task ChartUploadValidatesManifestAndSignaturePartSizes()
    {
        using var client = _factory.CreateAdminClient();
        using var oversizedManifest = new MultipartFormDataContent
        {
            { new StringContent("Beta"), "channel" },
            { new ByteArrayContent(new byte[64 * 1024 + 1]), "manifest", "oversized.json" },
            { new ByteArrayContent([0x30]), "signature", "release.sig" },
            { new ByteArrayContent([1]), "artifact", "release.zip" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("api/admin/releases/hubone-chart", oversizedManifest)).StatusCode);
        using var oversizedSignature = new MultipartFormDataContent
        {
            { new StringContent("Beta"), "channel" },
            { new ByteArrayContent(Manifest("6.7.8", [1], "1")), "manifest", "release.json" },
            { new ByteArrayContent(new byte[1025]), "signature", "oversized.sig" },
            { new ByteArrayContent([1]), "artifact", "release.zip" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("api/admin/releases/hubone-chart", oversizedSignature)).StatusCode);
    }

    [Fact]
    public async Task InvalidVersionAndSha256AreRejected()
    {
        var zip = new byte[] { 1, 2, 3 };
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ChartAppReleaseService>();
        await Assert.ThrowsAsync<ChartAppManifestException>(() => service.CreateAsync(Manifest("01.2.3", zip, "3"), [0x30], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));
        var badHash = Encoding.UTF8.GetBytes("{\"product\":\"HuboneChart\",\"version\":\"1.2.3\",\"commit\":\"c\",\"made\":\"2026-12-31T00:00:00Z\",\"size\":3,\"sha256\":\"not-a-hash\",\"server_level\":1,\"notes\":\"\"}");
        await Assert.ThrowsAsync<ChartAppManifestException>(() => service.CreateAsync(badHash, [0x30], new MemoryStream(zip), ReleaseChannel.Beta, "test", default));
    }

    private static byte[] Manifest(string version, byte[] zip, string size) => Encoding.UTF8.GetBytes(
        $"{{\"product\":\"HuboneChart\",\"version\":\"{version}\",\"commit\":\"c\",\"made\":\"2026-12-31T00:00:00Z\",\"size\":{size},\"sha256\":\"{Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant()}\",\"server_level\":1,\"notes\":\"\"}}");

    private static string UniqueVersion() => $"{Random.Shared.Next(1000, int.MaxValue)}.0.0";

    private async Task<SoftwareRelease> SeedChartAsync(string version, byte[] zip, DeploymentTargetType targetType, Guid targetId, ReleaseStatus status, ReleaseChannel channel = ReleaseChannel.Beta)
    {
        var hash = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant();
        var bytes = Manifest(version, zip, zip.Length.ToString());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var release = new SoftwareRelease
        {
            Product = "HuboneChart", Version = version, Channel = channel, Status = status,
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
        public DateTime ExpiresAtUtc { get; set; }
    }

    private sealed class FailingStream : Stream
    {
        private int _readCount;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_readCount++ > 0) throw new IOException("simulated connection drop");
            buffer.Span[0] = 0x5a;
            return ValueTask.FromResult(1);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
