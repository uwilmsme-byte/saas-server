using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Workers;

/// <summary>
/// 4단계 주기 작업: (1) 보존기간이 지난 진단 번들 정리, (2) 만료된 진단/원격조치 요청을 Expired로 전이,
/// (3) 24시간 넘게 병원 승인 대기 중인 요청에 알림을 낸다. BackgroundService는 싱글턴이므로 매 주기마다
/// scope를 새로 만들어 scoped 서비스(DbContext 등)를 사용한다.
/// </summary>
public sealed class BundleCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ControlPlaneOptions _options;
    private readonly ILogger<BundleCleanupWorker> _logger;

    public BundleCleanupWorker(IServiceScopeFactory scopeFactory, IOptions<ControlPlaneOptions> options, ILogger<BundleCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, _options.BundleCleanupIntervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Bundle cleanup cycle failed unexpectedly.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var cleanup = scope.ServiceProvider.GetRequiredService<IBundleCleanupService>();
        var diagnosticRequests = scope.ServiceProvider.GetRequiredService<IDiagnosticRequestService>();
        var remoteActions = scope.ServiceProvider.GetRequiredService<IRemoteActionService>();
        var alerts = scope.ServiceProvider.GetRequiredService<ISupportAlertService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var (considered, deleted, failed) = await cleanup.CleanupExpiredBundlesAsync(ct);
        if (considered > 0)
        {
            _logger.LogInformation("Bundle cleanup: considered={Considered} deleted={Deleted} failed={Failed}", considered, deleted, failed);
        }

        await diagnosticRequests.ExpireStaleAsync(ct);
        await remoteActions.ExpireStaleAsync(ct);

        var pendingThreshold = DateTime.UtcNow.AddHours(-_options.SupportApprovalPendingAlertHours);

        var pendingDiagnostics = await db.DiagnosticRequests
            .Where(r => r.Status == DiagnosticRequestStatus.AwaitingClinicApproval && r.RequestedAtUtc < pendingThreshold)
            .ToListAsync(ct);
        foreach (var r in pendingDiagnostics)
        {
            await alerts.OnApprovalPendingTooLongAsync(r, ct);
        }

        var pendingActions = await db.RemoteActionRequests
            .Where(a => a.Status == RemoteActionStatus.AwaitingClinicApproval && a.RequestedAtUtc < pendingThreshold)
            .ToListAsync(ct);
        foreach (var a in pendingActions)
        {
            await alerts.OnApprovalPendingTooLongAsync(a, ct);
        }
    }
}
