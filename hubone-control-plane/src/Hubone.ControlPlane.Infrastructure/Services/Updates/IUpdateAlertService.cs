using Hubone.ControlPlane.Domain.Updates;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public interface IUpdateAlertService
{
    Task OnAttemptCompletedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default);
    Task OnPreflightFailedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default);
    Task OnBackupFailedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default);
    Task OnDeferredTooLongAsync(Guid tenantId, Guid deviceId, int deferralDays, CancellationToken ct = default);
    Task OnWithdrawnReleaseStillInstalledAsync(Guid tenantId, Guid deviceId, string version, CancellationToken ct = default);
}
