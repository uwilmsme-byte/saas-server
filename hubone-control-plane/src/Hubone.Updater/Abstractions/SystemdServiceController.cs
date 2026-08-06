using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

/// <summary>
/// systemctl 실질 구현. 이 클래스가 실행하는 명령은 정확히 4가지뿐이다:
/// stop/start/is-active/show —NRestarts. 그 외 임의 명령을 조합할 방법이 없다.
/// </summary>
public sealed class SystemdServiceController : ISystemdServiceController
{
    private readonly ILogger<SystemdServiceController> _logger;

    public SystemdServiceController(ILogger<SystemdServiceController> logger) => _logger = logger;

    public async Task<bool> StopGracefullyAsync(string unitName, TimeSpan timeout, CancellationToken ct = default)
    {
        await RunSystemctlAsync(new[] { "stop", unitName }, ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            while (await IsActiveAsync(unitName, cts.Token))
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);
            }
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("hubone.service did not stop within {TimeoutSeconds}s.", timeout.TotalSeconds);
            return false;
        }
    }

    public Task StartAsync(string unitName, CancellationToken ct = default)
        => RunSystemctlAsync(new[] { "start", unitName }, ct);

    public async Task<bool> IsActiveAsync(string unitName, CancellationToken ct = default)
    {
        var (exitCode, stdout) = await RunSystemctlAsync(new[] { "is-active", unitName }, ct, allowNonZeroExit: true);
        return exitCode == 0 && stdout.Trim() == "active";
    }

    public async Task<int> GetRecentRestartCountAsync(string unitName, CancellationToken ct = default)
    {
        var (exitCode, stdout) = await RunSystemctlAsync(new[] { "show", unitName, "--property=NRestarts", "--value" }, ct, allowNonZeroExit: true);
        if (exitCode == 0 && int.TryParse(stdout.Trim(), out var count))
        {
            return count;
        }
        return 0;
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
        }

        return (process.ExitCode, stdout);
    }
}
