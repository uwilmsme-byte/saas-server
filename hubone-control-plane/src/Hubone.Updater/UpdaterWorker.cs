using System.Text.Json;
using Hubone.Shared.Dto;
using Hubone.Updater.Options;
using Hubone.Updater.Orchestration;

namespace Hubone.Updater;

/// <summary>
/// Local Agent가 공유 디렉터리에 남긴 update-plan.json을 주기적으로 확인해 UpdateOrchestrator에
/// 전달한다. 중앙 API와는 전혀 직접 통신하지 않는다(HTTP 클라이언트도, device credential도 없음) —
/// 그 책임은 Local Agent에만 있다.
/// </summary>
public sealed class UpdaterWorker : BackgroundService
{
    private readonly UpdaterOptions _options;
    private readonly UpdateOrchestrator _orchestrator;
    private readonly ILogger<UpdaterWorker> _logger;

    public UpdaterWorker(UpdaterOptions options, UpdateOrchestrator orchestrator, ILogger<UpdaterWorker> logger)
    {
        _options = options;
        _orchestrator = orchestrator;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("HUBONE Updater starting.");

        try
        {
            await _orchestrator.RecoverIfNeededAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Recovery-on-startup check failed.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var plan = ReadPlanHandoff();
                if (plan is not null)
                {
                    await _orchestrator.ProcessAsync(plan, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Updater tick failed; will retry on next poll.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_options.PollIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private UpdatePlanResponse? ReadPlanHandoff()
    {
        if (!File.Exists(_options.PlanHandoffFilePath))
        {
            return null;
        }
        try
        {
            var json = File.ReadAllText(_options.PlanHandoffFilePath);
            return JsonSerializer.Deserialize<UpdatePlanResponse>(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read update-plan handoff file at {Path}.", _options.PlanHandoffFilePath);
            return null;
        }
    }
}
