using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.Shared.Entitlements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// "무엇을 과금 대상으로 계량할 것인가"를 정의하는 서비스 카탈로그 관리 API. `UsageServiceCatalog`는
/// enum이 아니라 DB 테이블이라 이 API로 새 서비스를 추가하면 코드 배포 없이 바로 계량/한도 판단에
/// 반영된다(캐시 없음 — `UsagePolicyResolver`가 매 요청마다 DB를 직접 읽는다).
/// ServiceCode는 UsageEvent/UsagePlanAllowance/RateCardItem 등에서 자연키로 계속 참조되므로
/// 삭제는 지원하지 않는다 — 그만 쓰게 하려면 `DefaultEnabled=false`로 끈다.
/// </summary>
[ApiController]
[Route("api/admin/usage-catalog")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminUsageCatalogController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminUsageCatalogController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpGet]
    public async Task<ActionResult<List<UsageCatalogEntryResponse>>> List(CancellationToken ct)
    {
        var entries = await _db.UsageServiceCatalogs.AsNoTracking().OrderBy(c => c.ServiceCode).ToListAsync(ct);
        return Ok(entries.Select(Map).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<UsageCatalogEntryResponse>> Create([FromBody] CreateUsageCatalogEntryRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ServiceCode) || string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrWhiteSpace(request.Unit))
        {
            return BadRequest(new { errorCode = "MISSING_REQUIRED_FIELD" });
        }
        if (request.RequiredFeatureCode is not null && !FeatureCodes.All.Contains(request.RequiredFeatureCode))
        {
            return BadRequest(new { errorCode = "UNKNOWN_FEATURE_CODE", known = FeatureCodes.All });
        }
        if (await _db.UsageServiceCatalogs.AnyAsync(c => c.ServiceCode == request.ServiceCode, ct))
        {
            return Conflict(new { errorCode = "SERVICE_CODE_ALREADY_EXISTS" });
        }

        var entry = new UsageServiceCatalog
        {
            ServiceCode = request.ServiceCode.Trim(),
            DisplayName = request.DisplayName.Trim(),
            Unit = request.Unit.Trim(),
            IsMetered = request.IsMetered,
            DefaultEnabled = request.DefaultEnabled,
            SupportsOfflineAllowance = request.SupportsOfflineAllowance,
            RequiredFeatureCode = request.RequiredFeatureCode,
        };
        _db.UsageServiceCatalogs.Add(entry);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsageCatalogEntryCreated,
            "UsageServiceCatalog", entry.ServiceCode, metadata: new { entry.DisplayName, entry.Unit }, ct: ct);

        return CreatedAtAction(nameof(List), Map(entry));
    }

    [HttpPut("{serviceCode}")]
    public async Task<ActionResult<UsageCatalogEntryResponse>> Update(string serviceCode, [FromBody] UpdateUsageCatalogEntryRequest request, CancellationToken ct)
    {
        var entry = await _db.UsageServiceCatalogs.FirstOrDefaultAsync(c => c.ServiceCode == serviceCode, ct);
        if (entry is null)
        {
            return NotFound();
        }
        if (request.RequiredFeatureCode is not null && !FeatureCodes.All.Contains(request.RequiredFeatureCode))
        {
            return BadRequest(new { errorCode = "UNKNOWN_FEATURE_CODE", known = FeatureCodes.All });
        }

        var before = new { entry.DisplayName, entry.Unit, entry.IsMetered, entry.DefaultEnabled, entry.SupportsOfflineAllowance, entry.RequiredFeatureCode };

        entry.DisplayName = request.DisplayName.Trim();
        entry.Unit = request.Unit.Trim();
        entry.IsMetered = request.IsMetered;
        entry.DefaultEnabled = request.DefaultEnabled;
        entry.SupportsOfflineAllowance = request.SupportsOfflineAllowance;
        entry.RequiredFeatureCode = request.RequiredFeatureCode;
        entry.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.UsageCatalogEntryUpdated,
            "UsageServiceCatalog", entry.ServiceCode,
            metadata: new { before, after = new { entry.DisplayName, entry.Unit, entry.IsMetered, entry.DefaultEnabled, entry.SupportsOfflineAllowance, entry.RequiredFeatureCode } },
            ct: ct);

        return Ok(Map(entry));
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static UsageCatalogEntryResponse Map(UsageServiceCatalog c) => new()
    {
        Id = c.Id,
        ServiceCode = c.ServiceCode,
        DisplayName = c.DisplayName,
        Unit = c.Unit,
        IsMetered = c.IsMetered,
        DefaultEnabled = c.DefaultEnabled,
        SupportsOfflineAllowance = c.SupportsOfflineAllowance,
        RequiredFeatureCode = c.RequiredFeatureCode,
        CreatedAtUtc = c.CreatedAtUtc,
        UpdatedAtUtc = c.UpdatedAtUtc,
    };
}
