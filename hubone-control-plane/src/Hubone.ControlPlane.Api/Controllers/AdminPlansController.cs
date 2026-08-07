using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 판매 플랜 마스터(Plan) 관리 — "이 플랜은 월 정액이 얼마인가"를 정의한다.
/// 정액제/종량제/월정액+종량제 하이브리드는 전부 <see cref="PlanBillingType.Standard"/> 하나로 표현한다
/// (MonthlyPriceKrw가 0/null이면 순수 종량제) — 종량 부분의 실제 계산은 UsagePlanAllowance(포함 수량)+
/// RateCard(초과분 단가, <see cref="AdminRateCardsController"/>)가 담당하고, 여기서는 그 위에 얹는
/// "월 정액료"만 관리한다. TimeLimitedDemo는 DemoDurationDays로 만료 기간을 정의한다.
/// </summary>
[ApiController]
[Route("api/admin/plans")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminPlansController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminPlansController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpGet]
    public async Task<ActionResult<List<PlanResponse>>> List([FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.Plans.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PlanStatus>(status, true, out var parsed))
        {
            query = query.Where(p => p.Status == parsed);
        }
        var plans = await query.OrderBy(p => p.SortOrder).ThenBy(p => p.PlanCode).ToListAsync(ct);
        return Ok(plans.Select(Map).ToList());
    }

    [HttpGet("{planCode}")]
    public async Task<ActionResult<PlanResponse>> Get(string planCode, CancellationToken ct)
    {
        var plan = await _db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.PlanCode == planCode, ct);
        return plan is null ? NotFound() : Ok(Map(plan));
    }

    /// <summary>항상 Draft로 만들어진다 — Active로 올리려면 별도로 /activate를 호출해야 한다(실수 방지, Rate Card와 동일한 패턴).</summary>
    [HttpPost]
    public async Task<ActionResult<PlanResponse>> Create([FromBody] CreatePlanRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.PlanCode) || string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return BadRequest("PlanCode, DisplayName은 필수입니다.");
        }
        if (await _db.Plans.AnyAsync(p => p.PlanCode == request.PlanCode, ct))
        {
            return Conflict($"PlanCode '{request.PlanCode}'는 이미 존재합니다.");
        }

        var billingType = PlanBillingType.Standard;
        if (!string.IsNullOrWhiteSpace(request.BillingType) &&
            !Enum.TryParse(request.BillingType, true, out billingType))
        {
            return BadRequest($"알 수 없는 BillingType: {request.BillingType}");
        }

        var validationError = ValidateBillingFields(billingType, request.MonthlyPriceKrw, request.DemoDurationDays);
        if (validationError is not null)
        {
            return BadRequest(validationError);
        }

        var plan = new Plan
        {
            PlanCode = request.PlanCode.Trim(),
            DisplayName = request.DisplayName.Trim(),
            BillingType = billingType,
            MonthlyPriceKrw = request.MonthlyPriceKrw,
            DemoDurationDays = request.DemoDurationDays,
            Description = request.Description,
            SortOrder = request.SortOrder,
        };
        _db.Plans.Add(plan);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.PlanCreated, "Plan", plan.Id.ToString(), ct: ct);

        return CreatedAtAction(nameof(Get), new { planCode = plan.PlanCode }, Map(plan));
    }

    [HttpPut("{planCode}")]
    public async Task<ActionResult<PlanResponse>> Update(string planCode, [FromBody] UpdatePlanRequest request, CancellationToken ct)
    {
        var plan = await _db.Plans.FirstOrDefaultAsync(p => p.PlanCode == planCode, ct);
        if (plan is null) return NotFound();
        if (string.IsNullOrWhiteSpace(request.DisplayName)) return BadRequest("DisplayName은 필수입니다.");

        var validationError = ValidateBillingFields(plan.BillingType, request.MonthlyPriceKrw, request.DemoDurationDays);
        if (validationError is not null) return BadRequest(validationError);

        plan.DisplayName = request.DisplayName.Trim();
        plan.MonthlyPriceKrw = request.MonthlyPriceKrw;
        plan.DemoDurationDays = request.DemoDurationDays;
        plan.Description = request.Description;
        plan.SortOrder = request.SortOrder;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.PlanUpdated, "Plan", plan.Id.ToString(), ct: ct);
        return Ok(Map(plan));
    }

    /// <summary>Draft -> Active. 가입 포털/구독 배정 화면에 노출되기 시작한다.</summary>
    [HttpPost("{planCode}/activate")]
    public async Task<ActionResult<PlanResponse>> Activate(string planCode, CancellationToken ct)
    {
        var plan = await _db.Plans.FirstOrDefaultAsync(p => p.PlanCode == planCode, ct);
        if (plan is null) return NotFound();
        if (plan.Status == PlanStatus.Retired) return Conflict("이미 은퇴된 플랜은 다시 활성화할 수 없습니다. 새 플랜을 만드세요.");

        plan.Status = PlanStatus.Active;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.PlanActivated, "Plan", plan.Id.ToString(), ct: ct);
        return Ok(Map(plan));
    }

    /// <summary>더 이상 새로 배정할 수 없게 한다 — 이미 이 플랜을 쓰고 있는 기존 구독에는 영향 없다.</summary>
    [HttpPost("{planCode}/retire")]
    public async Task<ActionResult<PlanResponse>> Retire(string planCode, CancellationToken ct)
    {
        var plan = await _db.Plans.FirstOrDefaultAsync(p => p.PlanCode == planCode, ct);
        if (plan is null) return NotFound();

        plan.Status = PlanStatus.Retired;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.PlanRetired, "Plan", plan.Id.ToString(), ct: ct);
        return Ok(Map(plan));
    }

    private static string? ValidateBillingFields(PlanBillingType billingType, decimal? monthlyPriceKrw, int? demoDurationDays)
    {
        if (monthlyPriceKrw is < 0) return "MonthlyPriceKrw는 음수일 수 없습니다.";
        if (demoDurationDays is <= 0) return "DemoDurationDays는 1 이상이어야 합니다.";

        if (billingType == PlanBillingType.TimeLimitedDemo && demoDurationDays is null)
        {
            return "TimeLimitedDemo 플랜은 DemoDurationDays가 필요합니다.";
        }
        if (billingType == PlanBillingType.Standard && demoDurationDays is not null)
        {
            return "DemoDurationDays는 TimeLimitedDemo 플랜에만 설정할 수 있습니다.";
        }
        return null;
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static PlanResponse Map(Plan p) => new()
    {
        Id = p.Id,
        PlanCode = p.PlanCode,
        DisplayName = p.DisplayName,
        BillingType = p.BillingType.ToString(),
        MonthlyPriceKrw = p.MonthlyPriceKrw,
        DemoDurationDays = p.DemoDurationDays,
        Status = p.Status.ToString(),
        Description = p.Description,
        SortOrder = p.SortOrder,
        CreatedAtUtc = p.CreatedAtUtc,
        UpdatedAtUtc = p.UpdatedAtUtc,
    };
}
