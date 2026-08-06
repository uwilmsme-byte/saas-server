using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Hubone.LocalAgent.Options;
using Hubone.Shared.Support;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Support;

public sealed record DiagnosticCollectionResult(string ZipPath, string TempDirectory, string Sha256, long SizeBytes, BundleManifest Manifest);

/// <summary>
/// 프로필별 allowlist(collector id 목록)만 수집한다 — "폴더 전체"나 "전체 journal"을 수집하는 경로는
/// 존재하지 않는다. 각 collector 출력은 즉시 ILogRedactor를 거쳐 마스킹된 텍스트만 임시 파일에 쓰인다.
/// </summary>
public sealed class DiagnosticCollector
{
    // 5개 DiagnosticProfile 시드 데이터(SeedData.cs)와 정확히 같은 목록을 이 로컬 allowlist로도 갖는다.
    // 중앙 프로필 정의가 바뀌면 이 표도 함께 갱신해야 한다(README "가정" 절 참고 — 4단계는 별도의
    // "프로필 카탈로그 조회" device API를 아직 두지 않아, 두 목록을 나란히 유지하는 것으로 범위를 좁혔다).
    private static readonly Dictionary<string, string[]> ProfileCollectors = new()
    {
        ["system.snapshot"] = new[] { "system.disk_usage", "system.memory", "system.network_interfaces", "system.os_version" },
        ["hubone.application"] = new[] { "hubone.application_log", "hubone.local_agent_log", "hubone.startup_checks" },
        ["pbx.status"] = new[] { "pbx.ari_connection_status", "pbx.asterisk_error_log" },
        ["updater.failure"] = new[] { "updater.attempt_log", "updater.healthcheck_result", "updater.preflight_result" },
        ["full.safe.bundle"] = new[]
        {
            "system.disk_usage", "system.memory", "system.network_interfaces", "system.os_version",
            "hubone.application_log", "hubone.local_agent_log", "hubone.startup_checks",
            "pbx.ari_connection_status", "pbx.asterisk_error_log",
            "updater.attempt_log", "updater.healthcheck_result", "updater.preflight_result",
        },
    };

    private readonly LocalAgentOptions _options;
    private readonly ILogRedactor _redactor;
    private readonly ILogger<DiagnosticCollector> _logger;

    public DiagnosticCollector(LocalAgentOptions options, ILogRedactor redactor, ILogger<DiagnosticCollector> logger)
    {
        _options = options;
        _redactor = redactor;
        _logger = logger;
    }

    public async Task<DiagnosticCollectionResult> CollectAsync(string profileCode, CancellationToken ct)
    {
        var collectorIds = ProfileCollectors.GetValueOrDefault(profileCode) ?? Array.Empty<string>();
        var policy = RedactionPolicy.Default;

        var manifest = new BundleManifest { ProfileCode = profileCode, RedactionPolicyVersion = policy.Version };
        var countsByCategory = new Dictionary<string, int>();

        var tempDir = Path.Combine(_options.DiagnosticTempDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        foreach (var collectorId in collectorIds)
        {
            ct.ThrowIfCancellationRequested();

            string? raw;
            try
            {
                raw = CollectRaw(collectorId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Diagnostic collector {CollectorId} threw; excluding from bundle.", collectorId);
                manifest.ExcludedItems.Add(new BundleManifestExcludedItem { SourceLabel = collectorId, ReasonCode = "ReadError" });
                continue;
            }

            if (raw is null)
            {
                manifest.ExcludedItems.Add(new BundleManifestExcludedItem { SourceLabel = collectorId, ReasonCode = "NotInAllowlistOrUnavailable" });
                continue;
            }

            var redaction = _redactor.Redact(raw, policy);
            var fileName = collectorId.Replace('.', '_') + ".txt";
            await File.WriteAllTextAsync(Path.Combine(tempDir, fileName), redaction.RedactedText, ct);

            manifest.CollectedItems.Add(new BundleManifestItem
            {
                SourceLabel = collectorId,
                OriginalSizeBytes = System.Text.Encoding.UTF8.GetByteCount(raw),
                RedactedSizeBytes = System.Text.Encoding.UTF8.GetByteCount(redaction.RedactedText),
                RedactionMatchCount = redaction.TotalRedactionCount,
                Truncated = redaction.Truncated,
            });

            foreach (var match in redaction.Matches)
            {
                countsByCategory[match.Category] = countsByCategory.GetValueOrDefault(match.Category) + match.Count;
            }
        }

        manifest.RedactionSummary = countsByCategory.Select(kv => new RedactionMatch(kv.Key, kv.Value)).ToList();

        var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(tempDir, "bundle-manifest.json"), manifestJson, ct);

        var zipPath = tempDir + ".zip";
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }
        ZipFile.CreateFromDirectory(tempDir, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);

        string sha256;
        await using (var zipStream = File.OpenRead(zipPath))
        {
            sha256 = Convert.ToHexString(await SHA256.HashDataAsync(zipStream, ct)).ToLowerInvariant();
        }
        var sizeBytes = new FileInfo(zipPath).Length;

        return new DiagnosticCollectionResult(zipPath, tempDir, sha256, sizeBytes, manifest);
    }

