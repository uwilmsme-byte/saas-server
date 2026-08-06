using System.Security.Cryptography;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Hubone.Shared.Updates;
using Hubone.Updater.Abstractions;
using Hubone.Updater.Options;
using Hubone.Updater.Services;
using Hubone.Updater.State;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Orchestration;

/// <summary>
/// 업데이트 A~F 단계를 전부 구현하는 상태 머신. 모든 부수효과(systemd, Asterisk, 파일시스템, DB backup,
/// health check)는 주입된 인터페이스를 통해서만 일어나므로 이 클래스 자체는 fake 구현으로 완전히
/// 테스트할 수 있다. 각 상태 전이마다 UpdateStateStore에 즉시 기록해 전원 장애에도 복구 가능하게 한다.
/// </summary>
public sealed class UpdateOrchestrator
{
    private readonly UpdaterOptions _options;
    private readonly IReleaseFileSystem _fileSystem;
    private readonly ISystemdServiceController _serviceController;
    private readonly ICallActivityChecker _callChecker;
    private readonly IDatabaseBackupService _backupService;
    private readonly IHealthChecker _healthChecker;
    private readonly IArtifactDownloader _downloader;
    private readonly ILocalEnvironmentInfo _localEnvironment;
    private readonly UpdateStateStore _stateStore;
    private readonly IUpdateProgressReporter _reporter;
    private readonly Ed25519Verifier _manifestVerifier;
    private readonly ILogger<UpdateOrchestrator> _logger;

    /// <summary>기본 5분이지만 테스트에서는 매우 짧게 줄일 수 있다.</summary>
    public TimeSpan StabilityObservationWindow { get; init; }

    public UpdateOrchestrator(
        UpdaterOptions options,
        IReleaseFileSystem fileSystem,
        ISystemdServiceController serviceController,
        ICallActivityChecker callChecker,
        IDatabaseBackupService backupService,
        IHealthChecker healthChecker,
        IArtifactDownloader downloader,
        ILocalEnvironmentInfo localEnvironment,
        UpdateStateStore stateStore,
        IUpdateProgressReporter reporter,
        Ed25519Verifier manifestVerifier,
        ILogger<UpdateOrchestrator> logger)
    {
        _options = options;
        _fileSystem = fileSystem;
        _serviceController = serviceController;
        _callChecker = callChecker;
        _backupService = backupService;
        _healthChecker = healthChecker;
        _downloader = downloader;
        _localEnvironment = localEnvironment;
        _stateStore = stateStore;
        _reporter = reporter;
        _manifestVerifier = manifestVerifier;
        _logger = logger;
        StabilityObservationWindow = TimeSpan.FromMinutes(options.StabilityObservationMinutes);
    }

