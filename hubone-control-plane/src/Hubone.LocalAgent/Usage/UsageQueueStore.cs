using System.Globalization;
using Hubone.LocalAgent.Options;
using Hubone.Shared.Dto;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Usage;

public sealed record UsageQueueItem(
    Guid EventId,
    string ServiceCode,
    DateTime OccurredAtUtc,
    decimal Quantity,
    string Unit,
    string Status,
    Guid? CorrelationId,
    string? MetadataJson,
    int Attempts,
    DateTime? NextRetryAtUtc,
    DateTime CreatedAtUtc);

public sealed record PendingAuthorization(
    Guid AuthorizationId, string ServiceCode, string Unit, bool IsOfflineDecision, DateTime ExpiresAtUtc);

/// <summary>
/// SQLite 기반 내구성 로컬 usage 큐. 메모리 큐가 아니다 — 프로세스 재시작 후에도 미전송 항목이 남는다.
/// 쓰기는 세마포어로 직렬화해 SQLITE_BUSY를 피한다(WAL 모드 + busy_timeout과 함께).
/// </summary>
public sealed class UsageQueueStore : IAsyncDisposable
{
    private readonly string _connectionString;
    private readonly LocalAgentOptions _options;
    private readonly ILogger<UsageQueueStore> _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public UsageQueueStore(LocalAgentOptions options, ILogger<UsageQueueStore> logger)
    {
        _options = options;
        _logger = logger;

        var directory = Path.GetDirectoryName(options.UsageQueueDbPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        _connectionString = $"Data Source={options.UsageQueueDbPath};Cache=Shared";
    }

    // 이 테이블은 서로 다른 두 가지 "상태"를 별도 컬럼으로 구분해서 갖는다:
    //   - Status:     UsageEventDto.Status로 그대로 나가는 업무적 결과 (Accepted/Rejected/Cancelled).
    //   - QueueState: 이 행 자체의 로컬 전송 생애주기 (Queued/Sent/Acknowledged/RetryScheduled/
    //                 PermanentlyRejected/Cancelled). GetDueBatchAsync 등은 QueueState만 본다.
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS usage_queue (
                EventId TEXT PRIMARY KEY,
                ServiceCode TEXT NOT NULL,
                OccurredAtUtc TEXT NOT NULL,
                Quantity TEXT NOT NULL,
                Unit TEXT NOT NULL,
                Status TEXT NOT NULL,
                QueueState TEXT NOT NULL,
                CountsTowardConsumption INTEGER NOT NULL,
                CorrelationId TEXT NULL,
                MetadataJson TEXT NULL,
                Attempts INTEGER NOT NULL DEFAULT 0,
                NextRetryAtUtc TEXT NULL,
                CreatedAtUtc TEXT NOT NULL,
                UpdatedAtUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_usage_queue_state ON usage_queue(QueueState);
            CREATE INDEX IF NOT EXISTS ix_usage_queue_service_period ON usage_queue(ServiceCode, OccurredAtUtc);

            CREATE TABLE IF NOT EXISTS pending_authorizations (
                AuthorizationId TEXT PRIMARY KEY,
                ServiceCode TEXT NOT NULL,
                Unit TEXT NOT NULL,
                IsOfflineDecision INTEGER NOT NULL,
                ExpiresAtUtc TEXT NOT NULL
            );
            """;
        await cmd.ExecuteNonQueryAsync(ct);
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

    /// <summary>큐가 가득 찼으면(디스크 보호) false를 반환한다 — 호출부는 핵심 기능을 막지 않고 오류만 로깅해야 한다.</summary>
    public async Task<bool> TryEnqueueAsync(UsageQueueItem item, bool countsTowardConsumption, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);

            var pendingCount = await CountPendingAsync(conn, ct);
            if (pendingCount >= _options.UsageQueueMaxPendingItems)
            {
                _logger.LogError(
                    "Usage queue pending count {PendingCount} exceeds max {Max}; refusing to enqueue event {EventId}. " +
                    "errorCode={ErrorCode} — core.local_operations is unaffected, only usage reporting is paused.",
                    pendingCount, _options.UsageQueueMaxPendingItems, item.EventId, HuboneErrorCodes.UsageQueuePersistenceFailure);
                return false;
            }

            var now = DateTime.UtcNow;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO usage_queue
                    (EventId, ServiceCode, OccurredAtUtc, Quantity, Unit, Status, QueueState, CountsTowardConsumption,
                     CorrelationId, MetadataJson, Attempts, NextRetryAtUtc, CreatedAtUtc, UpdatedAtUtc)
                VALUES
                    ($eventId, $serviceCode, $occurredAtUtc, $quantity, $unit, $status, 'Queued', $counts,
                     $correlationId, $metadataJson, 0, NULL, $createdAtUtc, $updatedAtUtc)
                ON CONFLICT(EventId) DO NOTHING;
                """;
            cmd.Parameters.AddWithValue("$eventId", item.EventId.ToString());
            cmd.Parameters.AddWithValue("$serviceCode", item.ServiceCode);
            cmd.Parameters.AddWithValue("$occurredAtUtc", item.OccurredAtUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$quantity", item.Quantity.ToString(CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$unit", item.Unit);
            cmd.Parameters.AddWithValue("$status", item.Status);
            cmd.Parameters.AddWithValue("$counts", countsTowardConsumption ? 1 : 0);
            cmd.Parameters.AddWithValue("$correlationId", (object?)item.CorrelationId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$metadataJson", (object?)item.MetadataJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$createdAtUtc", now.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$updatedAtUtc", now.ToString("O", CultureInfo.InvariantCulture));

            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private static async Task<long> CountPendingAsync(SqliteConnection conn, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM usage_queue WHERE QueueState IN ('Queued','RetryScheduled');";
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<List<UsageQueueItem>> GetDueBatchAsync(int batchSize, DateTime nowUtc, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EventId, ServiceCode, OccurredAtUtc, Quantity, Unit, Status, CorrelationId, MetadataJson, Attempts, NextRetryAtUtc, CreatedAtUtc
            FROM usage_queue
            WHERE QueueState IN ('Queued','RetryScheduled') AND (NextRetryAtUtc IS NULL OR NextRetryAtUtc <= $now)
            ORDER BY CreatedAtUtc ASC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$now", nowUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$limit", batchSize);

        var results = new List<UsageQueueItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new UsageQueueItem(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                decimal.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetInt32(8),
                reader.IsDBNull(9) ? null : DateTime.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                DateTime.Parse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
        }
        return results;
    }

    public Task MarkSentAsync(IEnumerable<Guid> eventIds, CancellationToken ct = default)
        => UpdateQueueStateAsync(eventIds, "Sent", incrementAttempts: true, ct);

    public Task MarkAcknowledgedAsync(IEnumerable<Guid> eventIds, CancellationToken ct = default)
        => UpdateQueueStateAsync(eventIds, "Acknowledged", incrementAttempts: false, ct);

    public Task MarkPermanentlyRejectedAsync(Guid eventId, CancellationToken ct = default)
        => UpdateQueueStateAsync(new[] { eventId }, "PermanentlyRejected", incrementAttempts: false, ct);

    public async Task MarkRetryScheduledAsync(IEnumerable<Guid> eventIds, DateTime nextRetryAtUtc, CancellationToken ct = default)
    {
        var ids = eventIds.ToList();
        if (ids.Count == 0)
        {
            return;
        }

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            foreach (var id in ids)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    UPDATE usage_queue
                    SET QueueState = 'RetryScheduled', Attempts = Attempts + 1, NextRetryAtUtc = $next, UpdatedAtUtc = $now
                    WHERE EventId = $id;
                    """;
                cmd.Parameters.AddWithValue("$next", nextRetryAtUtc.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$id", id.ToString());
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task UpdateQueueStateAsync(IEnumerable<Guid> eventIds, string queueState, bool incrementAttempts, CancellationToken ct)
    {
        var ids = eventIds.ToList();
        if (ids.Count == 0)
        {
            return;
        }

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            foreach (var id in ids)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = incrementAttempts
                    ? "UPDATE usage_queue SET QueueState = $state, Attempts = Attempts + 1, UpdatedAtUtc = $now WHERE EventId = $id;"
                    : "UPDATE usage_queue SET QueueState = $state, UpdatedAtUtc = $now WHERE EventId = $id;";
                cmd.Parameters.AddWithValue("$state", queueState);
                cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$id", id.ToString());
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// 아직 서버에 확정 반영되지 않은(로컬에만 있는) 소비량 추정치.
    /// Acknowledged(이미 서버 집계에 반영됨)/PermanentlyRejected/Cancelled는 제외한다.
    /// </summary>
    public async Task<decimal> SumUnconfirmedForPeriodAsync(string serviceCode, DateTime periodStartUtc, CancellationToken ct = default)
    {
        var periodEndExclusive = periodStartUtc.AddMonths(1);
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Quantity FROM usage_queue
            WHERE ServiceCode = $serviceCode AND CountsTowardConsumption = 1
              AND QueueState IN ('Queued','Sent','RetryScheduled')
              AND OccurredAtUtc >= $start AND OccurredAtUtc < $end;
            """;
        cmd.Parameters.AddWithValue("$serviceCode", serviceCode);
        cmd.Parameters.AddWithValue("$start", periodStartUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$end", periodEndExclusive.ToString("O", CultureInfo.InvariantCulture));

        decimal sum = 0;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            sum += decimal.Parse(reader.GetString(0), CultureInfo.InvariantCulture);
        }
        return sum;
    }

    public async Task<(int Length, DateTime? OldestPendingAtUtc)> GetQueueSummaryAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*), MIN(CreatedAtUtc) FROM usage_queue WHERE QueueState IN ('Queued','RetryScheduled');";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            var length = reader.GetInt32(0);
            DateTime? oldest = reader.IsDBNull(1) ? null : DateTime.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            return (length, oldest);
        }
        return (0, null);
    }

