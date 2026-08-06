using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 운영자용 안전한 원격 조치 API. ActionCode는 RemoteActionCode enum 5개뿐이라, 이 컨트롤러의
/// 입력 파싱(Enum.TryParse) 단계에서 이미 "shell.execute" 같은 임의 문자열을 걸러낸다.
/// </summary>
[ApiController]
[Route("api/admin/tenants/{tenantId:guid}/remote-actions")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminRemoteActionsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IRemoteActionService _actions;

    public AdminRemoteActionsController(ControlPlaneDbContext db, IRemoteActionService actions)
    {
        _db = db;
        _actions = actions;
    }

    [HttpPost]
    public async Task<ActionResult<RemoteActionRequestResponse>> Create(Guid tenantId, [FromBody] CreateRemoteActionRequestRequest body, CancellationToken ct)
    {
        if (!Enum.TryParse<RemoteActionCode>(body.ActionCode, out var actionCode))
        {
            // 허용 목록(5개) 밖의 값 — 레코드 자체를 만들지 않는다.
            return BadRequest(new { errorCode = "ACTION_NOT_ALLOWED", allowed = Enum.GetNames<RemoteActionCode>() });
        }

        var deviceOk = await _db.Devices.AnyAsync(d => d.Id == body.DeviceId && d.TenantId == tenantId, ct);
        if (!deviceOk)
        {
            return NotFound(new { errorCode = "DEVICE_NOT_FOUND" });
        }

        var action = await _actions.CreateAsync(new CreateRemoteActionInput(
            tenantId, body.DeviceId, actionCode, AdminActorId(), body.ParametersJson, body.IncidentId), ct);
        return Ok(Map(action));
    }

    [HttpGet]
    public async Task<ActionResult<List<RemoteActionRequestResponse>>> List(Guid tenantId, [FromQuery] Guid? deviceId, CancellationToken ct)
    {
        var actions = await _actions.ListAsync(tenantId, deviceId, ct);
        return Ok(actions.Select(Map).ToList());
    }

    [HttpGet("{actionId:guid}")]
    public async Task<ActionResult<RemoteActionRequestResponse>> Get(Guid tenantId, Guid actionId, CancellationToken ct)
    {
        var action = await _actions.GetAsync(tenantId, actionId, ct);
        return action is null ? NotFound() : Ok(Map(action));
    }

    [HttpPost("{actionId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid tenantId, Guid actionId, CancellationToken ct)
    {
        var action = await _actions.CancelAsync(tenantId, actionId, AdminActorId(), ct);
        return action is null ? NotFound() : NoContent();
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static RemoteActionRequestResponse Map(RemoteActionRequest a) => new()
    {
        Id = a.Id,
        TenantId = a.TenantId,
        DeviceId = a.DeviceId,
        IncidentId = a.IncidentId,
        ActionCode = a.ActionCode.ToString(),
        RequestedByAdminId = a.RequestedByAdminId,
        Status = a.Status.ToString(),
        ParametersJson = a.ParametersJson,
        ResultJson = a.ResultJson,
        RequestedAtUtc = a.RequestedAtUtc,
        ExpiresAtUtc = a.ExpiresAtUtc,
        ClinicDecisionAtUtc = a.ClinicDecisionAtUtc,
        ClinicDecisionBy = a.ClinicDecisionBy,
        CompletedAtUtc = a.CompletedAtUtc,
        FailureCode = a.FailureCode,
    };
}