    /// <summary>업로드 성공/실패와 무관하게 항상 호출한다 — 원문/redaction 결과 로컬 잔여물을 남기지 않는다.</summary>
    public void CleanupTemp(DiagnosticCollectionResult result)
    {
        TryDelete(() => Directory.Delete(result.TempDirectory, recursive: true));
        TryDelete(() => File.Delete(result.ZipPath));
    }

    private void TryDelete(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to clean up diagnostic temp artifact.");
        }
    }

    private string? CollectRaw(string collectorId) => collectorId switch
    {
        "system.disk_usage" => CollectDiskUsage(),
        "system.memory" => CollectMemory(),
        "system.network_interfaces" => CollectNetworkInterfaces(),
        "system.os_version" => CollectOsVersion(),
        "hubone.application_log" => ReadTail(_options.HuboneApplicationLogFilePath),
        "hubone.local_agent_log" => ReadTail(_options.LocalAgentLogFilePath),
        "hubone.startup_checks" => ReadTail(_options.StatusFilePath),
        // ARI 연결 상태는 pbx 서비스 프로세스 안에 있어 이번 단계의 Local Agent에서는 직접 조회하지 않는다
        // (확장 지점 — README "다음 단계" 절 참고). 통화 상세/전화번호/SIP 인증정보는 애초에 대상이 아니다.
        "pbx.ari_connection_status" => null,
        "pbx.asterisk_error_log" => ReadTail(_options.AsteriskLogFilePath, onlyErrorLevel: true),
        "updater.attempt_log" => ReadTail(_options.UpdaterAttemptLogFilePath),
        "updater.healthcheck_result" => ReadTail(_options.UpdateProgressHandoffFilePath),
        "updater.preflight_result" => ReadTail(_options.UpdateProgressHandoffFilePath),
        _ => null,
    };

    private static string CollectDiskUsage()
    {
        var drives = DriveInfo.GetDrives().Where(d => d.IsReady);
        var lines = drives.Select(d =>
            $"{d.Name}\ttotal={d.TotalSize}\tfree={d.AvailableFreeSpace}\ttype={d.DriveFormat}");
        return string.Join('\n', lines);
    }

    private static string CollectMemory()
    {
        const string path = "/proc/meminfo";
        if (!File.Exists(path))
        {
            return "MemInfo unavailable on this platform.";
        }
        // MemTotal/MemAvailable 등 요약 라인만 — 프로세스별 세부 내역은 다루지 않는다.
        return string.Join('\n', File.ReadLines(path).Where(l =>
            l.StartsWith("MemTotal:", StringComparison.Ordinal) ||
            l.StartsWith("MemFree:", StringComparison.Ordinal) ||
            l.StartsWith("MemAvailable:", StringComparison.Ordinal) ||
            l.StartsWith("SwapTotal:", StringComparison.Ordinal) ||
            l.StartsWith("SwapFree:", StringComparison.Ordinal)));
    }

    private static string CollectNetworkInterfaces()
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces();
        var lines = interfaces.Select(ni =>
            $"{ni.Name}\tstatus={ni.OperationalStatus}\ttype={ni.NetworkInterfaceType}\tspeedMbps={ni.Speed / 1_000_000}");
        return string.Join('\n', lines);
    }

    private static string CollectOsVersion()
        => $"OSDescription={RuntimeInformation.OSDescription}\nOSArchitecture={RuntimeInformation.OSArchitecture}\n" +
           $"FrameworkDescription={RuntimeInformation.FrameworkDescription}";

    private string? ReadTail(string? path, bool onlyErrorLevel = false)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var lines = File.ReadLines(path);
        if (onlyErrorLevel)
        {
            // Asterisk 로그 필터링 규칙: ERROR/WARNING 레벨만 포함한다 — 통화 상세/발신자 정보를 굳이 담을 필요가 없다.
            lines = lines.Where(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || l.Contains("WARNING", StringComparison.OrdinalIgnoreCase));
        }

        var tail = lines.TakeLast(_options.DiagnosticCollectorMaxLines).ToList();
        return tail.Count == 0 ? null : string.Join('\n', tail);
    }
}
