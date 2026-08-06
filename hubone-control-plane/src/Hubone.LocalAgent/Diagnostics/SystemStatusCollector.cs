using System.Diagnostics;
using Hubone.LocalAgent.Options;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Diagnostics;

/// <summary>
/// 로컬 시스템 상태만 수집한다. 환자명/전화번호/메시지/통화/진료 데이터 등은 이 클래스가
/// 절대 다루지 않는 값이며, 반환 타입(HeartbeatRequest)에도 그런 필드가 존재하지 않는다.
/// </summary>
public sealed class SystemStatusCollector
{
    private readonly LocalAgentOptions _options;
    private readonly ILogger<SystemStatusCollector> _logger;

    public SystemStatusCollector(LocalAgentOptions options, ILogger<SystemStatusCollector> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<HeartbeatRequest> CollectAsync(CancellationToken ct)
    {
        var unitStatuses = new Dictionary<string, string>();
        foreach (var unit in _options.ManagedServices)
        {
            unitStatuses[unit] = await GetSystemdUnitStatusAsync(unit, ct);
        }

        var huboneStatus = unitStatuses.GetValueOrDefault(_options.HuboneServiceUnitName, "unknown");
        var pbxStatus = unitStatuses.GetValueOrDefault(_options.PbxServiceUnitName, "unknown");
        var dbStatus = unitStatuses.GetValueOrDefault(_options.DatabaseServiceUnitName, "unknown");

        var diskFreeBytes = GetDiskFreeBytes(_options.DiskPathToMonitor);
        var memoryAvailableBytes = GetMemoryAvailableBytes();
        var uptimeSeconds = GetUptimeSeconds();

        var errorCodes = new List<string>();
        foreach (var (unit, status) in unitStatuses)
        {
            if (status is not ("active" or "unknown"))
            {
                errorCodes.Add($"UNIT_{Sanitize(unit)}_{status.ToUpperInvariant()}");
            }
        }

        const long lowDiskThresholdBytes = 1L * 1024 * 1024 * 1024; // 1 GiB
        if (diskFreeBytes is < lowDiskThresholdBytes)
        {
            errorCodes.Add("DISK_LOW");
        }

        var health = errorCodes.Count == 0
            ? "Healthy"
            : (huboneStatus != "active" || pbxStatus != "active" || dbStatus != "active") ? "Critical" : "Warning";

        return new HeartbeatRequest
        {
            HuboneServiceStatus = huboneStatus,
            PbxServiceStatus = pbxStatus,
            DatabaseServiceStatus = dbStatus,
            DiskFreeBytes = diskFreeBytes,
            MemoryAvailableBytes = memoryAvailableBytes,
            UptimeSeconds = uptimeSeconds,
            AgentVersion = _options.AgentVersion,
            AppVersion = _options.AgentVersion,
            HealthStatus = health,
            ErrorCodes = errorCodes.Count == 0 ? null : errorCodes,
        };
    }

    private async Task<string> GetSystemdUnitStatusAsync(string unitName, CancellationToken ct)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "systemctl",
                    ArgumentList = { "is-active", unitName },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                },
            };
            process.Start();
            var stdout = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return stdout.Trim().ToLowerInvariant() switch
            {
                "" => "unknown",
                var s => s,
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query systemd status for unit {Unit}; reporting unknown.", unitName);
            return "unknown";
        }
    }

    private long? GetDiskFreeBytes(string path)
    {
        try
        {
            return new DriveInfo(path).AvailableFreeSpace;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read disk free space for {Path}.", path);
            return null;
        }
    }

    private long? GetMemoryAvailableBytes()
    {
        const string meminfoPath = "/proc/meminfo";
        try
        {
            if (!File.Exists(meminfoPath))
            {
                return null;
            }
            foreach (var line in File.ReadLines(meminfoPath))
            {
                if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && long.TryParse(parts[1], out var kb))
                    {
                        return kb * 1024;
                    }
                }
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read /proc/meminfo.");
            return null;
        }
    }

    private long? GetUptimeSeconds()
    {
        const string uptimePath = "/proc/uptime";
        try
        {
            if (!File.Exists(uptimePath))
            {
                return null;
            }
            var content = File.ReadAllText(uptimePath);
            var firstToken = content.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (firstToken is not null && double.TryParse(firstToken, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            {
                return (long)seconds;
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read /proc/uptime.");
            return null;
        }
    }

    private static string Sanitize(string unitName)
        => unitName.Replace(".service", string.Empty).Replace('-', '_').ToUpperInvariant();
}
