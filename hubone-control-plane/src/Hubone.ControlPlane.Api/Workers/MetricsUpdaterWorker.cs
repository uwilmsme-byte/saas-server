using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Prometheus;

namespace Hubone.ControlPlane.Api.Workers;

/// <summary>
/// 운영 대시보드(AdminController.GetDashboardSummary)와 같은 값들을 Prometheus gauge로도 노출한다 —
/// 사람이 Admin UI를 열어봐야만 아는 게 아니라, Grafana 알림/외부 모니터링이 스크레이프해서
/// 자동으로 감지할 수 있게 하기 위함. gauge 자체(이름/도움말)는 정적 필드라 클래스가 로드되는 즉시
/// 등록되므로, 이 워커가 아직 한 번도 안 돌았어도(Testing 환경 등) /metrics에는 항상 나타난다
/// (값만 0으로 초기화된 상태).
/// </summary>
public sealed class MetricsUpdaterWorker : BackgroundService
{
    private static readonly Gauge TenantsTotal = Metrics.CreateGauge(
        "hubone_tenants_total", "등록된 가입병원(Tenant) 수.");
    private static readonly Gauge DevicesActive = Metrics.CreateGauge(
        "hubone_devices_active", "EnrollmentStatus=Active인 병원 서버(Device) 수.");
    private static readonly Gauge DevicesRevoked = Metrics.CreateGauge(
        "hubone_devices_revoked", "EnrollmentStatus=Revoked인 병원 서버 수.");
    private static readonly Gauge DevicesStale = Metrics.CreateGauge(
        "hubone_devices_stale", "24시간 이상 heartbeat가 없는 활성 병원 서버 수 — 연락 끊김 후보.");
    private static readonly Gauge UsageAlertsUnacknowledged = Metrics.CreateGauge(
        "hubone_usage_alerts_unacknowledged", "미확인 사용량 알림(UsageAlert) 수.");
    private static readonly Gauge UpdateAlertsUnacknowledged = Metrics.CreateGauge(
        "hubone_update_alerts_unacknowledged", "미확인 업데이트 알림(UpdateAlert) 수.");
    private static readonly Gauge SupportAlertsUnacknowledged = Metrics.CreateGauge(
        "hubone_support_alerts_unacknowledged", "미확인 원격 지원 알림(SupportAlert) 수.");
    private static readonly Gauge DiagnosticRequestsPendingApproval = Metrics.CreateGauge(
        "hubone_diagnostic_requests_pending_approval", "병원 승인 대기 중인 진단 요청 수.");
    private static readonly Gauge RemoteActionsPendingApproval = Metrics.CreateGauge(
        "hubone_remote_actions_pending_approval", "병원 승인 대기 중인 원격조치 요청 수.");
    private static readonly Gauge SignupRequestsPendingApproval = Metrics.CreateGauge(
        "hubone_signup_requests_pending_approval", "운영자 검토 대기 중인 가입 신청 수.");

    /// <summary>
    /// 정적 필드 초기화(gauge 등록)를 강제로 트리거한다. 이 워커 자체는 Testing 환경에서 돌지 않지만
    /// (DB 폴링 루프를 굳이 테스트 호스트에서 돌릴 이유가 없다 — BundleCleanupWorker와 같은 이유),
    /// 그렇다고 /metrics에서 이 gauge들 자체가 사라지면 안 되므로 Program.cs가 환경과 무관하게
    /// 이 메서드를 호출해 타입을 로드시킨다.
    /// 주의: 본문에서 실제로 필드를 참조해야 한다 — 이 클래스는 명시적 정적 생성자가 없어
    /// beforefieldinit로 컴파일되므로, 필드를 건드리지 않는 빈 메서드 호출만으로는 초기화가
    /// 보장되지 않는다(실제로 그래서 처음엔 테스트가 깨졌다).
    /// </summary>
    public static void EnsureMetricsRegistered()
    {
        _ = TenantsTotal;
        _ = DevicesActive;
        _ = DevicesRevoked;
        _ = DevicesStale;
        _ = UsageAlertsUnacknowledged;
        _ = UpdateAlertsUnacknowledged;
        _ = SupportAlertsUnacknowledged;
        _ = DiagnosticRequestsPendingApproval;
        _ = RemoteActionsPendingApproval;
        _ = SignupRequestsPendingApproval;
    }

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MetricsUpdaterWorker> _logger;

    public MetricsUpdaterWorker(IServiceScopeFactory scopeFactory, ILogger<MetricsUpdaterWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(30);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Metrics refresh cycle failed; will retry next cycle.");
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

    private async Task RefreshAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var staleThreshold = DateTime.UtcNow.AddHours(-24);

        TenantsTotal.Set(await db.Tenants.CountAsync(ct));
        DevicesActive.Set(await db.Devices.CountAsync(d => d.EnrollmentStatus == EnrollmentStatus.Active, ct));
        DevicesRevoked.Set(await db.Devices.CountAsync(d => d.EnrollmentStatus == EnrollmentStatus.Revoked, ct));
        DevicesStale.Set(await db.Devices.CountAsync(d =>
            d.EnrollmentStatus == EnrollmentStatus.Active &&
            (d.LastSeenAtUtc == null || d.LastSeenAtUtc < staleThreshold), ct));

        UsageAlertsUnacknowledged.Set(await db.UsageAlerts.CountAsync(a => !a.Acknowledged, ct));
        UpdateAlertsUnacknowledged.Set(await db.UpdateAlerts.CountAsync(a => !a.Acknowledged, ct));
        SupportAlertsUnacknowledged.Set(await db.SupportAlerts.CountAsync(a => !a.Acknowledged, ct));

        DiagnosticRequestsPendingApproval.Set(await db.DiagnosticRequests.CountAsync(r =>
            r.Status == DiagnosticRequestStatus.Requested ||
            r.Status == DiagnosticRequestStatus.DeliveredToDevice ||
            r.Status == DiagnosticRequestStatus.AwaitingClinicApproval, ct));
        RemoteActionsPendingApproval.Set(await db.RemoteActionRequests.CountAsync(a =>
            a.Status == RemoteActionStatus.Requested ||
            a.Status == RemoteActionStatus.DeliveredToDevice ||
            a.Status == RemoteActionStatus.AwaitingClinicApproval, ct));
        SignupRequestsPendingApproval.Set(await db.TenantSignupRequests.CountAsync(
            r => r.Status == TenantSignupStatus.Pending, ct));
    }
}
