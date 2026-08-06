using Hubone.LocalAgent;
using Hubone.LocalAgent.Diagnostics;
using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Crypto;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);

// systemd 저널/구조화 로그 수집을 염두에 두고 콘솔 로그를 JSON으로 남긴다.
builder.Logging.AddJsonConsole();

// systemd 서비스로 실행될 때 SIGTERM을 정상 종료로 처리한다.
builder.Services.AddSystemd();

builder.Services.Configure<LocalAgentOptions>(builder.Configuration.GetSection(LocalAgentOptions.SectionName));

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

builder.Services.AddHostedService<AgentWorker>();

var host = builder.Build();
host.Run();
