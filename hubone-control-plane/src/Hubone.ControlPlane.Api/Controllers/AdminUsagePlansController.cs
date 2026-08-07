using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 플랜(구독 등급) 단위 서비스별 기본 포함량/한도 관리. 개별 병원의 예외는 여기가 아니라
/// `AdminUsageController`(`api/admin/tenants/{tenantId}/usage/policies/*`)가 담당한다 — 이 API는
/// "플랜 자체"의 기본값을 바꾼다. 별도 Plan 마스터 테이블은 없다 — `PlanCode` 문자열 하나로
/// `UsagePlanAllowance` 행들을 묶는 것 자체가 "플랜 정의"다(`Subscription.PlanCode`도 같은 문자열 참조).
/// </summary>
[ApiController]
[Route("api/admin/usage-plans")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminUsagePlansController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminUsagePlansController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    /// <summary>지금 쓰이고 있는 plan code 목록(구독 또는 이미 정의된 allowance에 등장하는 값) — UI 드롭다운용.</summary>
    [HttpGet("codes")]
    public async Task<ActionResult<List<string>>> ListPlanCodes(CancellationToken ct)
    {
        var fromAllowances = await _db.UsagePlanAllowances.Select(p => p.PlanCode).Distinct().ToListAsync(ct);
        var fromSubscriptions = await _db.Subscriptions.Select(s => s.PlanCode).Distinct().ToListAsync(ct);
        var codes = fromAllowances.Union(fromSubscriptions).OrderBy(c => c).ToList();
        return Ok(codes);
    }

    [HttpGet("{planCode}")]
    public async Task<ActionResult<List<UsagePlanAllowanceResponse>>> GetPlan(string planCode, CancellationToken ct)
    {
        var allowances = await _db.UsagePlanAllowances.AsNoTracking()
            .Where(p => p.PlanCode == planCode)
            .OrderBy(p => p.ServiceCode)
            .ToListAsync(ct);
        return Ok(allowances.Select(Map).ToList());
    }

    [HttpPut("{planCode}/{serviceCode}")]
    public async Task<ActionResult<UsagePlanAllowanceResponse>> Upsert(
        string planCode, string serviceCode, [FromBody] UpsertUsagePlanAllowanceRequest request, CancellationToken ct)
    {
        if (!await _db.UsageServiceCatalogs.AnyAsync(c => c.ServiceCode == serviceCode, ct))
        {
            return BadRequest(new { errorCode = "UNKNOWN_SERVICE_CODE" });
        }
        if (request.HardLimitQuantity is { } hl && hl < request.IncludedQuantity)
        {
            return BadRequest(new { errorCode = "HARD_LIMIT_BELOW_INCLUDED" });
        }

        var entity = await _db.UsagePlanAllowances.FirstOrDefaultAsync(p => p.PlanCode == planCode && p.ServiceCode == serviceCode, ct);
        object before = entity is null
            ? new { existed = false }
            : new { existed = true, entity.IncludedQuantity, entity.HardLimitQuantity, entity.OverageAllowed, entity.OfflineEmergencyAllowance };

        if (entity is null)
        {
            entity = new UsagePlanAllowance { PlanCode = planCode, ServiceCode = serviceCode };
            _db.UsagePlanAllowances.Add(entity);
        }

        entity.IncludedQuantity = request.IncludedQuantity;
        entity.HardLimitQuantity = request.HardLimitQuantity;
        entity.OverageAllowed = request.OverageAllowed;
        entity.OfflineEmergencyAllowance = request.OfflineEmergencyAllowance;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsagePlanAllowanceChanged,
            "UsagePlanAllowance", $"{planCode}/{serviceCode}",
            metadata: new { planCode, serviceCode, before, after = request }, ct: ct);

        return Ok(Map(entity));
    }

    [HttpDelete("{planCode}/{serviceCode}")]
    public async Task<IActionResult> Delete(string planCode, string serviceCode, CancellationToken ct)
    {
        var entity = await _db.UsagePlanAllowances.FirstOrDefaultAsync(p => p.PlanCode == planCode && p.ServiceCode == serviceCode, ct);
        if (entity is null)
        {
            return NoContent();
        }
        _db.UsagePlanAllowances.Remove(entity);
        await _db.SaveChangesAsync(ct);

        // 삭제 후에는 포함량 0 · 한도 없음 · 초과사용 불가로 떨어진다(UsagePolicyResolver의 안전한 기본값) —
        // 요청 내역 자체는 되돌릴 수 없으니 이 사실을 감사 로그에 명시해둔다.
        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsagePlanAllowanceDeleted,
            "UsagePlanAllowance", $"{planCode}/{serviceCode}",
            metadata: new { planCode, serviceCode, note = "이후 이 플랜의 해당 서비스는 포함량 0으로 취급됨" }, ct: ct);

        return NoContent();
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static UsagePlanAllowanceResponse Map(UsagePlanAllowance p) => new()
    {
        Id = p.Id,
        PlanCode = p.PlanCode,
        ServiceCode = p.ServiceCode,
        IncludedQuantity = p.IncludedQuantity,
        HardLimitQuantity = p.HardLimitQuantity,
        OverageAllowed = p.OverageAllowed,
        OfflineEmergencyAllowance = p.OfflineEmergencyAllowance,
    };
}