    /// <summary>
    /// plan 하나에 대해 한 단계 더 진행을 시도한다. 여러 번 호출돼도 안전하다(이미 끝난 단계는 건너뛴다) —
    /// UpdaterWorker가 polling마다 이 메서드를 부른다.
    /// </summary>
    public async Task ProcessAsync(UpdatePlanResponse plan, CancellationToken ct)
    {
        if (!plan.HasPlan || plan.AttemptId is null || plan.Manifest is null || plan.ArtifactUrl is null)
        {
            return;
        }

        var state = _stateStore.Load();

        // 다른 attempt가 이미 진행 중이면(락) 새 plan을 시작하지 않는다 — 동시에 두 업데이트 금지.
        if (!state.IsIdle && state.AttemptId != plan.AttemptId)
        {
            _logger.LogInformation("Attempt {ActiveAttemptId} already in progress; ignoring new plan {NewAttemptId}.", state.AttemptId, plan.AttemptId);
            return;
        }

        if (state.IsIdle)
        {
            state = new UpdateState
            {
                AttemptId = plan.AttemptId,
                DeploymentId = plan.DeploymentId,
                FromVersion = _fileSystem.GetCurrentVersion(),
                TargetVersion = plan.TargetVersion,
                Status = "Pending",
            };
            SaveAndReport(state);
        }

        try
        {
            await RunStateMachineAsync(plan, state, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error while processing update attempt {AttemptId}.", plan.AttemptId);
            state.Status = "Failed";
            state.ErrorCode = "UPDATER_INTERNAL_ERROR";
            SaveAndReport(state);
        }
    }

    private async Task RunStateMachineAsync(UpdatePlanResponse plan, UpdateState state, CancellationToken ct)
    {
        var manifest = plan.Manifest!;

        // --- A. 다운로드 및 준비 ---
        if (state.Status is "Pending" or "Downloading")
        {
            state.Status = "Downloading";
            SaveAndReport(state);

            if (!_fileSystem.ReleaseExists(manifest.Version))
            {
                var tempFile = await _downloader.DownloadToTempFileAsync(plan.ArtifactUrl!, ct);
                try
                {
                    if (!VerifyDownloadedArtifact(manifest, plan.ManifestSignatureBase64, tempFile, out var reason))
                    {
                        state.Status = "PreflightFailed";
                        state.ErrorCode = reason;
                        SaveAndReport(state, isTerminal: true);
                        return;
                    }

                    await using var fileStream = File.OpenRead(tempFile);
                    await _fileSystem.ExtractArchiveToStagingAsync(manifest.Version, fileStream, ct);
                    _fileSystem.PromoteStagingToRelease(manifest.Version);
                }
                finally
                {
                    File.Delete(tempFile);
                }
            }

            state.Status = "Downloaded";
            SaveAndReport(state);
        }

        // --- window/통화 대기 ---
        if (!plan.ExecutionPolicy!.AllowInstallNow)
        {
            state.Status = "WaitingForWindow";
            SaveAndReport(state);
            return; // 다음 polling에서 다시 시도
        }

        var activeCalls = plan.ExecutionPolicy.RequireNoActiveCalls ? await _callChecker.GetActiveCallCountAsync(ct) : 0;
        if (activeCalls > 0)
        {
            state.Status = "WaitingForNoActiveCalls";
            SaveAndReport(state);
            return;
        }

        // --- B. 사전 점검 ---
        var preflightFailure = RunPreflightChecks(manifest);
        if (preflightFailure is not null)
        {
            state.Status = "PreflightFailed";
            state.ErrorCode = preflightFailure;
            SaveAndReport(state, isTerminal: true);
            return;
        }

        // --- C. 백업 ---
        var backup = await _backupService.BackupAsync(manifest.Version, ct);
        if (!backup.Success)
        {
            state.Status = "Failed";
            state.ErrorCode = backup.ErrorCodeSafe ?? "BACKUP_FAILED";
            SaveAndReport(state, isTerminal: true);
            return;
        }

        // --- D. 정상 종료 → 전환 → 재시작 ---
        state.Status = "Stopping";
        SaveAndReport(state);

        var stoppedCleanly = await _serviceController.StopGracefullyAsync(_options.HuboneServiceUnitName, TimeSpan.FromSeconds(_options.GracefulStopTimeoutSeconds), ct);
        if (!stoppedCleanly)
        {
            // 강제 kill하지 않는다. 기존 버전 그대로 재시작을 시도하고 업데이트는 중단한다.
            await _serviceController.StartAsync(_options.HuboneServiceUnitName, ct);
            state.Status = "Failed";
            state.ErrorCode = "GRACEFUL_STOP_TIMEOUT";
            SaveAndReport(state, isTerminal: true);
            return;
        }

        state.Status = "Switching";
        SaveAndReport(state);
        _fileSystem.SwitchCurrentTo(manifest.Version);

        state.Status = "Starting";
        SaveAndReport(state);
        await _serviceController.StartAsync(_options.HuboneServiceUnitName, ct);

        // --- E. Health check ---
        state.Status = "HealthChecking";
        SaveAndReport(state);

        var healthy = await IsHealthyAsync(manifest, ct);

        if (healthy)
        {
            state.Status = "Succeeded";
            state.LastKnownGoodVersion = manifest.Version;
            SaveAndReport(state, isTerminal: true, installedVersion: manifest.Version);
            return;
        }

        // --- F. 자동 rollback ---
        await RollBackAsync(state, "Health check failed after switching to " + manifest.Version, ct);
    }

    private async Task RollBackAsync(UpdateState state, string reason, CancellationToken ct)
    {
        state.Status = "RollingBack";
        state.RollbackReason = reason;
        SaveAndReport(state);

        await _serviceController.StopGracefullyAsync(_options.HuboneServiceUnitName, TimeSpan.FromSeconds(_options.GracefulStopTimeoutSeconds), ct);
        _fileSystem.RevertCurrentToPrevious();
        await _serviceController.StartAsync(_options.HuboneServiceUnitName, ct);

        var previousHealthy = await IsHealthyAsync(manifestForCurrentAfterRollback: null, ct);

        if (previousHealthy)
        {
            state.Status = "RolledBack";
            SaveAndReport(state, isTerminal: true, installedVersion: _fileSystem.GetCurrentVersion());
        }
        else
        {
            state.Status = "Failed";
            state.ErrorCode = "ROLLBACK_HEALTHCHECK_FAILED";
            SaveAndReport(state, isTerminal: true);
        }
    }

    /// <summary>rollback 이후에는 원래 manifest의 health check 설정을 신뢰할 수 없으므로 기본 timeout/엔드포인트를 쓴다.</summary>
    private async Task<bool> IsHealthyAsync(ReleaseManifest? manifestForCurrentAfterRollback, CancellationToken ct)
    {
        var timeoutSeconds = manifestForCurrentAfterRollback?.HealthCheck.TimeoutSeconds ?? _options.DefaultHealthCheckTimeoutSeconds;
        var endpoints = manifestForCurrentAfterRollback?.HealthCheck.RequiredEndpoints ?? new List<string> { "/healthz", "/readyz" };

        if (!await _serviceController.IsActiveAsync(_options.HuboneServiceUnitName, ct))
        {
            return false;
        }

        if (!await _healthChecker.CheckAllAsync(_options.HealthCheckBaseUrl, endpoints, TimeSpan.FromSeconds(timeoutSeconds), ct))
        {
            return false;
        }

        // 안정성 관찰: 짧은 간격으로 폴링하며 restart loop나 비정상 종료가 없는지 확인한다.
        var deadline = DateTime.UtcNow + StabilityObservationWindow;
        var fifthOfWindow = StabilityObservationWindow / 5;
        var pollInterval = fifthOfWindow < TimeSpan.FromMilliseconds(50) ? TimeSpan.FromMilliseconds(50)
            : fifthOfWindow > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30)
            : fifthOfWindow;
        var initialRestartCount = await _serviceController.GetRecentRestartCountAsync(_options.HuboneServiceUnitName, ct);

        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(pollInterval, ct);
            if (!await _serviceController.IsActiveAsync(_options.HuboneServiceUnitName, ct))
            {
                return false;
            }
            var restartCount = await _serviceController.GetRecentRestartCountAsync(_options.HuboneServiceUnitName, ct);
            if (restartCount > initialRestartCount)
            {
                return false; // restart loop 감지
            }
        }

