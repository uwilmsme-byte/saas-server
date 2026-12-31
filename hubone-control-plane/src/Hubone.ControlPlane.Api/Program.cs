using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Workers;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Seed;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using Prometheus;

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

// nginx가 TLS를 종료하고 평문 HTTP로 프록시하므로, 이 미들웨어가 없으면 API 입장에서는
// 모든 요청이 "HTTP로 들어왔다"고 오판한다(/health의 isSecureConnection이 항상 false가 됨).
// nginx가 API와 같은 호스트(loopback)에서만 프록시하는 걸 전제로 알려진 프록시 제한을 두지
// 않는다 — 운영에서는 8080을 외부에 노출하지 않는 것으로 이 헤더의 신뢰 경계를 지킨다
// ("운영 배포 시 반드시 변경해야 할 값" 절 참고).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IEntitlementIssuer, EntitlementIssuer>();
builder.Services.AddScoped<IAdminAuthorizationService, ApiKeyAdminAuthorizationService>();
builder.Services.AddScoped<ITenantSignupService, TenantSignupService>();

// 공개 가입 신청(api/public/signup)은 인증이 없으므로 IP당 요청 수를 제한한다 — 스팸/DoS 완화.
// 전역 카운터가 아니라 IP별로 파티션한다(한 명이 남용해도 다른 병원의 신청이 막히지 않게).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("signup", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
        }));
});

// --- 2단계: 사용량 계량 ---
builder.Services.AddScoped<IUsagePolicyResolver, UsagePolicyResolver>();
builder.Services.AddScoped<IUsageSummaryService, UsageSummaryService>();
builder.Services.AddScoped<IUsageAlertService, UsageAlertService>();
builder.Services.AddScoped<IUsageEventIngestionService, UsageEventIngestionService>();
builder.Services.AddScoped<IUsageAuthorizationService, UsageAuthorizationService>();
builder.Services.AddScoped<UsageEntitlementGate>();

// --- 3단계: 안전한 원격 업데이트 ---
builder.Services.AddScoped<IReleaseService, ReleaseService>();
builder.Services.AddScoped<ChartAppReleaseService>();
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
// --- 5단계: 구독·과금·청구 ---
builder.Services.AddScoped<IContractService, ContractService>();
builder.Services.AddScoped<IBillingCalculationService, BillingCalculationService>();
builder.Services.AddScoped<IInvoiceLifecycleService, InvoiceLifecycleService>();
builder.Services.AddScoped<IBillingAlertService, BillingAlertService>();
builder.Services.AddScoped<IPaymentProvider, ManualPaymentProvider>();
// ITaxInvoiceProvider는 구현체를 등록하지 않는다 — 향후 전자세금계산서 연동을 위한 확장 지점만 남겨둔다.

if (!isTesting)
{
    builder.Services.AddHostedService<BundleCleanupWorker>();
    // 운영 대시보드 숫자(가입병원/병원 서버/미확인 알림/승인 대기)를 Prometheus gauge로도 노출한다.
    // 폴링 루프 자체는 Testing 환경에서 돌리지 않는다(다른 워커들과 같은 이유).
    builder.Services.AddHostedService<MetricsUpdaterWorker>();
    builder.Services.AddHostedService<BillingWorker>();
}
// gauge 등록(정적 필드 초기화)은 위 !isTesting 게이트와 무관하게 항상 강제한다 — Testing에서도
// /metrics에 gauge 이름 자체는 나타나야 한다(값은 0으로 남을 뿐).
MetricsUpdaterWorker.EnsureMetricsRegistered();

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

// Request.IsHttps/Scheme이 X-Forwarded-Proto를 반영하도록 가장 먼저 적용한다.
app.UseForwardedHeaders();

// HTTP 요청 수/지연시간을 자동 계측한다(prometheus-net). /metrics 자체는 인증 없이 열려 있지만,
// nginx 템플릿에서 외부 접근을 막아뒀다 — Prometheus 컨테이너가 docker 내부망으로만 스크레이프한다
// ("배포/모니터링" 절 참고). 로컬 개발(compose 없이 8080 직접 노출)에서는 이 방어가 없으니 주의.
app.UseHttpMetrics();

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

// 4단계에서 추가한 운영 콘솔 정적 UI(wwwroot/admin/*.html/js/css). 인증은 화면 안의 API key
// 입력 → 이후 모든 fetch에 헤더로 첨부하는 방식이라, 정적 파일 자체는 보호할 필요가 없다
// (실제 데이터 접근은 어차피 Admin API key 없이는 전부 401).
// UseDefaultFiles()가 없으면 /admin, /signup처럼 폴더 경로만 치고 들어왔을 때 자동으로
// index.html을 찾아주지 않아 404가 난다(2026-08-07 실제 배포에서 발견) — /admin/index.html처럼
// 파일명까지 직접 쳐야만 열리는 상태였다. UseStaticFiles() 앞에 와야 한다.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapMetrics().AllowAnonymous();
app.MapGet("/health", (HttpContext ctx) => Results.Ok(new
    {
        status = "ok",
        timeUtc = DateTime.UtcNow,
        // ForwardedHeaders 미들웨어가 nginx의 X-Forwarded-Proto를 반영한 뒤의 값 — 리버스 프록시
        // 없이 평문 8080으로 직접 붙은 경우 false가 되어 운영 콘솔/모니터링이 경고를 띄울 수 있다.
        isSecureConnection = ctx.Request.IsHttps,
    }))
    .AllowAnonymous();

app.Run();

/// <summary>WebApplicationFactory&lt;Program&gt;가 통합 테스트에서 참조할 수 있도록 partial class로 노출.</summary>
public partial class Program
{
}
