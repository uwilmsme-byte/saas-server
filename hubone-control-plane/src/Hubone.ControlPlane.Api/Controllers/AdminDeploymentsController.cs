using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

[ApiController]
[Route("api/admin/deployments")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminDeploymentsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminDeploymentsController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpPost]
    public async Task<ActionResult<DeploymentResponse>> Create([FromBody] CreateDeploymentRequest request, CancellationToken ct)
    {
        var release = await _db.SoftwareReleases.FirstOrDefaultAsync(r => r.Id == request.ReleaseId, ct);
        if (release is null)
        {
            return BadRequest(new { message = "Unknown releaseId." });
        }
        if (release.Status != ReleaseStatus.Published)
        {
            return BadRequest(new { message = "Only Published releases can be deployed." });
        }
        if (!Enum.TryParse<DeploymentTargetType>(request.TargetType, ignoreCase: true, out var targetType))
        {
            return BadRequest(new { message = "targetType must be Device, UpdateRing, or Tenant." });
        }

        var targetExists = targetType switch
        {
            DeploymentTargetType.Device => await _db.Devices.AnyAsync(d => d.Id == request.TargetId, ct),
            DeploymentTargetType.UpdateRing => await _db.UpdateRings.AnyAsync(r => r.Id == request.TargetId, ct),
            DeploymentTargetType.Tenant => await _db.Tenants.AnyAsync(t => t.Id == request.TargetId, ct),
            _ => false,
        };
        if (!targetExists)
        {
            return BadRequest(new { message = $"Unknown {targetType} target id." });
        }

        var mode = Enum.TryParse<DeploymentMode>(request.Mode, ignoreCase: true, out var parsedMode) ? parsedMode : DeploymentMode.Manual;

        var deployment = new Deployment
        {
            ReleaseId = request.ReleaseId,
            TargetType = targetType,
            TargetId = request.TargetId,
            RequestedBy = AdminActorId(),
            Mode = mode,
            ScheduledAtUtc = request.ScheduledAtUtc,
            Status = DeploymentStatus.Active,
        };
        _db.Deployments.Add(deployment);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DeploymentCreated, "Deployment", deployment.Id.ToString(), ct: ct);

        return CreatedAtAction(nameof(Get), new { deploymentId = deployment.Id }, await MapAsync(deployment, release.Version, ct));
    }

    [HttpGet]
    public async Task<ActionResult<List<DeploymentResponse>>> List([FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.Deployments.Include(d => d.Release).AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<DeploymentStatus>(status, true, out var st))
        {
            query = query.Where(d => d.Status == st);
        }

        var deployments = await query.OrderByDescending(d => d.RequestedAtUtc).ToListAsync(ct);
        var result = new List<DeploymentResponse>();
        foreach (var d in deployments)
        {
            result.Add(await MapAsync(d, d.Release?.Version, ct));
        }
        return Ok(result);
    }

    [HttpGet("{deploymentId:guid}")]
    public async Task<ActionResult<DeploymentResponse>> Get(Guid deploymentId, CancellationToken ct)
    {
        var deployment = await _db.Deployments.Include(d => d.Release).FirstOrDefaultAsync(d => d.Id == deploymentId, ct);
        return deployment is null ? NotFound() : Ok(await MapAsync(deployment, deployment.Release?.Version, ct));
    }

    [HttpPost("{deploymentId:guid}/pause")]
    public Task<IActionResult> Pause(Guid deploymentId, CancellationToken ct) => SetStatusAsync(deploymentId, DeploymentStatus.Paused, AuditActions.DeploymentPaused, ct);

    [HttpPost("{deploymentId:guid}/resume")]
    public Task<IActionResult> Resume(Guid deploymentId, CancellationToken ct) => SetStatusAsync(deploymentId, DeploymentStatus.Active, AuditActions.DeploymentResumed, ct);

    [HttpPost("{deploymentId:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid deploymentId, CancellationToken ct) => SetStatusAsync(deploymentId, DeploymentStatus.Cancelled, AuditActions.DeploymentCancelled, ct);

    private async Task<IActionResult> SetStatusAsync(Guid deploymentId, DeploymentStatus status, string auditAction, CancellationToken ct)
    {
        var deployment = await _db.Deployments.FirstOrDefaultAsync(d => d.Id == deploymentId, ct);
        if (deployment is null)
        {
            return NotFound();
        }

        deployment.Status = status;
        deployment.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), auditAction, "Deployment", deployment.Id.ToString(), ct: ct);

        return NoContent();
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private async Task<DeploymentResponse> MapAsync(Deployment d, string? releaseVersion, CancellationToken ct)
    {
        var attempts = await _db.DeviceUpdateAttempts.AsNoTracking().Where(a => a.DeploymentId == d.Id).ToListAsync(ct);

        return new DeploymentResponse
        {
            Id = d.Id,
            ReleaseId = d.ReleaseId,
            ReleaseVersion = releaseVersion,
            TargetType = d.TargetType.ToString(),
            TargetId = d.TargetId,
            RequestedBy = d.RequestedBy,
            Mode = d.Mode.ToString(),
            RequestedAtUtc = d.RequestedAtUtc,
            ScheduledAtUtc = d.ScheduledAtUtc,
            Status = d.Status.ToString(),
            SucceededCount = attempts.Count(a => a.Status == UpdateAttemptStatus.Succeeded),
            FailedCount = attempts.Count(a => a.Status == UpdateAttemptStatus.Failed),
            InProgressCount = attempts.Count(a => !a.IsTerminal),
        };
    }
}
