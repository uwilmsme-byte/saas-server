using System.Net;
using Hubone.LocalAgent;
using Hubone.LocalAgent.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.LocalAgent.Usage;
using Hubone.LocalAgent.Updates;
using Hubone.LocalAgent.Support;
using Hubone.Shared.Crypto;
using Hubone.Shared.Support;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// systemd 저널/구조화 로그 수집을 염두에 두고 콘솔 로그를 JSON으로 남긴다.
builder.Logging.AddJsonConsole();

// systemd 서비스로 실행될 때 SIGTERM을 정상 종료로 처리한다.
builder.Services.AddSystemd();

builder.Services.Configure<LocalAgentOptions>(builder.Configuration.GetSection(LocalAgentOptions.SectionName));
// LocalAgentOptions를 IOptions<> 래핑 없이 직접 요구하는 생성자(UsageQueueStore 등)를 위해
// 구체 타입도 컨테이너에 등록해둔다 — 안 해두면 "Unable to resolve service for type
// 'LocalAgentOptions'"로 기동 자체가 실패한다(2026-08-07 실제 배포에서 발견).
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value);

// "/local/usage/*"는 다른 로컬 프로세스(HUBONE 앱 등)만 호출할 수 있어야 한다 — loopback에만 바인딩한다.
// 이 값을 0.0.0.0 등으로 바꾸는 것은 원격 명령 실행 통로를 여는 것과 같은 위험이므로 절대 금지.
builder.WebHost.ConfigureKestrel((context, options) =>
{
    var localAgentSection = context.Configuration.GetSection(LocalAgentOptions.SectionName);
    var listenAddress = localAgentSection["LocalHttpListenAddress"] ?? "127.0.0.1";
    var port = int.TryParse(localAgentSection["LocalHttpPort"], out var p) ? p : 7089;
    options.Listen(IPAddress.Parse(listenAddress), port);
});

builder.Services.AddHttpClient<ControlPlaneApiClient>((sp, client) =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    client.BaseAddress = new Uri(options.ControlPlaneBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    if (string.IsNullOrWhiteSpace(options.SigningPublicKeyBase64))
    {
        throw new InvalidOperationException(
            "LocalAgent:SigningPublicKeyBase64 is not configured. It must be distributed out-of-band from the Control Plane operator, not fetched at runtime.");
    }
    return Ed25519Verifier.FromPublicKeyBase64(options.SigningPublicKeyBase64);
});

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    var logger = sp.GetRequiredService<ILogger<DeviceCredentialStore>>();
    return new DeviceCredentialStore(options.CredentialFilePath, logger);
});

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    var verifier = sp.GetRequiredService<Ed25519Verifier>();
    var logger = sp.GetRequiredService<ILogger<EntitlementCacheStore>>();
    return new EntitlementCacheStore(options.EntitlementCacheFilePath, verifier, logger);
});

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    var logger = sp.GetRequiredService<ILogger<SystemStatusCollector>>();
    return new SystemStatusCollector(options, logger);
});

// --- 2단계: 사용량 계량 ---

builder.Services.AddSingleton<UsageQueueStore>();

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    var logger = sp.GetRequiredService<ILogger<LocalUsagePolicyCacheStore>>();
    return new LocalUsagePolicyCacheStore(options.UsagePolicyCacheFilePath, logger);
});

builder.Services.AddSingleton<LocalUsageAuthorizationService>();

// UsageQueueSyncWorker는 다른 곳(AgentWorker의 heartbeat 요약, 상태 조회)에서도 참조해야 하므로
// 싱글턴으로 등록하고, 같은 인스턴스를 hosted service로도 구동한다.
builder.Services.AddSingleton<UsageQueueSyncWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<UsageQueueSyncWorker>());

builder.Services.AddHostedService<AgentWorker>();

// --- 3단계: 안전한 원격 업데이트 (update plan 조회 + Updater와의 파일 인계) ---
builder.Services.AddHostedService<UpdatePlanPollingWorker>();

// --- 4단계: 병원 승인형 원격 진단/안전한 원격 지원 ---
builder.Services.AddSingleton<ILogRedactor, RegexLogRedactor>();
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<LocalAgentOptions>>().Value;
    var logger = sp.GetRequiredService<ILogger<SupportRequestStore>>();
    return new SupportRequestStore(options, logger);
});
builder.Services.AddSingleton<DiagnosticCollector>();
builder.Services.AddSingleton<RemoteActionExecutor>();
builder.Services.AddHostedService<SupportPollingWorker>();

var app = builder.Build();

app.MapLocalUsageEndpoints();
app.MapLocalSupportEndpoints();
app.MapLocalStatusEndpoints();

app.Run();
