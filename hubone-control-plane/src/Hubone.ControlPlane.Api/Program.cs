using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Workers;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Seed;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ControlPlaneOptions>(builder.Configuration.GetSection(ControlPlaneOptions.SectionName));

var isTesting = builder.Environment.IsEnvironment("Testing");

if (!isTesting)
{
    var connectionString = builder.Configuration.GetConnectionString("ControlPlaneDb")
        ?? Environment.GetEnvironmentVariable("CONTROLPLANE_DB_CONNECTION");

    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "ConnectionStrings:ControlPlaneDb (or CONTROLPLANE_DB_CONNECTION env var) must be configured.");
    }

    builder.Services.AddDbContext<ControlPlaneDbContext>(opts => opts.UseNpgsql(connectionString));
}

builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IEntitlementIssuer, EntitlementIssuer>();
builder.Services.AddScoped<IAdminAuthorizationService, ApiKeyAdminAuthorizationService>();

// --- 2단계: 사용량 계량 ---
builder.Services.AddScoped<IUsagePolicyResolver, UsagePolicyResolver>();
builder.Services.AddScoped<IUsageSummaryService, UsageSummaryService>();
builder.Services.AddScoped<IUsageAlertService, UsageAlertService>();
builder.Services.AddScoped<IUsageEventIngestionService, UsageEventIngestionService>();
builder.Services.AddScoped<IUsageAuthorizationService, UsageAuthorizationService>();
builder.Services.AddScoped<UsageEntitlementGate>();

// --- 3단계: 안전한 원격 업데이트 ---
builder.Services.AddScoped<IReleaseService, ReleaseService>();
builder.Services.AddScoped<IUpdatePlanService, UpdatePlanService>();
builder.Services.AddScoped<IUpdateAlertService, UpdateAlertService>();
builder.Services.AddSingleton<IArtifactStorage>(sp =>
{
    var options = sp.GetRequiredService<IOptions<ControlPlaneOptions>>();
    var rootPath = options.Value.ArtifactStorageRootPath;
    return new LocalFileArtifactStorage(options, rootPath);
});

// --- 4단계: 병원 승인형 원격 진단/안전한 원격 지원 (같은 IArtifactStorage를 diagnostics/ 네임스페이스로 재사용) ---
builder.Services.AddScoped<ISupportAlertService, SupportAlertService>();
builder.Services.AddScoped<IDiagnosticRequestService, DiagnosticRequestService>();
builder.Services.AddScoped<IRemoteActionService, RemoteActionService>();
builder.Services.AddScoped<IBundleCleanupService, BundleCleanupService>();
if (!isTesting)
{
    builder.Services.AddHostedService<BundleCleanupWorker>();
}

// Ed25519 signer는 프로세스 전체에서 하나만 필요하다 (private key는 여기, Control Plane에만 존재).
builder.Services.AddSingleton(_ =>
{
    var options = builder.Configuration.GetSection(ControlPlaneOptions.SectionName).Get<ControlPlaneOptions>()
        ?? new ControlPlaneOptions();

    if (string.IsNullOrWhiteSpace(options.SigningKeySeedBase64))
    {
        var (signer, seedBase64, publicKeyBase64) = Ed25519Signer.GenerateNew();
        Console.Error.WriteLine(
            "[WARN] ControlPlane:SigningKeySeedBase64 is not configured — generated an EPHEMERAL development signing key. " +
            "It changes every restart, so previously issued entitlements/agents will fail signature verification. " +
            $"Set this in production. SeedBase64={seedBase64} PublicKeyBase64={publicKeyBase64}");
        return signer;
    }

    return Ed25519Signer.FromSeedBase64(options.SigningKeySeedBase64);
});

