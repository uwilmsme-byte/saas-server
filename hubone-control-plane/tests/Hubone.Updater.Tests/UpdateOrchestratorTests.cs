using Hubone.Updater.State;
using Xunit;

namespace Hubone.Updater.Tests;

public class UpdateOrchestratorTests
{
    [Fact]
    public async Task InvalidManifestSignature_DoesNotSwitchCurrent()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        var plan = harness.BuildSignedPlan("1.1.0", tamperSignature: true);

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Equal("PreflightFailed", harness.Reporter.Last?.Status);
        Assert.Equal("MANIFEST_SIGNATURE_INVALID", harness.Reporter.Last?.ErrorCode);
    }

    [Fact]
    public async Task ArtifactShaMismatch_DoesNotInstall()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        var plan = harness.BuildSignedPlan("1.1.0", tamperHash: true);

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Equal("ARTIFACT_SHA256_MISMATCH", harness.Reporter.Last?.ErrorCode);
    }

    [Fact]
    public async Task SuccessfulUpdate_NeverModifiesThePreviousReleaseFilesInPlace()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        var oldReleaseFile = Path.Combine(harness.Options.ReleasesDirectory, "1.0.0", "app.txt");
        var originalBytes = File.ReadAllBytes(oldReleaseFile);

        var plan = harness.BuildSignedPlan("1.1.0");
        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("Succeeded", harness.Reporter.Last?.Status);
        Assert.Equal("1.1.0", harness.FileSystem.GetCurrentVersion());
        Assert.Equal("1.0.0", harness.FileSystem.GetPreviousVersion());
        // 예전 release 디렉터리는 손 하나 대지 않고 그대로 남아있어야 한다.
        Assert.Equal(originalBytes, File.ReadAllBytes(oldReleaseFile));
    }

    [Fact]
    public async Task BackupFailure_PreventsVersionSwitch()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        harness.BackupService.Succeeds = false;
        var plan = harness.BuildSignedPlan("1.1.0");

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Equal("Failed", harness.Reporter.Last?.Status);
        Assert.Equal("BACKUP_SCRIPT_FAILED", harness.Reporter.Last?.ErrorCode);
        Assert.Equal(0, harness.ServiceController.StopCallCount); // 백업 실패 시 서비스는 건드리지도 않는다.
    }

    [Fact]
    public async Task ActiveCalls_DefersInstallation()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        harness.CallChecker.ActiveCallCount = 3;
        var plan = harness.BuildSignedPlan("1.1.0");

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("WaitingForNoActiveCalls", harness.Reporter.Last?.Status);
        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Equal(0, harness.BackupService.CallCount);
    }

    [Fact]
    public async Task OutsideMaintenanceWindow_PreparesButDoesNotInstall()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        var plan = harness.BuildSignedPlan("1.1.0", allowInstallNow: false);

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("WaitingForWindow", harness.Reporter.Last?.Status);
        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.True(harness.FileSystem.ReleaseExists("1.1.0")); // 다운로드/준비는 되어 있어야 한다.
    }

    [Fact]
    public async Task GracefulStopTimeout_RestartsOldVersionAndAbortsUpdate()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        harness.ServiceController.StopSucceeds = false;
        var plan = harness.BuildSignedPlan("1.1.0");

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("Failed", harness.Reporter.Last?.Status);
        Assert.Equal("GRACEFUL_STOP_TIMEOUT", harness.Reporter.Last?.ErrorCode);
        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.True(harness.ServiceController.StartCallCount >= 1); // 기존 버전으로 재시작을 시도했다.
    }

    [Fact]
    public async Task HealthCheckFailure_TriggersAutomaticRollback_AndEndsHealthy()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        harness.HealthChecker.Results.Enqueue(false); // 새 버전 health check 실패
        // 큐가 비면 DefaultResult(true)를 씀 — rollback 이후 health check는 성공.
        var plan = harness.BuildSignedPlan("1.1.0");

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("RolledBack", harness.Reporter.Last?.Status);
        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Contains(harness.Reporter.Reports, r => r.Status == "RollingBack");
    }

    [Fact]
    public async Task RollbackHealthCheckAlsoFails_EndsAsFailedWithCriticalErrorCode()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");
        harness.HealthChecker.Results.Enqueue(false); // 새 버전 실패
        harness.HealthChecker.Results.Enqueue(false); // rollback 이후에도 실패
        var plan = harness.BuildSignedPlan("1.1.0");

        await harness.CreateOrchestrator().ProcessAsync(plan, CancellationToken.None);

        Assert.Equal("Failed", harness.Reporter.Last?.Status);
        Assert.Equal("ROLLBACK_HEALTHCHECK_FAILED", harness.Reporter.Last?.ErrorCode);
    }

    [Fact]
    public async Task NoPlan_DoesNothing()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");

        await harness.CreateOrchestrator().ProcessAsync(new Hubone.Shared.Dto.UpdatePlanResponse { HasPlan = false }, CancellationToken.None);

        Assert.Equal(0, harness.ServiceController.StopCallCount);
        Assert.Equal(0, harness.ServiceController.StartCallCount);
        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.Empty(harness.Reporter.Reports);
    }

    [Fact]
    public async Task RecoverAfterSimulatedPowerLoss_RestoresLastKnownGoodVersion()
    {
        using var harness = new OrchestratorTestHarness();
        harness.SeedInitialRelease("1.0.0");

        // "전원 장애" 시뮬레이션: current를 1.1.0으로 이미 전환했지만 Starting/HealthChecking 도중
        // 프로세스가 죽어 update-state.json에는 아직 Switching이 기록돼 있는 상태를 흉내낸다.
        var newReleasePath = Path.Combine(harness.Options.ReleasesDirectory, "1.1.0");
        Directory.CreateDirectory(newReleasePath);
        File.WriteAllText(Path.Combine(newReleasePath, "app.txt"), "app version 1.1.0");
        harness.FileSystem.SwitchCurrentTo("1.1.0");
        Assert.Equal("1.1.0", harness.FileSystem.GetCurrentVersion());

        var attemptId = Guid.NewGuid();
        harness.StateStore.Save(new UpdateState
        {
            AttemptId = attemptId,
            FromVersion = "1.0.0",
            TargetVersion = "1.1.0",
            Status = "Switching",
            LastKnownGoodVersion = "1.0.0",
        });

        // "재부팅" 시뮬레이션: 완전히 새 Orchestrator 인스턴스(같은 디스크 상태를 가리킴).
        var recoveredOrchestrator = harness.CreateOrchestrator();
        await recoveredOrchestrator.RecoverIfNeededAsync(CancellationToken.None);

        Assert.Equal("1.0.0", harness.FileSystem.GetCurrentVersion());
        Assert.True(harness.ServiceController.StartCallCount >= 1);
        Assert.Equal("RolledBack", harness.Reporter.Last?.Status);
    }
}
