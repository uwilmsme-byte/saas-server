using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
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

    /// <summary>
    /// 관리자 API로 tenant 전용 portal API key를 먼저 발급받은 뒤, 그 키를 헤더에 붙인 클라이언트를 반환한다.
    /// 5단계 Portal Billing API 테스트(BillingPortalDto 응답에 내부정보가 없는지 확인 등)가 사용한다.
    /// </summary>
    public async Task<HttpClient> CreatePortalClientAsync(Guid tenantId)
    {
        using var admin = CreateAdminClient();
        var resp = await admin.PostAsync($"api/admin/tenants/{tenantId}/portal-api-keys", content: null);
        resp.EnsureSuccessStatusCode();
        var body = (await resp.Content.ReadFromJsonAsync<IssuePortalApiKeyResponse>())!;

        var client = CreateClient();
        client.DefaultRequestHeaders.Add(PortalAuthHeaders.TenantId, tenantId.ToString());
        client.DefaultRequestHeaders.Add(PortalAuthHeaders.ApiKey, body.ApiKey);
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
