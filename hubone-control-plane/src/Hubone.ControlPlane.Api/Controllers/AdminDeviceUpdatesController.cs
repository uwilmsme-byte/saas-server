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

/// <summary>
/// 장비별 업데이트 정책/이력/즉시 명령. install-now/check-now도 중앙이 장비에 직접 접속하지 않는다 —
/// 명령을 저장해 두면 장비가 다음 polling(update-plan 조회) 때 가져간다.
/// </summary>
[ApiController]
[Route("api/admin/devices/{deviceId:guid}")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminDeviceUpdatesController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminDeviceUpdatesController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpGet("update-policy")]
    public async Task<ActionResult<DeviceUpdatePolicyResponse>> GetPolicy(Guid deviceId, CancellationToken ct)
    {
        var policy = await _db.DeviceUpdatePolicies.Include(p => p.UpdateRing)
            .FirstOrDefaultAsync(p => p.DeviceId == deviceId, ct);
        return policy is null ? NotFound() : Ok(MapPolicy(policy));
    }

    [HttpPut("update-policy")]
    public async Task<ActionResult<DeviceUpdatePolicyResponse>> PutPolicy(Guid deviceId, [FromBody] UpdateDeviceUpdatePolicyRequest request, CancellationToken ct)
    {
        var deviceExists = await _db.Devices.AnyAsync(d => d.Id == deviceId, ct);
        if (!deviceExists)
        {
            return NotFound();
        }
        var ringExists = await _db.UpdateRings.AnyAsync(r => r.Id == request.UpdateRingId, ct);
        if (!ringExists)
        {
            return BadRequest(new { message = "Unknown updateRingId." });
        }

        var policy = await _db.DeviceUpdatePolicies.FirstOrDefaultAsync(p => p.DeviceId == deviceId, ct);
        var before = policy is null ? null : new { policy.UpdateRingId, policy.AutoUpdateEnabled, policy.RequireManualApproval };

        if (policy is null)
        {
            policy = new DeviceUpdatePolicy { DeviceId = deviceId };
            _db.DeviceUpdatePolicies.Add(policy);
        }

        policy.UpdateRingId = request.UpdateRingId;
        policy.AutoUpdateEnabled = request.AutoUpdateEnabled;
        policy.MaintenanceWindowStartLocalTime = request.MaintenanceWindowStartLocalTime;
        policy.MaintenanceWindowEndLocalTime = request.MaintenanceWindowEndLocalTime;
        if (request.AllowedDaysOfWeek is { Length: > 0 })
        {
            policy.AllowedDaysOfWeekCsv = string.Join(',', request.AllowedDaysOfWeek);
        }
        policy.RequireManualApproval = request.RequireManualApproval;
        policy.MaxDeferralDays = request.MaxDeferralDays;
        policy.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _db.Entry(policy).Reference(p => p.UpdateRing).LoadAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DeviceUpdatePolicyChanged, "DeviceUpdatePolicy", deviceId.ToString(),
            deviceId: deviceId, metadata: new { before, after = new { policy.UpdateRingId, policy.AutoUpdateEnabled, policy.RequireManualApproval } }, ct: ct);

        return Ok(MapPolicy(policy));
    }

    [HttpGet("update-history")]
    public async Task<ActionResult<List<DeviceUpdateAttemptResponse>>> GetHistory(Guid deviceId, [FromQuery] int limit, CancellationToken ct)
    {
        var effectiveLimit = Math.Clamp(limit == 0 ? 50 : limit, 1, 500);
        var attempts = await _db.DeviceUpdateAttempts.AsNoTracking()
            .Where(a => a.DeviceId == deviceId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(effectiveLimit)
            .ToListAsync(ct);

        return Ok(attempts.Select(MapAttempt).ToList());
    }

    [HttpPost("updates/check-now")]
    public Task<ActionResult<IssueDeviceUpdateCommandResponse>> CheckNow(Guid deviceId, CancellationToken ct)
        => IssueCommandAsync(deviceId, DeviceUpdateCommandType.CheckNow, ct);

    [HttpPost("updates/install-now")]
    public Task<ActionResult<IssueDeviceUpdateCommandResponse>> InstallNow(Guid deviceId, CancellationToken ct)
        => IssueCommandAsync(deviceId, DeviceUpdateCommandType.InstallNow, ct);

    private async Task<ActionResult<IssueDeviceUpdateCommandResponse>> IssueCommandAsync(Guid deviceId, DeviceUpdateCommandType type, CancellationToken ct)
    {
        var deviceExists = await _db.Devices.AnyAsync(d => d.Id == deviceId, ct);
        if (!deviceExists)
        {
            return NotFound();
        }

        // device가 offline이어도 실패로 처리하지 않는다 — 명령을 Pending으로 저장하고 다음 polling을 기다린다.
        var command = new DeviceUpdateCommand
        {
            DeviceId = deviceId,
            CommandType = type,
            Status = DeviceUpdateCommandStatus.Pending,
            RequestedBy = AdminActorId(),
        };
        _db.DeviceUpdateCommands.Add(command);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DeviceUpdateCommandIssued, "DeviceUpdateCommand", command.Id.ToString(),
            deviceId: deviceId, metadata: new { commandType = type.ToString() }, ct: ct);

        return Ok(new IssueDeviceUpdateCommandResponse { CommandId = command.Id, Status = command.Status.ToString() });
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static DeviceUpdatePolicyResponse MapPolicy(DeviceUpdatePolicy p) => new()
    {
        DeviceId = p.DeviceId,
        UpdateRingId = p.UpdateRingId,
        UpdateRingName = p.UpdateRing?.Name,
        AutoUpdateEnabled = p.AutoUpdateEnabled,
        MaintenanceWindowStartLocalTime = p.MaintenanceWindowStartLocalTime,
        MaintenanceWindowEndLocalTime = p.MaintenanceWindowEndLocalTime,
        AllowedDaysOfWeek = p.AllowedDaysOfWeekCsv.Split(',', StringSplitOptions.RemoveEmptyEntries),
        RequireManualApproval = p.RequireManualApproval,
        MaxDeferralDays = p.MaxDeferralDays,
    };

    private static DeviceUpdateAttemptResponse MapAttempt(DeviceUpdateAttempt a) => new()
    {
        Id = a.Id,
        DeploymentId = a.DeploymentId,
        FromVersion = a.FromVersion,
        TargetVersion = a.TargetVersion,
        Status = a.Status.ToString(),
        StartedAtUtc = a.StartedAtUtc,
        CompletedAtUtc = a.CompletedAtUtc,
        RollbackReason = a.RollbackReason,
        ErrorCode = a.ErrorCode,
        ErrorMessageSafe = a.ErrorMessageSafe,
        CreatedAtUtc = a.CreatedAtUtc,
    };
}
