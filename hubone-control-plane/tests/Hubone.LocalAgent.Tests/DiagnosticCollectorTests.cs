using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Support;
using Hubone.Shared.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.LocalAgent.Tests;

/// <summary>
/// 시나리오 #5(allowlist 밖 데이터는 애초에 수집하지 않는다), #7(수집 실패/제외 항목은 안전한 사유로 남는다),
/// #10(성공 업로드 후 로컬 임시 파일이 삭제된다), #11(central 접속 없이도 로컬만으로 동작한다)을 검증한다.
/// </summary>
public class DiagnosticCollectorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"hubone-diag-test-{Guid.NewGuid():N}");
    private readonly string? _appLogPath;

    public DiagnosticCollectorTests()
    {
        Directory.CreateDirectory(_tempDir);
        _appLogPath = Path.Combine(_tempDir, "hubone.log");
        File.WriteAllLines(_appLogPath, new[]
        {
            "2026-08-06 10:00:00 INFO Startup complete",
            "2026-08-06 10:00:01 ERROR password=mysecret123456789 rejected",
            "2026-08-06 10:00:02 WARN phone_number=010-1234-5678 lookup failed",
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private DiagnosticCollector CreateCollector(LocalAgentOptions? options = null)
    {
        options ??= new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            DiagnosticTempDirectory = _tempDir,
        };
        return new DiagnosticCollector(options, new RegexLogRedactor(), NullLogger<DiagnosticCollector>.Instance);
    }

    [Fact]
    public async Task CollectAsync_UnknownProfile_CollectsNothing()
    {
        // "폴더 전체"나 정의되지 않은 프로필은 애초에 수집 대상이 없다 — allowlist 자체가 프로필별로 고정돼 있다.
        var collector = CreateCollector();
        var result = await collector.CollectAsync("not.a.real.profile", CancellationToken.None);

        Assert.Empty(result.Manifest.CollectedItems);
        Assert.Empty(result.Manifest.ExcludedItems);
        collector.CleanupTemp(result);
    }

    [Fact]
    public async Task CollectAsync_SystemSnapshotProfile_OnlyCollectsAllowlistedComputedItems()
    {
        var collector = CreateCollector();
        var result = await collector.CollectAsync("system.snapshot", CancellationToken.None);

        var collectedLabels = result.Manifest.CollectedItems.Select(i => i.SourceLabel).ToHashSet();
        Assert.Equal(new HashSet<string> { "system.disk_usage", "system.memory", "system.network_interfaces", "system.os_version" }, collectedLabels);
        collector.CleanupTemp(result);
    }

    [Fact]
    public async Task CollectAsync_UnavailableFileSources_AreExcludedWithSafeReasonCode()
    {
        // pbx.status의 파일 경로들을 설정하지 않은 상태 — 수집 실패가 아니라 "제외"로 안전하게 처리돼야 한다.
        var options = new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            DiagnosticTempDirectory = _tempDir,
            AsteriskLogFilePath = null,
        };
        var collector = CreateCollector(options);
        var result = await collector.CollectAsync("pbx.status", CancellationToken.None);

        Assert.Empty(result.Manifest.CollectedItems);
        Assert.Equal(2, result.Manifest.ExcludedItems.Count);
        Assert.All(result.Manifest.ExcludedItems, item => Assert.False(string.IsNullOrWhiteSpace(item.ReasonCode)));
        // 사유 코드에 원본 파일 경로나 내용이 들어있지 않다 — 안전한 코드값만 남는다.
        Assert.All(result.Manifest.ExcludedItems, item => Assert.DoesNotContain("/", item.ReasonCode));
        collector.CleanupTemp(result);
    }

    [Fact]
    public async Task CollectAsync_RedactsSecretsBeforeWritingToBundle_AndCountsAreSafe()
    {
        var options = new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            DiagnosticTempDirectory = _tempDir,
            HuboneApplicationLogFilePath = _appLogPath,
        };
        var collector = CreateCollector(options);
        var result = await collector.CollectAsync("hubone.application", CancellationToken.None);

        var appLogItem = Assert.Single(result.Manifest.CollectedItems, i => i.SourceLabel == "hubone.application_log");
        Assert.True(appLogItem.RedactionMatchCount >= 2); // password + phone_number

        var extractedText = File.ReadAllText(Path.Combine(result.TempDirectory, "hubone_application_log.txt"));
        Assert.DoesNotContain("mysecret123456789", extractedText);
        Assert.DoesNotContain("010-1234-5678", extractedText);

        collector.CleanupTemp(result);
    }

    [Fact]
    public async Task CollectAsync_ProducesZipAndManifest_ThenCleanupRemovesAllLocalArtifacts()
    {
        // #10: 업로드가 끝난 뒤(여기서는 그 시점을 흉내내는 CleanupTemp 호출) 로컬 임시 파일이 남지 않는다.
        // #11: 이 전체 과정이 central API/네트워크 없이 로컬 파일 시스템만으로 완결된다(생성자에 HttpClient 의존성이 없다).
        var collector = CreateCollector();
        var result = await collector.CollectAsync("system.snapshot", CancellationToken.None);

        Assert.True(File.Exists(result.ZipPath));
        Assert.True(Directory.Exists(result.TempDirectory));
        Assert.True(result.SizeBytes > 0);
        Assert.False(string.IsNullOrEmpty(result.Sha256));

        collector.CleanupTemp(result);

        Assert.False(File.Exists(result.ZipPath));
        Assert.False(Directory.Exists(result.TempDirectory));
    }
}