        return true;
    }

    private string? RunPreflightChecks(ReleaseManifest manifest)
    {
        if (!manifest.RollbackCompatible)
        {
            return "RELEASE_NOT_ROLLBACK_COMPATIBLE";
        }

        var freeBytes = _fileSystem.GetFreeDiskBytes();
        if (freeBytes < _options.MinimumFreeDiskBytes)
        {
            return "INSUFFICIENT_DISK_SPACE";
        }

        var schemaVersion = _localEnvironment.GetDatabaseSchemaVersion();
        if (schemaVersion != 0)
        {
            var schemaResult = ManifestValidator.ValidateSchemaCompatibility(manifest, schemaVersion);
            if (!schemaResult.IsValid)
            {
                return "DB_SCHEMA_INCOMPATIBLE";
            }
        }
        else
        {
            _logger.LogWarning("Local DB schema version unknown — skipping schema compatibility check (best effort).");
        }

        if (!_fileSystem.ReleaseExists(manifest.Version))
        {
            return "RELEASE_NOT_PREPARED";
        }

        return null;
    }

    private bool VerifyDownloadedArtifact(ReleaseManifest manifest, string? signatureBase64, string tempFilePath, out string reasonCode)
    {
        if (string.IsNullOrEmpty(signatureBase64))
        {
            reasonCode = "MANIFEST_SIGNATURE_MISSING";
            return false;
        }

        var signatureResult = ManifestValidator.ValidateSignature(manifest, signatureBase64, _manifestVerifier);
        if (!signatureResult.IsValid)
        {
            reasonCode = "MANIFEST_SIGNATURE_INVALID";
            return false;
        }

        var productResult = ManifestValidator.ValidateProduct(manifest, _options.Product);
        if (!productResult.IsValid)
        {
            reasonCode = "PRODUCT_MISMATCH";
            return false;
        }

        var currentVersion = _fileSystem.GetCurrentVersion();
        var versionResult = ManifestValidator.ValidateVersionSupported(manifest, currentVersion ?? "0.0.0");
        if (!versionResult.IsValid)
        {
            reasonCode = "CURRENT_VERSION_NOT_SUPPORTED";
            return false;
        }

        using var sha256 = SHA256.Create();
        using var stream = File.OpenRead(tempFilePath);
        var hash = Convert.ToHexString(sha256.ComputeHash(stream)).ToLowerInvariant();
        var actualSize = new FileInfo(tempFilePath).Length;

        var integrityResult = ManifestValidator.ValidateArtifactIntegrity(manifest, hash, actualSize);
        if (!integrityResult.IsValid)
        {
            reasonCode = integrityResult.FailureCode == ManifestValidationFailureCode.ArtifactHashMismatch
                ? "ARTIFACT_SHA256_MISMATCH" : "ARTIFACT_SIZE_MISMATCH";
            return false;
        }

        reasonCode = string.Empty;
        return true;
    }

    /// <summary>
    /// 전원 장애 등으로 Updater가 예기치 않게 재시작됐을 때, update-state.json을 읽어
    /// 마지막으로 알려진 정상 버전으로 안전하게 복구한다. 시작 시 한 번 호출된다.
    /// </summary>
    public async Task RecoverIfNeededAsync(CancellationToken ct)
    {
        var state = _stateStore.Load();
        if (state.IsIdle || IsTerminalStatus(state.Status))
        {
            return;
        }

        _logger.LogWarning("Updater restarted while attempt {AttemptId} was in state {Status}; recovering.", state.AttemptId, state.Status);

        switch (state.Status)
        {
            case "Downloading" or "Downloaded" or "WaitingForWindow" or "WaitingForNoActiveCalls":
                // current를 아직 건드리지 않았다 — 다음 ProcessAsync 호출에서 이어서 진행하면 된다.
                return;

            case "Stopping":
                // current는 아직 안 바뀌었을 가능성이 높다 — 기존 버전으로 재시작만 시도.
                await _serviceController.StartAsync(_options.HuboneServiceUnitName, ct);
                state.Status = "Failed";
                state.ErrorCode = "INTERRUPTED_DURING_STOP";
                SaveAndReport(state, isTerminal: true);
                return;

            case "Switching" or "Starting" or "HealthChecking" or "RollingBack":
                var safeTarget = state.LastKnownGoodVersion ?? state.FromVersion;
                if (safeTarget is not null && _fileSystem.ReleaseExists(safeTarget) && _fileSystem.GetCurrentVersion() != safeTarget)
                {
                    _fileSystem.SwitchCurrentTo(safeTarget);
                }
                await _serviceController.StartAsync(_options.HuboneServiceUnitName, ct);

                var healthy = await IsHealthyAsync(null, ct);
                state.Status = healthy ? "RolledBack" : "Failed";
                state.RollbackReason = "Recovered after unexpected Updater/system interruption (possible power loss).";
                if (!healthy)
                {
                    state.ErrorCode = "ROLLBACK_HEALTHCHECK_FAILED";
                }
                SaveAndReport(state, isTerminal: true, installedVersion: healthy ? _fileSystem.GetCurrentVersion() : null);
                return;
        }
    }

    private static bool IsTerminalStatus(string status)
        => status is "Succeeded" or "RolledBack" or "Failed" or "Cancelled" or "PreflightFailed";

    private void SaveAndReport(UpdateState state, bool isTerminal = false, string? installedVersion = null)
    {
        if (state.AttemptId is not null)
        {
            _reporter.Report(new UpdateProgressState
            {
                AttemptId = state.AttemptId.Value,
                Status = state.Status,
                ErrorCode = state.ErrorCode,
                ErrorMessageSafe = state.ErrorCode, // 상세 메시지는 아직 만들지 않는다 — 안전한 코드만 전달.
                RollbackReason = state.RollbackReason,
                InstalledVersion = installedVersion,
                IsTerminal = isTerminal,
            });
        }

        if (isTerminal)
        {
            // 진행 상태 파일에는 이미 이 terminal 결과가 기록됐다(위에서 Report). 디스크의 update-state.json은
            // "다음 plan을 새로 받을 준비가 된 idle 상태"로 한 번에 남겨, 중간에 죽어도 lock이 영구히 걸리지 않게 한다.
            var lastKnownGood = state.Status is "Succeeded" or "RolledBack" ? (installedVersion ?? state.LastKnownGoodVersion) : state.LastKnownGoodVersion;
            _stateStore.Save(new UpdateState { LastKnownGoodVersion = lastKnownGood, Status = "Idle" });
        }
        else
        {
            _stateStore.Save(state);
        }
    }
}
