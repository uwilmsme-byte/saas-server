using System.Globalization;
using Hubone.LocalAgent.Options;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Support;

/// <summary>로컬 UI에 보여줄 승인 대기 진단 요청 한 건.</summary>
public sealed record LocalDiagnosticRequest(
    Guid RequestId, string ProfileCode, string ReasonCode, string? MessageToClinic,
    DateTime RequestedAtUtc, DateTime ExpiresAtUtc, string LocalStatus);

/// <summary>로컬 UI에 보여줄 승인 대기 원격조치 요청 한 건.</summary>
public sealed record LocalRemoteAction(
    Guid ActionId, string ActionCode, string? ParametersJson,
    DateTime RequestedAtUtc, DateTime ExpiresAtUtc, string LocalStatus);

/// <summary>
/// SQLite 기반 내구성 로컬 지원 요청 저장소. UsageQueueStore(2단계)와 같은 이유로 메모리가 아니라
/// 파일에 저장한다 — Local Agent가 재시작돼도 "승인 대기 중" 상태와 화면에 보여줄 목록이 사라지지 않는다.
/// </summary>
public sealed class SupportRequestStore
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SupportRequestStore(LocalAgentOptions options, ILogger<SupportRequestStore> logger)
    {
        var directory = Path.GetDirectoryName(options.SupportRequestDbPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        _connectionString = $"Data Source={options.SupportRequestDbPath};Cache=Shared";
        _ = logger; // 향후 진단용으로만 보관.
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS diagnostic_requests (
                RequestId TEXT PRIMARY KEY,
                ProfileCode TEXT NOT NULL,
                ReasonCode TEXT NOT NULL,
                MessageToClinic TEXT NULL,
                RequestedAtUtc TEXT NOT NULL,
                ExpiresAtUtc TEXT NOT NULL,
                LocalStatus TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS remote_actions (
                ActionId TEXT PRIMARY KEY,
                ActionCode TEXT NOT NULL,
                ParametersJson TEXT NULL,
                RequestedAtUtc TEXT NOT NULL,
                ExpiresAtUtc TEXT NOT NULL,
                LocalStatus TEXT NOT NULL
            );
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpsertDiagnosticRequestAsync(LocalDiagnosticRequest request, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO diagnostic_requests (RequestId, ProfileCode, ReasonCode, MessageToClinic, RequestedAtUtc, ExpiresAtUtc, LocalStatus)
                VALUES ($id, $profile, $reason, $message, $requested, $expires, $status)
                ON CONFLICT(RequestId) DO UPDATE SET
                    ProfileCode = excluded.ProfileCode, ReasonCode = excluded.ReasonCode, MessageToClinic = excluded.MessageToClinic,
                    ExpiresAtUtc = excluded.ExpiresAtUtc,
                    LocalStatus = CASE WHEN diagnostic_requests.LocalStatus = 'PendingApproval' THEN excluded.LocalStatus ELSE diagnostic_requests.LocalStatus END;
                """;
            cmd.Parameters.AddWithValue("$id", request.RequestId.ToString());
            cmd.Parameters.AddWithValue("$profile", request.ProfileCode);
            cmd.Parameters.AddWithValue("$reason", request.ReasonCode);
            cmd.Parameters.AddWithValue("$message", (object?)request.MessageToClinic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$requested", request.RequestedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$expires", request.ExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$status", request.LocalStatus);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task UpsertRemoteActionAsync(LocalRemoteAction action, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO remote_actions (ActionId, ActionCode, ParametersJson, RequestedAtUtc, ExpiresAtUtc, LocalStatus)
                VALUES ($id, $code, $params, $requested, $expires, $status)
                ON CONFLICT(ActionId) DO UPDATE SET
                    ActionCode = excluded.ActionCode, ParametersJson = excluded.ParametersJson, ExpiresAtUtc = excluded.ExpiresAtUtc,
                    LocalStatus = CASE WHEN remote_actions.LocalStatus = 'PendingApproval' THEN excluded.LocalStatus ELSE remote_actions.LocalStatus END;
                """;
            cmd.Parameters.AddWithValue("$id", action.ActionId.ToString());
            cmd.Parameters.AddWithValue("$code", action.ActionCode);
            cmd.Parameters.AddWithValue("$params", (object?)action.ParametersJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$requested", action.RequestedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$expires", action.ExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$status", action.LocalStatus);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<List<LocalDiagnosticRequest>> GetPendingDiagnosticRequestsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT RequestId, ProfileCode, ReasonCode, MessageToClinic, RequestedAtUtc, ExpiresAtUtc, LocalStatus FROM diagnostic_requests WHERE LocalStatus = 'PendingApproval';";
        var results = new List<LocalDiagnosticRequest>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new LocalDiagnosticRequest(
                Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(6)));
        }
        return results;
    }

    public async Task<List<LocalRemoteAction>> GetPendingRemoteActionsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT ActionId, ActionCode, ParametersJson, RequestedAtUtc, ExpiresAtUtc, LocalStatus FROM remote_actions WHERE LocalStatus = 'PendingApproval';";
        var results = new List<LocalRemoteAction>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new LocalRemoteAction(
                Guid.Parse(reader.GetString(0)), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                DateTime.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(5)));
        }
        return results;
    }

    public async Task<LocalDiagnosticRequest?> GetDiagnosticRequestAsync(Guid requestId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT RequestId, ProfileCode, ReasonCode, MessageToClinic, RequestedAtUtc, ExpiresAtUtc, LocalStatus FROM diagnostic_requests WHERE RequestId = $id;";
        cmd.Parameters.AddWithValue("$id", requestId.ToString());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }
        return new LocalDiagnosticRequest(
            Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.GetString(6));
    }

    public async Task<LocalRemoteAction?> GetRemoteActionAsync(Guid actionId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT ActionId, ActionCode, ParametersJson, RequestedAtUtc, ExpiresAtUtc, LocalStatus FROM remote_actions WHERE ActionId = $id;";
        cmd.Parameters.AddWithValue("$id", actionId.ToString());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }
        return new LocalRemoteAction(
            Guid.Parse(reader.GetString(0)), reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            DateTime.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.GetString(5));
    }

    public Task MarkDiagnosticLocalStatusAsync(Guid requestId, string localStatus, CancellationToken ct = default)
        => UpdateLocalStatusAsync("diagnostic_requests", "RequestId", requestId, localStatus, ct);

    public Task MarkRemoteActionLocalStatusAsync(Guid actionId, string localStatus, CancellationToken ct = default)
        => UpdateLocalStatusAsync("remote_actions", "ActionId", actionId, localStatus, ct);

    private async Task UpdateLocalStatusAsync(string table, string idColumn, Guid id, string localStatus, CancellationToken ct)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"UPDATE {table} SET LocalStatus = $status WHERE {idColumn} = $id;";
            cmd.Parameters.AddWithValue("$status", localStatus);
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
            await pragma.ExecuteNonQueryAsync(ct);
        }
        return conn;
    }
}
