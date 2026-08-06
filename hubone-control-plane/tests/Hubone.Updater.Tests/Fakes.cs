using Hubone.Updater.Abstractions;

namespace Hubone.Updater.Tests;

public sealed class FakeSystemdServiceController : ISystemdServiceController
{
    public bool IsActive { get; set; } = true;
    public bool StopSucceeds { get; set; } = true;
    public int RestartCount { get; set; }
    public int StopCallCount { get; private set; }
    public int StartCallCount { get; private set; }

    public Task<bool> StopGracefullyAsync(string unitName, TimeSpan timeout, CancellationToken ct = default)
    {
        StopCallCount++;
        if (StopSucceeds)
        {
            IsActive = false;
        }
        return Task.FromResult(StopSucceeds);
    }

    public Task StartAsync(string unitName, CancellationToken ct = default)
    {
        StartCallCount++;
        IsActive = true;
        return Task.CompletedTask;
    }

    public Task<bool> IsActiveAsync(string unitName, CancellationToken ct = default) => Task.FromResult(IsActive);

    public Task<int> GetRecentRestartCountAsync(string unitName, CancellationToken ct = default) => Task.FromResult(RestartCount);
}

public sealed class FakeCallActivityChecker : ICallActivityChecker
{
    public int ActiveCallCount { get; set; }
    public Task<int> GetActiveCallCountAsync(CancellationToken ct = default) => Task.FromResult(ActiveCallCount);
}

public sealed class FakeDatabaseBackupService : IDatabaseBackupService
{
    public bool Succeeds { get; set; } = true;
    public int CallCount { get; private set; }

    public Task<BackupResult> BackupAsync(string label, CancellationToken ct = default)
    {
        CallCount++;
        return Task.FromResult(Succeeds
            ? new BackupResult(true, $"/fake/backups/{label}", null)
            : new BackupResult(false, null, "BACKUP_SCRIPT_FAILED"));
    }
}

/// <summary>기본은 성공. 큐에 넣은 값이 있으면 순서대로 하나씩 소비한다(rollback 시나리오에서 유용).</summary>
public sealed class FakeHealthChecker : IHealthChecker
{
    public Queue<bool> Results { get; } = new();
    public bool DefaultResult { get; set; } = true;

    public Task<bool> CheckAllAsync(string baseUrl, IReadOnlyCollection<string> endpoints, TimeSpan timeout, CancellationToken ct = default)
        => Task.FromResult(Results.Count > 0 ? Results.Dequeue() : DefaultResult);
}

public sealed class FakeArtifactDownloader : Hubone.Updater.Services.IArtifactDownloader
{
    public byte[] Content { get; set; } = { 1, 2, 3 };

    public Task<string> DownloadToTempFileAsync(string artifactUrl, CancellationToken ct = default)
    {
        var path = Path.Combine(Path.GetTempPath(), $"fake-artifact-{Guid.NewGuid():N}.zip");
        File.WriteAllBytes(path, Content);
        return Task.FromResult(path);
    }
}

public sealed class FakeLocalEnvironmentInfo : ILocalEnvironmentInfo
{
    public int SchemaVersion { get; set; }
    public int GetDatabaseSchemaVersion() => SchemaVersion;
}

public sealed class RecordingProgressReporter : Hubone.Updater.Services.IUpdateProgressReporter
{
    public List<Hubone.Shared.Dto.UpdateProgressState> Reports { get; } = new();
    public void Report(Hubone.Shared.Dto.UpdateProgressState state) => Reports.Add(state);
    public Hubone.Shared.Dto.UpdateProgressState? Last => Reports.Count > 0 ? Reports[^1] : null;
}
