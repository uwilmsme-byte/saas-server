using System.Text.Json;
using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Options;

namespace Hubone.LocalAgent.Updates;

/// <summary>
/// 3단계: update plan을 주기적으로 조회해 로컬 공유 파일로 hubone-updater.service에 인계하고,
/// Updater가 남긴 진행 상태 파일을 관찰해 중앙에 전달한다. 이 클래스만 중앙과 HTTP로 통신한다 —
/// Updater는 device credential을 전혀 갖지 않는다.
/// </summary>
public sealed class UpdatePlanPollingWorker : BackgroundService
{
    private readonly LocalAgentOptions _options;
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly ILogger<UpdatePlanPollingWorker> _logger;

    private (Guid AttemptId, string Status, DateTime UpdatedAtUtc)? _lastForwarded;

    public UpdatePlanPollingWorker(
        IOptions<LocalAgentOptions> options,
        ControlPlaneApiClient apiClient,
        DeviceCredentialStore credentialStore,
        ILogger<UpdatePlanPollingWorker> logger)
    {
        _options = options.Value;
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(_options.UpdatePlanPollIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Update plan poll tick failed; will retry next cycle.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var credential = _credentialStore.Load();
        if (credential is null)
        {
            return; // 아직 enroll 전.
        }

        // 1) 최신 plan을 받아 Updater에 인계.
        var plan = await _apiClient.GetUpdatePlanAsync(credential.DeviceId, credential.Credential, ct);

        if (plan.HasPlan && plan.PendingCommands.Any(c => c.CommandType == "InstallNow") && plan.ExecutionPolicy is not null)
        {
            // 운영자가 즉시 설치를 요청했다 — maintenance window 대기만 건너뛴다.
            // 통화 중 여부/사전 점검 등 나머지 안전장치는 Updater가 그대로 적용한다.
            plan.ExecutionPolicy.AllowInstallNow = true;
            _logger.LogInformation("InstallNow command received — bypassing maintenance window wait for attempt {AttemptId}.", plan.AttemptId);
        }

        WriteHandoffFile(_options.UpdatePlanHandoffFilePath, plan);

        // 2) Updater가 남긴 진행 상태를 확인해 중앙에 전달.
        var progress = ReadProgressHandoff();
        if (progress is not null)
        {
            await ForwardProgressAsync(credential, progress, ct);
        }
    }

    private async Task ForwardProgressAsync(DeviceCredentialRecord credential, UpdateProgressState progress, CancellationToken ct)
    {
        var key = (progress.AttemptId, progress.Status, progress.UpdatedAtUtc);
        if (_lastForwarded == key)
        {
            return; // 이미 전달함.
        }

        try
        {
            if (progress.IsTerminal)
            {
                await _apiClient.ReportUpdateCompleteAsync(credential.DeviceId, credential.Credential, progress.AttemptId, new UpdateAttemptCompleteRequest
                {
                    Status = progress.Status,
                    RollbackReason = progress.RollbackReason,
                    ErrorCode = progress.ErrorCode,
                    ErrorMessageSafe = progress.ErrorMessageSafe,
                    InstalledVersion = progress.InstalledVersion,
                }, ct);
            }
            else
            {
                await _apiClient.ReportUpdateProgressAsync(credential.DeviceId, credential.Credential, progress.AttemptId, new UpdateAttemptProgressRequest
                {
                    Status = progress.Status,
                    ErrorCode = progress.ErrorCode,
                    ErrorMessageSafe = progress.ErrorMessageSafe,
                }, ct);
            }

            _lastForwarded = key;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to forward update progress for attempt {AttemptId}; will retry next tick.", progress.AttemptId);
        }
    }

    private UpdateProgressState? ReadProgressHandoff()
    {
        if (!File.Exists(_options.UpdateProgressHandoffFilePath))
        {
            return null;
        }
        try
        {
            var json = File.ReadAllText(_options.UpdateProgressHandoffFilePath);
            return JsonSerializer.Deserialize<UpdateProgressState>(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read update progress handoff file.");
            return null;
        }
    }

    private static void WriteHandoffFile<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        var json = JsonSerializer.Serialize(value);
        var tmpPath = path + ".tmp";
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, path, overwrite: true);
    }
}