// entitlement 서명 키와 완전히 분리된 두 번째 Ed25519 키 — update manifest 전용.
builder.Services.AddSingleton(_ =>
{
    var options = builder.Configuration.GetSection(ControlPlaneOptions.SectionName).Get<ControlPlaneOptions>()
        ?? new ControlPlaneOptions();

    if (string.IsNullOrWhiteSpace(options.UpdateSigningKeySeedBase64))
    {
        var (signer, seedBase64, publicKeyBase64) = Ed25519Signer.GenerateNew();
        Console.Error.WriteLine(
            "[WARN] ControlPlane:UpdateSigningKeySeedBase64 is not configured — generated an EPHEMERAL development " +
            "update-signing key (separate from the entitlement key). It changes every restart. " +
            $"Set this in production. SeedBase64={seedBase64} PublicKeyBase64={publicKeyBase64}");
        return new UpdateManifestSigner(signer);
    }

    return new UpdateManifestSigner(Ed25519Signer.FromSeedBase64(options.UpdateSigningKeySeedBase64));
});

builder.Services
    .AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, AdminApiKeyAuthenticationHandler>(AdminApiKeyAuthenticationHandler.SchemeName, _ => { })
    .AddScheme<AuthenticationSchemeOptions, DeviceCredentialAuthenticationHandler>(DeviceCredentialAuthenticationHandler.SchemeName, _ => { })
    .AddScheme<AuthenticationSchemeOptions, TenantPortalAuthenticationHandler>(TenantPortalAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.ActiveDeviceOnly, policy => policy
        .AddAuthenticationSchemes(DeviceCredentialAuthenticationHandler.SchemeName)
        .RequireAssertion(ctx => ctx.User.HasClaim(c =>
            c.Type == DeviceCredentialAuthenticationHandler.DeviceActiveClaimType && c.Value == bool.TrueString)));
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "HUBONE Control Plane API",
        Version = "v1",
        Description = "병원 현장 장비 등록, entitlement 발급, 사용량 계량/한도, 운영자 관리 API (1~2단계).",
    });

    c.AddSecurityDefinition(AdminApiKeyAuthenticationHandler.SchemeName, new OpenApiSecurityScheme
    {
        Name = AdminAuthHeaders.ApiKey,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "운영자 API key. 헤더: " + AdminAuthHeaders.ApiKey,
    });

    c.AddSecurityDefinition("DeviceId", new OpenApiSecurityScheme
    {
        Name = DeviceAuthHeaders.DeviceId,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Device UUID. 헤더: " + DeviceAuthHeaders.DeviceId,
    });

    c.AddSecurityDefinition("DeviceCredential", new OpenApiSecurityScheme
    {
        Name = DeviceAuthHeaders.DeviceCredential,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Device 등록 시 발급된 credential. 헤더: " + DeviceAuthHeaders.DeviceCredential,
    });

    c.AddSecurityDefinition("PortalTenantId", new OpenApiSecurityScheme
    {
        Name = PortalAuthHeaders.TenantId,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "병원 포털 Tenant UUID. 헤더: " + PortalAuthHeaders.TenantId,
    });

    c.AddSecurityDefinition("PortalApiKey", new OpenApiSecurityScheme
    {
        Name = PortalAuthHeaders.ApiKey,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "병원 포털 API key. 헤더: " + PortalAuthHeaders.ApiKey,
    });
});

var app = builder.Build();

if (!isTesting)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
    db.Database.Migrate();

    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    await SeedData.EnsureSeedAsync(db, logger);
}

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

// 4단계에서 추가한 운영 콘솔 정적 UI(wwwroot/admin/*.html/js/css). 인증은 화면 안의 API key
// 입력 → 이후 모든 fetch에 헤더로 첨부하는 방식이라, 정적 파일 자체는 보호할 필요가 없다
// (실제 데이터 접근은 어차피 Admin API key 없이는 전부 401).
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok", timeUtc = DateTime.UtcNow }))
    .AllowAnonymous();

app.Run();

/// <summary>WebApplicationFactory&lt;Program&gt;가 통합 테스트에서 참조할 수 있도록 partial class로 노출.</summary>
public partial class Program
{
}
