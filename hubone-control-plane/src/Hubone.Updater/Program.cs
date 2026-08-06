using Hubone.Shared.Crypto;
using Hubone.Updater;
using Hubone.Updater.Abstractions;
using Hubone.Updater.Options;
using Hubone.Updater.Orchestration;
using Hubone.Updater.Services;
using Hubone.Updater.State;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddJsonConsole();
builder.Services.AddSystemd();

var options = builder.Configuration.GetSection(UpdaterOptions.SectionName).Get<UpdaterOptions>()
    ?? throw new InvalidOperationException("Updater configuration section is missing.");
builder.Services.AddSingleton(options);

if (string.IsNullOrWhiteSpace(options.UpdateSigningPublicKeyBase64))
{
    throw new InvalidOperationException(
        "Updater:UpdateSigningPublicKeyBase64 is not configured. This must be provided out-of-band by the " +
        "Control Plane operator (it is the public half of the key used to sign release manifests) — never fetched at runtime.");
}
builder.Services.AddSingleton(Ed25519Verifier.FromPublicKeyBase64(options.UpdateSigningPublicKeyBase64));

builder.Services.AddSingleton(sp => new UpdateStateStore(options.UpdateStateFilePath, sp.GetRequiredService<ILogger<UpdateStateStore>>()));
builder.Services.AddSingleton<IUpdateProgressReporter, FileUpdateProgressReporter>();

builder.Services.AddSingleton<IReleaseFileSystem, ReleaseFileSystem>();
builder.Services.AddSingleton<ISystemdServiceController, SystemdServiceController>();
builder.Services.AddSingleton<ICallActivityChecker, AsteriskCallActivityChecker>();
builder.Services.AddSingleton<IDatabaseBackupService, ScriptDatabaseBackupService>();
builder.Services.AddSingleton<ILocalEnvironmentInfo, LocalEnvironmentInfo>();

builder.Services.AddHttpClient<IArtifactDownloader, HttpArtifactDownloader>(client =>
{
    client.BaseAddress = new Uri(options.ControlPlaneBaseUrl);
    client.Timeout = TimeSpan.FromMinutes(30); // 대용량 릴리스 다운로드 허용
});
builder.Services.AddHttpClient<IHealthChecker, HttpHealthChecker>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSingleton<UpdateOrchestrator>();
builder.Services.AddHostedService<UpdaterWorker>();

var host = builder.Build();
host.Run();
