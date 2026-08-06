using Hubone.ControlPlane.Domain;

namespace Hubone.ControlPlane.Infrastructure.Services;

public interface IAuditLogService
{
    Task LogAsync(
        ActorType actorType,
        string actorId,
        string action,
        string targetType,
        string targetId,
        Guid? tenantId = null,
        Guid? deviceId = null,
        object? metadata = null,
        CancellationToken ct = default);
}
