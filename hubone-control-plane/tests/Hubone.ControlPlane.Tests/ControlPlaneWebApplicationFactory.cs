using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 통합 테스트용 WebApplicationFactory. Postgres 대신 in-memory Sqlite(연결 유지)를 사용하고,
/// Program.cs가 "Testing" 환경에서는 DbContext를 등록하지 않도록 되어 있으므로 여기서 직접 등록한다.
/// </summary>
public sealed class ControlPlaneWebApplicationFactory : WebApplicationFactory<Program>
{
    private SqliteConnection? _connection;
    private readonly string _artifactStorageRoot = Path.Combine(Path.GetTempPath(), $"hubone-artifacts-test-{Guid.NewGuid():N}");

    public string AdminApiKey { get; } = "test-admin-api-key";
    public int GracePeriodDays { get; } = 30;
    public string PublicKeyBase64 { get; private set; } = string.Empty;
    public string UpdateSigningPublicKeyBase64 { get; private set; } = string.Empty;

    public HttpClient CreateAdminClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(AdminAuthHeaders.ApiKey, AdminApiKey);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        var (_, seedBase64, publicKeyBase64) = Ed25519Signer.GenerateNew();
        PublicKeyBase64 = publicKeyBase64;

        var (_, updateSeedBase64, updatePublicKeyBase64) = Ed25519Signer.GenerateNew();
        UpdateSigningPublicKeyBase64 = updatePublicKeyBase64;

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ControlPlane:AdminApiKey"] = AdminApiKey,
                ["ControlPlane:SigningKeySeedBase64"] = seedBase64,
                ["ControlPlane:GracePeriodDays"] = GracePeriodDays.ToString(),
                ["ControlPlane:EnrollmentTokenTtlMinutes"] = "60",
                ["ControlPlane:DefaultEntitlementTtlDays"] = "35",
                ["ControlPlane:HeartbeatIntervalSeconds"] = "300",
                ["ControlPlane:EntitlementRefreshIntervalSeconds"] = "86400",
                ["ControlPlane:UpdateSigningKeySeedBase64"] = updateSeedBase64,
                ["ControlPlane:ArtifactStorageRootPath"] = _artifactStorageRoot,
            });
        });

        builder.ConfigureServices(services =>
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            services.AddDbContext<ControlPlaneDbContext>(opts => opts.UseSqlite(_connection));

            using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            db.Database.EnsureCreated();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection?.Dispose();
            try
            {
                if (Directory.Exists(_artifactStorageRoot))
                {
                    Directory.Delete(_artifactStorageRoot, recursive: true);
                }
            }
            catch
            {
                // best effort cleanup
            }
        }
    }
}
