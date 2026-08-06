using Hubone.ControlPlane.Domain;
using Hubone.Shared.Dto;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public interface IUpdatePlanService
{
    Task<UpdatePlanResponse> ResolvePlanAsync(Device device, CancellationToken ct = default);
    Task RecordProgressAsync(Guid tenantId, Guid deviceId, Guid attemptId, UpdateAttemptProgressRequest request, CancellationToken ct = default);
    Task RecordCompletionAsync(Guid tenantId, Guid deviceId, Guid attemptId, UpdateAttemptCompleteRequest request, CancellationToken ct = default);
    Task CancelAttemptAsync(Guid tenantId, Guid deviceId, Guid attemptId, string? reason, CancellationToken ct = default);
}

public sealed class UpdateAttemptNotFoundException : Exception
{
    public UpdateAttemptNotFoundException(Guid attemptId) : base($"Update attempt {attemptId} not found for this device.")
    {
    }
}
