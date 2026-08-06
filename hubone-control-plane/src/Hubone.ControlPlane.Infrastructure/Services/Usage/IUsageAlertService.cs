using Hubone.ControlPlane.Domain.Usage;
using Hubone.Shared.Usage;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public interface IUsageAlertService
{
    /// <summary>50/80/100% 등 임계치 도달 여부를 확인하고, 아직 발송하지 않은 임계치만 새 알림을 만든다(중복 방지).</summary>
    Task CheckThresholdsAsync(Guid tenantId, UsageMonthlySummary summary, UsagePolicySnapshot policy, CancellationToken ct = default);

    Task RaiseOfflineEmergencyAllowanceExceededAsync(Guid tenantId, Guid? deviceId, string serviceCode, CancellationToken ct = default);

    Task CheckQueueSyncStaleAsync(Guid tenantId, Guid deviceId, DateTime? lastSyncSuccessAtUtc, TimeSpan staleThreshold, CancellationToken ct = default);
}
