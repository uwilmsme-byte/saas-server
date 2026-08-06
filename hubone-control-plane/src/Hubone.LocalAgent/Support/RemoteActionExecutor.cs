using System.Diagnostics;
using System.Text.Json;
using Hubone.LocalAgent.Diagnostics;
using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Support;

public sealed record RemoteActionExecutionResult(bool Succeeded, string? ResultJson, string? FailureCode);

/// <summary>
/// 5개 허용 RemoteActionCode만 switch로 직접 매핑한다. 파라미터를 그대로 shell에 넘기는 코드는
/// 어디에도 없다 — systemctl 호출은 항상 고정된 ArgumentList([restart, 정해진 unit 이름])만 사용한다.
/// </summary>
public sealed class RemoteActionExecutor
{
    private readonly LocalAgentOptions _options;
    private readonly SystemStatusCollector _statusCollector;
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly ILogger<RemoteActionExecutor> _logger;

    public RemoteActionExecutor(
        LocalAgentOptions options, SystemStatusCollector statusCollector, ControlPlaneApiClient apiClient,
        DeviceCredentialStore credentialStore, ILogger<RemoteActionExecutor> logger)
    {
        _options = options;
        _statusCollector = statusCollector;
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _logger = logger;
    }

    public async Task<RemoteActionExecutionResult> ExecuteAsync(string actionCode, string? parametersJson, CancellationToken ct)
    {
        _ = parametersJson; // 현재 5개 action 모두 파라미터 없이 동작한다 — 향후 action별 구조화 파라미터를 여기서 읽는다.

        return actionCode switch
        {
            "ServiceStatusRefresh" => await RefreshServiceStatusAsync(ct),
            "HuboneServiceRestart" => await RestartUnitAsync(_options.HuboneServiceUnitName, ct),
            "HuboneLocalAgentRestart" => await RestartSelfAsync(ct),
            "HuboneUpdaterRetryHealthCheck" => await RestartUnitAsync(_options.UpdaterServiceUnitName, ct),
            "UpdatePlanCheck" => await CheckUpdatePlanNowAsync(ct),
            // AdminRemoteActionsController가 이미 RemoteActionCode enum으로만 요청을 받으므로 이 분기는 이론상 도달하지 않는다.
            _ => new RemoteActionExecutionResult(false, null, "UNSUPPORTED_ACTION"),
        };
    }

    private async Task<RemoteActionExecutionResult> RefreshServiceStatusAsync(CancellationToken ct)
    {
        var status = await _statusCollector.CollectAsync(ct);
        return new RemoteActionExecutionResult(true, JsonSerializer.Serialize(status), null);
    }

    private async Task<RemoteActionExecutionResult> RestartUnitAsync(string unitName, CancellationToken ct)
    {
        try
        {
            await RunSystemctlAsync(new[] { "restart", unitName }, ct);
            await Task.Delay(TimeSpan.FromSeconds(2), ct); // 재시작 직후 상태 확인 전 짧은 유예.
            var (exitCode, stdout) = await RunSystemctlAsync(new[] { "is-active", unitName }, ct, allowNonZeroExit: true);
            var isActive = exitCode == 0 && stdout.Trim() == "active";
            return new RemoteActionExecutionResult(isActive, JsonSerializer.Serialize(new { unitName, status = stdout.Trim() }),
                isActive ? null : "SERVICE_NOT_ACTIVE_AFTER_RESTART");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restart unit {UnitName}.", unitName);
            return new RemoteActionExecutionResult(false, null, "RESTART_FAILED");
        }
    }

    private async Task<RemoteActionExecutionResult> RestartSelfAsync(CancellationToken ct)
    {
        // 자기 자신을 재시작하는 명령이라, 재시작이 실제로 실행되면 프로세스가 곧 죽는다 —
        // 그래서 결과를 낙관적으로(요청 자체는 접수됨) 보고한 뒤 systemctl restart를 발화한다.
        // (참고: RemoteActionRequest.Status는 이 결과 보고로 Completed가 되고, 프로세스는 뒤이어 재시작된다.)
        try
        {
            _ = RunSystemctlAsync(new[] { "restart", _options.LocalAgentServiceUnitName }, CancellationToken.None);
            return await Task.FromResult(new RemoteActionExecutionResult(true,
                JsonSerializer.Serialize(new { unitName = _options.LocalAgentServiceUnitName, note = "restart triggered; process will exit shortly" }), null));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to trigger Local Agent self-restart.");
            return new RemoteActionExecutionResult(false, null, "RESTART_FAILED");
        }
    }

    private async Task<RemoteActionExecutionResult> CheckUpdatePlanNowAsync(CancellationToken ct)
    {
        var credential = _credentialStore.Load();
        if (credential is null)
        {
            return new RemoteActionExecutionResult(false, null, "NOT_ENROLLED");
        }

        try
        {
            var plan = await _apiClient.GetUpdatePlanAsync(credential.DeviceId, credential.Credential, ct);
            return new RemoteActionExecutionResult(true,
                JsonSerializer.Serialize(new { plan.HasPlan, plan.TargetVersion, plan.NoPlanReason }), null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "UpdatePlanCheck remote action failed.");
            return new RemoteActionExecutionResult(false, null, "UPDATE_PLAN_CHECK_FAILED");
        }
    }

    private async Task<(int ExitCode, string StdOut)> RunSystemctlAsync(string[] args, CancellationToken ct, bool allowNonZeroExit = false)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "systemctl",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.Start();
        var stdout = await process.StandardOutput.ReadToEndAsync(ct);
        var stderr = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0 && !allowNonZeroExit)
        {
            _logger.LogError("systemctl {Args} failed with exit code {ExitCode}: {StdErr}", string.Join(' ', args), process.ExitCode, stderr);
            throw new InvalidOperationException($"systemctl {string.Join(' ', args)} failed with exit code {process.ExitCode}: {stderr}");
        }

        return (process.ExitCode, stdout);
    }
}
