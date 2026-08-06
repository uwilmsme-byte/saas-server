using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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

    public DeviceUpdateController(ControlPlaneDbContext db, IUpdatePlanService planService)
    {
        _db = db;
        _planService = planService;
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
