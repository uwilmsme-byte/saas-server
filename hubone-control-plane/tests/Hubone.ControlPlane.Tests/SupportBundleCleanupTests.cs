using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>시나리오 #12: 보존기간이 지난 번들은 스토리지+DB 양쪽에서 스케줄 작업으로 정리된다.</summary>
public class SupportBundleCleanupTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public SupportBundleCleanupTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task CleanupExpiredBundlesAsync_DeletesFromStorageAndMarksDbDeleted()
    {
        var device = await UsageTestSupport.EnrollNewDeviceAsync(_factory);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IArtifactStorage>();

        var storageKey = storage.BuildKey("diagnostics", device.TenantId.ToString(), Guid.NewGuid().ToString(), "bundle.zip");
        await storage.SaveByKeyAsync(storageKey, new MemoryStream(System.Text.Encoding.UTF8.GetBytes("dummy")));
        Assert.True(storage.Exists(storageKey));

        var bundle = new DiagnosticBundle
        {
            DiagnosticRequestId = Guid.NewGuid(),
            TenantId = device.TenantId,
            DeviceId = device.DeviceId,
            ProfileCode = "test.profile",
            StorageObjectKey = storageKey,
            Sha256 = new string('a', 64),
            SizeBytes = 5,
            RedactionPolicyVersion = "1.0",
            BundleManifestJson = "{}",
            RetentionUntilUtc = DateTime.UtcNow.AddDays(-1), // 이미 만료됨
            Status = DiagnosticBundleStatus.Available,
        };
        db.DiagnosticBundles.Add(bundle);
        await db.SaveChangesAsync();

        var cleanup = scope.ServiceProvider.GetRequiredService<IBundleCleanupService>();
        var (considered, deleted, failed) = await cleanup.CleanupExpiredBundlesAsync();

        Assert.True(considered >= 1);
        Assert.True(deleted >= 1);
        Assert.Equal(0, failed);
        Assert.False(storage.Exists(storageKey));

        var reloaded = await db.DiagnosticBundles.AsNoTracking().FirstAsync(b => b.Id == bundle.Id);
        Assert.Equal(DiagnosticBundleStatus.Deleted, reloaded.Status);
    }
}
