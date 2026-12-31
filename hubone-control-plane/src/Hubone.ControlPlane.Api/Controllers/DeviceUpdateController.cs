using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// Local Agent가 조회하는 업데이트 관련 Device API. Device는 자신에게 배정된 plan/attempt만
/// 다룰 수 있다 — 모든 조회는 인증된 device의 claim에서 얻은 id로만 스코프된다.
/// </summary>
[ApiController]
[Route("api/devices")]
[Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
public class DeviceUpdateController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IUpdatePlanService _planService;
    private readonly IArtifactStorage _artifactStorage;
    private readonly ControlPlaneOptions _options;

    public DeviceUpdateController(ControlPlaneDbContext db, IUpdatePlanService planService, IArtifactStorage artifactStorage, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _planService = planService;
        _artifactStorage = artifactStorage;
        _options = options.Value;
    }

    [HttpGet("chart-app-release")]
    public async Task<ActionResult<ChartAppReleaseResponse>> GetChartAppRelease(CancellationToken ct)
    {
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == DeviceId(), ct);
        if (device is null) return Unauthorized();
        var policy = await _db.DeviceUpdatePolicies.FirstOrDefaultAsync(p => p.DeviceId == device.Id, ct);
        if (policy is null) return NoContent();
        var deployments = await _db.Deployments.Include(d => d.Release)
            .Where(d => d.Status == DeploymentStatus.Active && d.Release != null && d.Release.Product == ChartAppReleaseService.Product && d.Release.Status == ReleaseStatus.Published &&
                ((d.TargetType == DeploymentTargetType.Device && d.TargetId == device.Id) ||
                 (d.TargetType == DeploymentTargetType.Tenant && d.TargetId == device.TenantId) ||
                 (d.TargetType == DeploymentTargetType.UpdateRing && d.TargetId == policy.UpdateRingId)))
            .ToListAsync(ct);
        var deployment = deployments
            .OrderBy(d => d.TargetType == DeploymentTargetType.Device ? 0 : d.TargetType == DeploymentTargetType.UpdateRing ? 1 : 2)
            .ThenBy(d => d.Release!.Channel == ReleaseChannel.Beta ? 0 : 1)
            .ThenByDescending(d => d.RequestedAtUtc)
            .FirstOrDefault();
        var release = deployment?.Release;
        if (release?.OriginalManifestBytes is null || release.OriginalSignatureBytes is null) return NoContent();
        var ttl = TimeSpan.FromMinutes(_options.UpdateArtifactUrlTtlMinutes);
        return Ok(new ChartAppReleaseResponse
        {
            Version = release.Version,
            ManifestBase64 = Convert.ToBase64String(release.OriginalManifestBytes),
            SignatureBase64 = Convert.ToBase64String(release.OriginalSignatureBytes),
            ArtifactUrl = _artifactStorage.CreatePresignedDownloadUrl(release.ArtifactUrl, ttl),
            ExpiresAtUtc = DateTime.UtcNow.Add(ttl),
        });
    }

    [HttpGet("update-plan")]
    public async Task<ActionResult<UpdatePlanResponse>> GetUpdatePlan(CancellationToken ct)
    {
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == DeviceId(), ct);
        if (device is null)
        {
            return Unauthorized();
        }

        var plan = await _planService.ResolvePlanAsync(device, ct);
        return Ok(plan);
    }

    [HttpPost("update-attempts/{attemptId:guid}/progress")]
    public async Task<IActionResult> ReportProgress(Guid attemptId, [FromBody] UpdateAttemptProgressRequest request, CancellationToken ct)
    {
        try
        {
            await _planService.RecordProgressAsync(TenantId(), DeviceId(), attemptId, request, ct);
            return NoContent();
        }
        catch (UpdateAttemptNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("update-attempts/{attemptId:guid}/complete")]
    public async Task<IActionResult> ReportComplete(Guid attemptId, [FromBody] UpdateAttemptCompleteRequest request, CancellationToken ct)
    {
        try
        {
            await _planService.RecordCompletionAsync(TenantId(), DeviceId(), attemptId, request, ct);
            return NoContent();
        }
        catch (UpdateAttemptNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("update-attempts/{attemptId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid attemptId, [FromQuery] string? reason, CancellationToken ct)
    {
        try
        {
            await _planService.CancelAttemptAsync(TenantId(), DeviceId(), attemptId, reason, ct);
            return NoContent();
        }
        catch (UpdateAttemptNotFoundException)
        {
            return NotFound();
        }
    }

    private Guid TenantId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.TenantIdClaimType)!);
    private Guid DeviceId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.DeviceIdClaimType)!);
}
