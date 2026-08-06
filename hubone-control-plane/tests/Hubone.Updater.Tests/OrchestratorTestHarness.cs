using System.IO.Compression;
using System.Security.Cryptography;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Hubone.Shared.Updates;
using Hubone.Updater.Abstractions;
using Hubone.Updater.Options;
using Hubone.Updater.Orchestration;
using Hubone.Updater.State;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hubone.Updater.Tests;

/// <summary>
/// 실제 ReleaseFileSystem/UpdateStateStore(파일 I/O)는 그대로 쓰고, systemd/Asterisk/backup/health check만
/// fake로 대체한 통합 테스트 하네스. "current를 실제로 덮어쓰지 않는지" 같은 요구사항은 이렇게 해야
/// 진짜로 검증된다 — 이 부분을 mocking하면 의미가 없다.
/// </summary>
public sealed class OrchestratorTestHarness : IDisposable
{
    public string OptRoot { get; }
    public UpdaterOptions Options { get; }
    public IReleaseFileSystem FileSystem { get; }
    public FakeSystemdServiceController ServiceController { get; } = new();
    public FakeCallActivityChecker CallChecker { get; } = new();
    public FakeDatabaseBackupService BackupService { get; } = new();
    public FakeHealthChecker HealthChecker { get; } = new();
    public FakeArtifactDownloader Downloader { get; } = new();
    public FakeLocalEnvironmentInfo LocalEnvironment { get; } = new();
    public UpdateStateStore StateStore { get; }
    public RecordingProgressReporter Reporter { get; } = new();

    private readonly Ed25519Signer _signer;
    private readonly Ed25519Verifier _verifier;

    public OrchestratorTestHarness()
    {
        OptRoot = Path.Combine(Path.GetTempPath(), $"hubone-updater-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(OptRoot);

        Options = new UpdaterOptions
        {
            UpdateSigningPublicKeyBase64 = "unused-real-verifier-injected-separately",
            OptRoot = OptRoot,
            HuboneServiceUnitName = "hubone.service",
            GracefulStopTimeoutSeconds = 5,
            StabilityObservationMinutes = 0, // 테스트에서는 안정성 관찰을 사실상 생략(최소 폴링 1회)
            MinimumFreeDiskBytes = 1, // 테스트 환경 디스크 여유는 항상 충분하다고 가정
        };

        FileSystem = new ReleaseFileSystem(Options, NullLogger<ReleaseFileSystem>.Instance);
        StateStore = new UpdateStateStore(Options.UpdateStateFilePath, NullLogger<UpdateStateStore>.Instance);

        var (signer, _, publicKeyBase64) = Ed25519Signer.GenerateNew();
        _signer = signer;
        _verifier = Ed25519Verifier.FromPublicKeyBase64(publicKeyBase64);
    }

    /// <summary>초기 "현재 설치된 버전"을 releases/{version}에 만들고 current가 그걸 가리키게 한다.</summary>
    public void SeedInitialRelease(string version)
    {
        var releasePath = Path.Combine(Options.ReleasesDirectory, version);
        Directory.CreateDirectory(releasePath);
        File.WriteAllText(Path.Combine(releasePath, "app.txt"), $"app version {version}");
        Directory.CreateSymbolicLink(Options.CurrentLinkPath, releasePath);
    }

    public UpdateOrchestrator CreateOrchestrator() => new(
        Options, FileSystem, ServiceController, CallChecker, BackupService, HealthChecker,
        Downloader, LocalEnvironment, StateStore, Reporter, _verifier, NullLogger<UpdateOrchestrator>.Instance);

    /// <summary>서명된 릴리스 zip을 만들고, 그 바이트를 FakeArtifactDownloader가 반환하도록 설정한 뒤 plan을 만든다.</summary>
    public UpdatePlanResponse BuildSignedPlan(
        string targetVersion, bool allowInstallNow = true, bool requireNoActiveCalls = true,
        bool rollbackCompatible = true, bool tamperSignature = false, bool tamperHash = false,
        string? minimumSupportedVersion = null)
    {
        var zipBytes = BuildZip(targetVersion);
        var sha256 = tamperHash
            ? new string('0', 64)
            : Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();

        var manifest = new ReleaseManifest
        {
            Product = Options.Product,
            Version = targetVersion,
            Channel = "Beta",
            PublishedAtUtc = DateTime.UtcNow,
            ArtifactSha256 = sha256,
            ArtifactSizeBytes = zipBytes.Length,
            MinimumSupportedVersion = minimumSupportedVersion,
            MinimumDatabaseSchemaVersion = 0,
            MaximumDatabaseSchemaVersion = 0,
            RollbackCompatible = rollbackCompatible,
            HealthCheck = new ManifestHealthCheck { TimeoutSeconds = 5, RequiredEndpoints = new List<string> { "/healthz" } },
        };

        var signatureBytes = _signer.Sign(ReleaseManifestJson.GetCanonicalBytes(manifest));
        var signatureBase64 = tamperSignature
            ? Convert.ToBase64String(SHA256.HashData(signatureBytes)) // 완전히 다른(유효하지 않은) 서명
            : Convert.ToBase64String(signatureBytes);

        Downloader.Content = zipBytes;

        return new UpdatePlanResponse
        {
            HasPlan = true,
            AttemptId = Guid.NewGuid(),
            DeploymentId = Guid.NewGuid(),
            TargetVersion = targetVersion,
            ArtifactUrl = "https://example.invalid/artifact",
            Manifest = manifest,
            ManifestSignatureBase64 = signatureBase64,
            ExecutionPolicy = new UpdateExecutionPolicyDto
            {
                AllowDownloadNow = true,
                AllowInstallNow = allowInstallNow,
                RequireNoActiveCalls = requireNoActiveCalls,
                MaxDeferralDays = 7,
            },
        };
    }

    private static byte[] BuildZip(string version)
    {
        using var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("app.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write($"app version {version}");
        }
        return memoryStream.ToArray();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(OptRoot, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }
}
