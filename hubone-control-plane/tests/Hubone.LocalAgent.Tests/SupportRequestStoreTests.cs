using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.LocalAgent.Tests;

/// <summary>시나리오 #18: Local Agent 재시작 후에도 승인 대기 요청과 상태가 유지된다.</summary>
public class SupportRequestStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"hubone-support-{Guid.NewGuid():N}.db");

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

    private SupportRequestStore CreateStore()
    {
        var options = new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://localhost/",
            SigningPublicKeyBase64 = "unused",
            SupportRequestDbPath = _dbPath,
        };
        return new SupportRequestStore(options, NullLogger<SupportRequestStore>.Instance);
    }

    [Fact]
    public async Task DiagnosticRequest_SurvivesStoreRestart()
    {
        var requestId = Guid.NewGuid();
        var storeBeforeRestart = CreateStore();
        await storeBeforeRestart.InitializeAsync();
        await storeBeforeRestart.UpsertDiagnosticRequestAsync(new LocalDiagnosticRequest(
            requestId, "system.snapshot", "test", null, DateTime.UtcNow, DateTime.UtcNow.AddHours(72), "PendingApproval"));

        // "재시작"을 흉내낸다 — 같은 DB 파일을 가리키는 완전히 새 인스턴스를 만든다.
        var storeAfterRestart = CreateStore();
        await storeAfterRestart.InitializeAsync();
        var pending = await storeAfterRestart.GetPendingDiagnosticRequestsAsync();

        Assert.Contains(pending, r => r.RequestId == requestId && r.LocalStatus == "PendingApproval");
    }

    [Fact]
    public async Task RemoteAction_SurvivesStoreRestart()
    {
        var actionId = Guid.NewGuid();
        var storeBeforeRestart = CreateStore();
        await storeBeforeRestart.InitializeAsync();
        await storeBeforeRestart.UpsertRemoteActionAsync(new LocalRemoteAction(
            actionId, "ServiceStatusRefresh", null, DateTime.UtcNow, DateTime.UtcNow.AddHours(72), "PendingApproval"));

        var storeAfterRestart = CreateStore();
        await storeAfterRestart.InitializeAsync();
        var pending = await storeAfterRestart.GetPendingRemoteActionsAsync();

        Assert.Contains(pending, a => a.ActionId == actionId && a.LocalStatus == "PendingApproval");
    }

    [Fact]
    public async Task MarkDiagnosticLocalStatus_RemovesItFromPendingList_AndSurvivesRestart()
    {
        // "업로드 재시도 상태"의 최소 형태 — LocalStatus가 터미널로 바뀐 뒤에도 재시작 후 유지되는지 확인한다.
        var requestId = Guid.NewGuid();
        var store = CreateStore();
        await store.InitializeAsync();
        await store.UpsertDiagnosticRequestAsync(new LocalDiagnosticRequest(
            requestId, "system.snapshot", "test", null, DateTime.UtcNow, DateTime.UtcNow.AddHours(72), "PendingApproval"));
        await store.MarkDiagnosticLocalStatusAsync(requestId, "Completed");

        var restarted = CreateStore();
        await restarted.InitializeAsync();
        var pending = await restarted.GetPendingDiagnosticRequestsAsync();
        var record = await restarted.GetDiagnosticRequestAsync(requestId);

        Assert.DoesNotContain(pending, r => r.RequestId == requestId);
        Assert.Equal("Completed", record!.LocalStatus);
    }
}
