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
    bool CoreLocalOperationsAvailable,
    // 이용료 미납 등으로 구독이 끝나면(Subscription.EndsAtUtc), grace 기간이 지나야 실제로 기능이
    // 꺼진다 — 그 사이(EvaluatedEntitlementStatus=="Grace")에 병원 쪽에 "곧 정지됩니다"를 미리
    // 알릴 수 있도록 만료/정지 예정 시각을 같이 내려준다(2026-08-07 추가).
    DateTime? PlanExpiresAtUtc,
    DateTime? SuspendsAtUtc,
    int? DaysUntilSuspension);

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
