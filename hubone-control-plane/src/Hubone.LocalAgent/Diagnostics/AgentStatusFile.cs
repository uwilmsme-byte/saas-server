using System.Text.Json;

namespace Hubone.LocalAgent.Diagnostics;

/// <summary>다른 로컬 프로세스(HUBONE 앱, 모니터링 스크립트 등)가 참고할 수 있는 최소 상태 스냅샷.</summary>
public sealed record AgentStatusSnapshot(
    DateTime UpdatedAtUtc,
    bool Enrolled,
    Guid? DeviceId,
    string? LastHeartbeatResult,
    DateTime? LastHeartbeatAtUtc,
    string? LastEntitlementRefreshResult,
    DateTime? LastEntitlementRefreshAtUtc,
    string EvaluatedEntitlementStatus,
    bool CoreLocalOperationsAvailable);

public static class AgentStatusFileWriter
{
    public static void Write(string path, AgentStatusSnapshot snapshot)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
        var tmpPath = path + ".tmp";
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, path, overwrite: true);
    }
}