    public async Task PruneOldAsync(int retentionDays, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
            await using var conn = await OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                DELETE FROM usage_queue
                WHERE QueueState IN ('Acknowledged','PermanentlyRejected','Cancelled') AND UpdatedAtUtc < $cutoff;
                DELETE FROM pending_authorizations WHERE ExpiresAtUtc < $cutoffAuth;
                """;
            cmd.Parameters.AddWithValue("$cutoff", cutoff.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$cutoffAuth", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task SavePendingAuthorizationAsync(PendingAuthorization auth, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = await OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO pending_authorizations (AuthorizationId, ServiceCode, Unit, IsOfflineDecision, ExpiresAtUtc)
                VALUES ($id, $serviceCode, $unit, $offline, $expires)
                ON CONFLICT(AuthorizationId) DO UPDATE SET
                    ServiceCode = excluded.ServiceCode, Unit = excluded.Unit,
                    IsOfflineDecision = excluded.IsOfflineDecision, ExpiresAtUtc = excluded.ExpiresAtUtc;
                """;
            cmd.Parameters.AddWithValue("$id", auth.AuthorizationId.ToString());
            cmd.Parameters.AddWithValue("$serviceCode", auth.ServiceCode);
            cmd.Parameters.AddWithValue("$unit", auth.Unit);
            cmd.Parameters.AddWithValue("$offline", auth.IsOfflineDecision ? 1 : 0);
            cmd.Parameters.AddWithValue("$expires", auth.ExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<PendingAuthorization?> GetPendingAuthorizationAsync(Guid authorizationId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT AuthorizationId, ServiceCode, Unit, IsOfflineDecision, ExpiresAtUtc FROM pending_authorizations WHERE AuthorizationId = $id;";
        cmd.Parameters.AddWithValue("$id", authorizationId.ToString());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }
        return new PendingAuthorization(
            Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
            reader.GetInt32(3) == 1, DateTime.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    public ValueTask DisposeAsync()
    {
        _writeLock.Dispose();
        return ValueTask.CompletedTask;
    }
}
