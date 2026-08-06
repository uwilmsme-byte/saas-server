using System.Text.Json;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Hubone.ControlPlane.Infrastructure.Services;

public sealed class AuditLogService : IAuditLogService
{
    private readonly ControlPlaneDbContext _db;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(ControlPlaneDbContext db, ILogger<AuditLogService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogAsync(
        ActorType actorType,
        string actorId,
        string action,
        string targetType,
        string targetId,
        Guid? tenantId = null,
        Guid? deviceId = null,
        object? metadata = null,
        CancellationToken ct = default)
    {
        var entry = new AuditLog
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            ActorType = actorType,
            ActorId = actorId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            MetadataJson = metadata is null ? null : JsonSerializer.Serialize(metadata),
        };

        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "AuditLog {Action} actor={ActorType}:{ActorId} target={TargetType}:{TargetId} tenant={TenantId} device={DeviceId}",
            action, actorType, actorId, targetType, targetId, tenantId, deviceId);
    }
}
