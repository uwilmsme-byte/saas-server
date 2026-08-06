using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Usage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.LocalAgent.Tests;

public class UsageQueueStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"hubone-usage-queue-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = _dbPath + suffix;
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { /* best effort cleanup */ }
            }
        }
    }

    private UsageQueueStore CreateStore()
    {
        var options = new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            UsageQueueDbPath = _dbPath,
            UsageQueueMaxPendingItems = 100,
        };
        return new UsageQueueStore(options, NullLogger<UsageQueueStore>.Instance);
    }

    private static UsageQueueItem MakeItem(DateTime createdAtUtc) => new(
        EventId: Guid.NewGuid(), ServiceCode: "messaging.sms.count", OccurredAtUtc: DateTime.UtcNow,
        Quantity: 1, Unit: "count", Status: "Accepted", CorrelationId: null, MetadataJson: null,
        Attempts: 0, NextRetryAtUtc: null, CreatedAtUtc: createdAtUtc);

    [Fact]
    public async Task EnqueuedItem_SurvivesCreatingANewStoreInstance_SimulatingProcessRestart()
    {
        var store1 = CreateStore();
        await store1.InitializeAsync();
        var item = MakeItem(DateTime.UtcNow);
        var enqueued = await store1.TryEnqueueAsync(item, countsTowardConsumption: true);
        Assert.True(enqueued);

        // "재시작"을 흉내: 완전히 새로운 UsageQueueStore 인스턴스가 같은 DB 파일을 연다 (메모리 큐가 아님을 증명).
        var store2 = CreateStore();
        var batch = await store2.GetDueBatchAsync(10, DateTime.UtcNow);

        Assert.Contains(batch, b => b.EventId == item.EventId);
    }

    [Fact]
    public async Task DueBatch_ReturnsItemsInCreationOrder_ForSequentialSyncing()
    {
        var store = CreateStore();
        await store.InitializeAsync();

        var first = MakeItem(DateTime.UtcNow);
        await store.TryEnqueueAsync(first, true);
        await Task.Delay(20);
        var second = MakeItem(DateTime.UtcNow);
        await store.TryEnqueueAsync(second, true);
        await Task.Delay(20);
        var third = MakeItem(DateTime.UtcNow);
        await store.TryEnqueueAsync(third, true);

        var batch = await store.GetDueBatchAsync(10, DateTime.UtcNow);

        Assert.Equal(new[] { first.EventId, second.EventId, third.EventId }, batch.Select(b => b.EventId));
    }

    [Fact]
    public async Task AcknowledgedItems_AreExcludedFromFutureDueBatches()
    {
        var store = CreateStore();
        await store.InitializeAsync();
        var item = MakeItem(DateTime.UtcNow);
        await store.TryEnqueueAsync(item, true);

        await store.MarkSentAsync(new[] { item.EventId });
        await store.MarkAcknowledgedAsync(new[] { item.EventId });

        var batch = await store.GetDueBatchAsync(10, DateTime.UtcNow);
        Assert.DoesNotContain(batch, b => b.EventId == item.EventId);
    }

    [Fact]
    public async Task QueueSummary_ReportsLengthAndOldestPendingTimestamp()
    {
        var store = CreateStore();
        await store.InitializeAsync();

        var beforeFirstInsert = DateTime.UtcNow;
        await store.TryEnqueueAsync(MakeItem(DateTime.UtcNow), true);
        await Task.Delay(20);
        await store.TryEnqueueAsync(MakeItem(DateTime.UtcNow), true);
        var afterInserts = DateTime.UtcNow;

        var (length, oldest) = await store.GetQueueSummaryAsync();

        Assert.Equal(2, length);
        Assert.NotNull(oldest);
        // CreatedAtUtc는 큐에 실제로 삽입된 시각(저장소가 직접 찍는 값)이어야 한다 — 호출부가 넘긴 힌트가 아니라.
        Assert.InRange(oldest!.Value, beforeFirstInsert.AddMilliseconds(-50), afterInserts.AddMilliseconds(50));
    }

    [Fact]
    public async Task MaxPendingItems_Exceeded_RefusesNewEnqueue_WithoutThrowing()
    {
        var options = new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            UsageQueueDbPath = _dbPath,
            UsageQueueMaxPendingItems = 2,
        };
        var store = new UsageQueueStore(options, NullLogger<UsageQueueStore>.Instance);
        await store.InitializeAsync();

        Assert.True(await store.TryEnqueueAsync(MakeItem(DateTime.UtcNow), true));
        Assert.True(await store.TryEnqueueAsync(MakeItem(DateTime.UtcNow), true));

        // 3번째는 큐가 꽉 차서 거부되어야 한다 — 예외를 던지지 않고 false만 반환(핵심 기능 무영향).
        var thirdEnqueued = await store.TryEnqueueAsync(MakeItem(DateTime.UtcNow), true);
        Assert.False(thirdEnqueued);
    }
}
