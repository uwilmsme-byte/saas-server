using System.Text.Json;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Security;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.Shared.Entitlements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 운영자 전용 API. 병원/지점 생성, 장비 관리, entitlement 조정, 감사 로그 조회.
/// 이번 단계는 Swagger UI + API만으로 운영하고, 응답 DTO는 향후 대시보드가 그대로 붙기 쉽도록 정리했다.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _audit;
    private readonly IEntitlementIssuer _entitlementIssuer;
    private readonly ControlPlaneOptions _options;

    public AdminController(
        ControlPlaneDbContext db,
        IAuditLogService audit,
        IEntitlementIssuer entitlementIssuer,
        IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _audit = audit;
        _entitlementIssuer = entitlementIssuer;
        _options = options.Value;
    }

    [HttpGet("tenants")]
    public async Task<ActionResult<List<TenantListItemResponse>>> ListTenants([FromQuery] string? search, CancellationToken ct)
    {
        var query = _db.Tenants.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(t => t.Name.Contains(search));
        }

        var tenants = await query.OrderBy(t => t.Name).ToListAsync(ct);
        var result = new List<TenantListItemResponse>();
        foreach (var tenant in tenants)
        {
            var siteCount = await _db.Sites.CountAsync(s => s.TenantId == tenant.Id, ct);
            var deviceCount = await _db.Devices.CountAsync(d => d.TenantId == tenant.Id, ct);
            var subscription = await _db.Subscriptions
                .Where(s => s.TenantId == tenant.Id)
                .OrderByDescending(s => s.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);

            result.Add(new TenantListItemResponse
            {
                Id = tenant.Id,
                Name = tenant.Name,
                Status = tenant.Status.ToString(),
                SiteCount = siteCount,
                DeviceCount = deviceCount,
                ActivePlanCode = subscription?.PlanCode,
                CreatedAtUtc = tenant.CreatedAtUtc,
            });
        }
        return Ok(result);
    }

    [HttpGet("dashboard-summary")]
    public async Task<ActionResult<DashboardSummaryResponse>> GetDashboardSummary(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var staleThreshold = now.AddHours(-24);

        var tenantCount = await _db.Tenants.CountAsync(ct);
        var activeDeviceCount = await _db.Devices.CountAsync(d => d.EnrollmentStatus == EnrollmentStatus.Active, ct);
        var revokedDeviceCount = await _db.Devices.CountAsync(d => d.EnrollmentStatus == EnrollmentStatus.Revoked, ct);
        var staleDeviceCount = await _db.Devices.CountAsync(d =>
            d.EnrollmentStatus == EnrollmentStatus.Active &&
            (d.LastSeenAtUtc == null || d.LastSeenAtUtc < staleThreshold), ct);

        var usageAlerts = await _db.UsageAlerts.CountAsync(a => !a.Acknowledged, ct);
        var updateAlerts = await _db.UpdateAlerts.CountAsync(a => !a.Acknowledged, ct);
        var supportAlerts = await _db.SupportAlerts.CountAsync(a => !a.Acknowledged, ct);

        var pendingDiagnostics = await _db.DiagnosticRequests.CountAsync(r =>
            r.Status == Hubone.ControlPlane.Domain.DiagnosticRequestStatus.Requested ||
            r.Status == Hubone.ControlPlane.Domain.DiagnosticRequestStatus.DeliveredToDevice ||
            r.Status == Hubone.ControlPlane.Domain.DiagnosticRequestStatus.AwaitingClinicApproval, ct);
        var pendingRemoteActions = await _db.RemoteActionRequests.CountAsync(a =>
            a.Status == Hubone.ControlPlane.Domain.RemoteActionStatus.Requested ||
            a.Status == Hubone.ControlPlane.Domain.RemoteActionStatus.DeliveredToDevice ||
            a.Status == Hubone.ControlPlane.Domain.RemoteActionStatus.AwaitingClinicApproval, ct);
        var pendingSignups = await _db.TenantSignupRequests.CountAsync(
            r => r.Status == Hubone.ControlPlane.Domain.TenantSignupStatus.Pending, ct);

        return Ok(new DashboardSummaryResponse
        {
            TenantCount = tenantCount,
            ActiveDeviceCount = activeDeviceCount,
            RevokedDeviceCount = revokedDeviceCount,
            StaleDeviceCount = staleDeviceCount,
            UnacknowledgedUsageAlertCount = usageAlerts,
            UnacknowledgedUpdateAlertCount = updateAlerts,
            UnacknowledgedSupportAlertCount = supportAlerts,
            PendingDiagnosticApprovalCount = pendingDiagnostics,
            PendingRemoteActionApprovalCount = pendingRemoteActions,
            PendingSignupRequestCount = pendingSignups,
        });
    }

    [HttpPost("tenants")]
    public async Task<ActionResult<TenantResponse>> CreateTenant([FromBody] CreateTenantRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Name is required.");
        }

        var tenant = new Tenant { Name = request.Name.Trim() };
        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.TenantCreated, "Tenant", tenant.Id.ToString(),
            tenantId: tenant.Id, ct: ct);

        return CreatedAtAction(nameof(GetTenant), new { tenantId = tenant.Id }, MapTenant(tenant));
    }

    [HttpPost("tenants/{tenantId:guid}/sites")]
    public async Task<ActionResult<SiteResponse>> CreateSite(Guid tenantId, [FromBody] CreateSiteRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Name is required.");
        }

        var tenantExists = await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct);
        if (!tenantExists)
        {
            return NotFound();
        }

        var site = new Site
        {
            TenantId = tenantId,
            Name = request.Name.Trim(),
            TimeZone = string.IsNullOrWhiteSpace(request.TimeZone) ? "Asia/Seoul" : request.TimeZone,
        };
        _db.Sites.Add(site);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.SiteCreated, "Site", site.Id.ToString(),
            tenantId: tenantId, ct: ct);

        return Ok(MapSite(site));
    }

    [HttpPost("sites/{siteId:guid}/enrollment-tokens")]
    public async Task<ActionResult<IssueEnrollmentTokenResponse>> IssueEnrollmentToken(Guid siteId, CancellationToken ct)
    {
        var site = await _db.Sites.FirstOrDefaultAsync(s => s.Id == siteId, ct);
        if (site is null)
        {
            return NotFound();
        }

        var plaintext = SecretHasher.GenerateSecret();
        var token = new EnrollmentToken
        {
            TenantId = site.TenantId,
            SiteId = siteId,
            TokenHash = SecretHasher.Hash(plaintext),
            ExpiresAtUtc = DateTime.UtcNow.AddMinutes(_options.EnrollmentTokenTtlMinutes),
        };
        _db.EnrollmentTokens.Add(token);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.EnrollmentTokenIssued, "EnrollmentToken", token.Id.ToString(),
            tenantId: site.TenantId, ct: ct);

        // 평문 토큰은 이 응답에서만 노출된다 — 이후에는 해시만 조회 가능하다.
        return Ok(new IssueEnrollmentTokenResponse
        {
            Token = plaintext,
            ExpiresAtUtc = token.ExpiresAtUtc,
            SiteId = siteId,
            TenantId = site.TenantId,
        });
    }

    [HttpGet("tenants/{tenantId:guid}")]
    public async Task<ActionResult<TenantDetailResponse>> GetTenant(Guid tenantId, CancellationToken ct)
    {
        var tenant = await _db.Tenants.Include(t => t.Sites).FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
        {
            return NotFound();
        }

        var deviceCount = await _db.Devices.CountAsync(d => d.TenantId == tenantId, ct);
        var subscription = await _db.Subscriptions
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        return Ok(new TenantDetailResponse
        {
            Tenant = MapTenant(tenant),
            Sites = tenant.Sites.Select(MapSite).ToList(),
            DeviceCount = deviceCount,
            ActivePlanCode = subscription?.PlanCode,
            SubscriptionStatus = subscription?.Status.ToString(),
            SubscriptionEndsAtUtc = subscription?.EndsAtUtc,
        });
    }

    /// <summary>
    /// 병원(Tenant)에 플랜을 배정/변경한다. 기존 구독을 수정하지 않고 새 Subscription 행을 추가한다 —
    /// GetTenant가 "가장 최근에 만들어진 것"을 현재 구독으로 보는 기존 방식과 동일하게, 변경 이력이
    /// 자연히 남는다. 배정하려는 PlanCode가 TimeLimitedDemo 플랜이면 Plan.DemoDurationDays로
    /// EndsAtUtc를 서버가 자동 계산한다(클라이언트가 만료일을 직접 계산해서 보낼 필요 없음, 실수 방지).
    /// </summary>
    [HttpPost("tenants/{tenantId:guid}/subscription")]
    public async Task<ActionResult<SubscriptionResponse>> AssignSubscription(
        Guid tenantId, [FromBody] AssignTenantSubscriptionRequest request, CancellationToken ct)
    {
        var tenantExists = await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct);
        if (!tenantExists) return NotFound();
        if (string.IsNullOrWhiteSpace(request.PlanCode)) return BadRequest("PlanCode is required.");

        var plan = await _db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.PlanCode == request.PlanCode, ct);
        if (plan is not null && plan.Status == Domain.PlanStatus.Retired)
        {
            return BadRequest("은퇴된 플랜은 새로 배정할 수 없습니다.");
        }

        var now = DateTime.UtcNow;
        DateTime? endsAt = plan is { BillingType: Domain.PlanBillingType.TimeLimitedDemo, DemoDurationDays: not null }
            ? now.AddDays(plan.DemoDurationDays!.Value)
            : null;

        var subscription = new Subscription
        {
            TenantId = tenantId,
            PlanCode = request.PlanCode.Trim(),
            Status = SubscriptionStatus.Active,
            StartsAtUtc = now,
            EndsAtUtc = endsAt,
        };
        _db.Subscriptions.Add(subscription);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.TenantSubscriptionChanged,
            "Subscription", subscription.Id.ToString(), tenantId: tenantId, ct: ct);

        return Ok(new SubscriptionResponse
        {
            Id = subscription.Id,
            PlanCode = subscription.PlanCode,
            Status = subscription.Status.ToString(),
            StartsAtUtc = subscription.StartsAtUtc,
            EndsAtUtc = subscription.EndsAtUtc,
            GraceEndsAtUtc = subscription.GraceEndsAtUtc,
        });
    }

    [HttpGet("tenants/{tenantId:guid}/devices")]
    public async Task<ActionResult<List<DeviceSummaryResponse>>> ListDevices(Guid tenantId, CancellationToken ct)
    {
        var devices = await _db.Devices.Where(d => d.TenantId == tenantId).ToListAsync(ct);
        var result = new List<DeviceSummaryResponse>();
        foreach (var device in devices)
        {
            var latest = await _db.DeviceHeartbeats
                .Where(h => h.DeviceId == device.Id)
                .OrderByDescending(h => h.RecordedAtUtc)
                .FirstOrDefaultAsync(ct);
            result.Add(MapDeviceSummary(device, latest));
        }
        return Ok(result);
    }

    [HttpGet("devices/{deviceId:guid}")]
    public async Task<ActionResult<DeviceDetailResponse>> GetDevice(Guid deviceId, CancellationToken ct)
    {
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null)
        {
            return NotFound();
        }

        var latest = await _db.DeviceHeartbeats
            .Where(h => h.DeviceId == deviceId)
            .OrderByDescending(h => h.RecordedAtUtc)
            .FirstOrDefaultAsync(ct);

        return Ok(MapDeviceDetail(device, latest));
    }

    [HttpPost("devices/{deviceId:guid}/revoke")]
    public async Task<IActionResult> RevokeDevice(Guid deviceId, CancellationToken ct)
    {
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null)
        {
            return NotFound();
        }

        device.EnrollmentStatus = EnrollmentStatus.Revoked;
        device.RevokedAtUtc = DateTime.UtcNow;
        device.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DeviceRevoked, "Device", device.Id.ToString(),
            tenantId: device.TenantId, deviceId: device.Id, ct: ct);

        return NoContent();
    }

    [HttpGet("devices/{deviceId:guid}/heartbeats")]
    public async Task<ActionResult<List<DeviceHeartbeatResponse>>> GetHeartbeats(
        Guid deviceId, [FromQuery] int limit, CancellationToken ct)
    {
        var exists = await _db.Devices.AnyAsync(d => d.Id == deviceId, ct);
        if (!exists)
        {
            return NotFound();
        }

        var effectiveLimit = Math.Clamp(limit == 0 ? 50 : limit, 1, 500);
        var items = await _db.DeviceHeartbeats
            .Where(h => h.DeviceId == deviceId)
            .OrderByDescending(h => h.RecordedAtUtc)
            .Take(effectiveLimit)
            .ToListAsync(ct);

        return Ok(items.Select(MapHeartbeat).ToList());
    }

    [HttpGet("tenants/{tenantId:guid}/entitlements")]
    public async Task<ActionResult<TenantEntitlementsResponse>> GetEntitlements(Guid tenantId, CancellationToken ct)
    {
        var tenantExists = await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct);
        if (!tenantExists)
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        var (features, planCode, expiresAtUtc) = await _entitlementIssuer.ComputeTenantEntitlementBasisAsync(tenantId, now, ct);
        var evaluation = EntitlementEvaluator.Evaluate(features, expiresAtUtc, TimeSpan.FromDays(_options.GracePeriodDays), now);

        var rows = await _db.FeatureEntitlements.Where(f => f.TenantId == tenantId).ToListAsync(ct);
        var rowByCode = rows.ToDictionary(r => r.FeatureCode);

        var featureResponses = FeatureCodes.All.Select(code =>
        {
            rowByCode.TryGetValue(code, out var row);
            return new FeatureEntitlementResponse
            {
                FeatureCode = code,
                RawIsEnabled = features.TryGetValue(code, out var raw) && raw,
                EffectiveIsEnabled = evaluation.EffectiveFeatures.TryGetValue(code, out var eff) && eff,
                Source = row?.Source.ToString() ?? "Plan",
                StartsAtUtc = row?.StartsAtUtc,
                EndsAtUtc = row?.EndsAtUtc,
            };
        }).ToList();

        return Ok(new TenantEntitlementsResponse
        {
            TenantId = tenantId,
            PlanCode = planCode,
            EvaluatedStatus = evaluation.Status.ToString(),
            ExpiresAtUtc = expiresAtUtc,
            Features = featureResponses,
        });
    }

    [HttpPut("tenants/{tenantId:guid}/entitlements/{featureCode}")]
    public async Task<ActionResult<FeatureEntitlementResponse>> UpdateEntitlement(
        Guid tenantId, string featureCode, [FromBody] UpdateEntitlementRequest request, CancellationToken ct)
    {
        var tenantExists = await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct);
        if (!tenantExists)
        {
            return NotFound();
        }

        if (featureCode == FeatureCodes.CoreLocalOperations && !request.IsEnabled)
        {
            return BadRequest($"{FeatureCodes.CoreLocalOperations} cannot be disabled — it must always stay available.");
        }

        var entity = await _db.FeatureEntitlements
            .FirstOrDefaultAsync(f => f.TenantId == tenantId && f.FeatureCode == featureCode, ct);

        var source = Enum.TryParse<EntitlementSource>(request.Source, ignoreCase: true, out var parsedSource)
            ? parsedSource
            : EntitlementSource.ManualOverride;

        object beforeSnapshot = entity is null
            ? new { existed = false }
            : new { entity.IsEnabled, Source = entity.Source.ToString() };

        if (entity is null)
        {
            entity = new FeatureEntitlement
            {
                TenantId = tenantId,
                FeatureCode = featureCode,
                IsEnabled = request.IsEnabled,
                Source = source,
                StartsAtUtc = request.StartsAtUtc,
                EndsAtUtc = request.EndsAtUtc,
            };
            _db.FeatureEntitlements.Add(entity);
        }
        else
        {
            entity.IsEnabled = request.IsEnabled;
            entity.Source = source;
            entity.StartsAtUtc = request.StartsAtUtc;
            entity.EndsAtUtc = request.EndsAtUtc;
            entity.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.EntitlementChanged, "FeatureEntitlement", featureCode,
            tenantId: tenantId,
            metadata: new { before = beforeSnapshot, after = new { entity.IsEnabled, Source = entity.Source.ToString() } },
            ct: ct);

        return Ok(new FeatureEntitlementResponse
        {
            FeatureCode = entity.FeatureCode,
            RawIsEnabled = entity.IsEnabled,
            EffectiveIsEnabled = entity.IsEnabled,
            Source = entity.Source.ToString(),
            StartsAtUtc = entity.StartsAtUtc,
            EndsAtUtc = entity.EndsAtUtc,
        });
    }

    [HttpGet("audit-logs")]
    public async Task<ActionResult<List<AuditLogResponse>>> GetAuditLogs(
        [FromQuery] Guid? tenantId, [FromQuery] int limit, CancellationToken ct)
    {
        var effectiveLimit = Math.Clamp(limit == 0 ? 100 : limit, 1, 1000);
        var query = _db.AuditLogs.AsQueryable();
        if (tenantId.HasValue)
        {
            query = query.Where(a => a.TenantId == tenantId);
        }

        var items = await query.OrderByDescending(a => a.CreatedAtUtc).Take(effectiveLimit).ToListAsync(ct);
        return Ok(items.Select(MapAuditLog).ToList());
    }

    /// <summary>
    /// 병원 포털(2단계)이 자기 Tenant 데이터만 조회할 수 있도록 하는 API key 발급.
    /// 원문은 이 응답에서만 반환되고 DB에는 해시만 저장된다 — enrollment token/device credential과 동일한 패턴.
    /// </summary>
    [HttpPost("tenants/{tenantId:guid}/portal-api-keys")]
    public async Task<ActionResult<IssuePortalApiKeyResponse>> IssuePortalApiKey(Guid tenantId, CancellationToken ct)
    {
        var tenantExists = await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct);
        if (!tenantExists)
        {
            return NotFound();
        }

        var plaintext = SecretHasher.GenerateSecret();
        _db.TenantPortalApiKeys.Add(new Hubone.ControlPlane.Domain.Usage.TenantPortalApiKey
        {
            TenantId = tenantId,
            KeyHash = SecretHasher.Hash(plaintext),
        });
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.TenantPortalApiKeyIssued, "TenantPortalApiKey", tenantId.ToString(),
            tenantId: tenantId, ct: ct);

        return Ok(new IssuePortalApiKeyResponse { TenantId = tenantId, ApiKey = plaintext });
    }

    [HttpPost("tenants/{tenantId:guid}/portal-api-keys/revoke-all")]
    public async Task<IActionResult> RevokePortalApiKeys(Guid tenantId, CancellationToken ct)
    {
        var keys = await _db.TenantPortalApiKeys.Where(k => k.TenantId == tenantId && !k.IsRevoked).ToListAsync(ct);
        foreach (var key in keys)
        {
            key.IsRevoked = true;
            key.RevokedAtUtc = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.TenantPortalApiKeyRevoked, "TenantPortalApiKey", tenantId.ToString(),
            tenantId: tenantId, metadata: new { revokedCount = keys.Count }, ct: ct);

        return NoContent();
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static TenantResponse MapTenant(Tenant t) => new()
    {
        Id = t.Id, Name = t.Name, Status = t.Status.ToString(), CreatedAtUtc = t.CreatedAtUtc, UpdatedAtUtc = t.UpdatedAtUtc,
    };

    private static SiteResponse MapSite(Site s) => new()
    {
        Id = s.Id, Name = s.Name, TimeZone = s.TimeZone, Status = s.Status.ToString(), CreatedAtUtc = s.CreatedAtUtc,
    };

    private static List<string>? ParseErrorCodes(string? json)
        => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<List<string>>(json);

    private static DeviceSummaryResponse MapDeviceSummary(Device d, DeviceHeartbeat? latest) => new()
    {
        Id = d.Id,
        SiteId = d.SiteId,
        DisplayName = d.DisplayName,
        DeviceType = d.DeviceType.ToString(),
        EnrollmentStatus = d.EnrollmentStatus.ToString(),
        Hostname = d.Hostname,
        AgentVersion = d.AgentVersion,
        CurrentAppVersion = d.CurrentAppVersion,
        CurrentChartAppVersion = d.CurrentChartAppVersion,
        LastSeenAtUtc = d.LastSeenAtUtc,
        LatestHealthStatus = latest?.HealthStatus.ToString(),
    };

    private static DeviceDetailResponse MapDeviceDetail(Device d, DeviceHeartbeat? latest) => new()
    {
        Id = d.Id,
        DisplayName = d.DisplayName,
        DeviceType = d.DeviceType.ToString(),
        EnrollmentStatus = d.EnrollmentStatus.ToString(),
        Hostname = d.Hostname,
        AgentVersion = d.AgentVersion,
        CurrentAppVersion = d.CurrentAppVersion,
        CurrentChartAppVersion = d.CurrentChartAppVersion,
        LastSeenAtUtc = d.LastSeenAtUtc,
        LatestHealthStatus = latest?.HealthStatus.ToString(),
        TenantId = d.TenantId,
        SiteId = d.SiteId,
        RegisteredAtUtc = d.RegisteredAtUtc,
        RevokedAtUtc = d.RevokedAtUtc,
        LatestErrorCodes = ParseErrorCodes(latest?.ErrorCodesJson),
    };

    private static DeviceHeartbeatResponse MapHeartbeat(DeviceHeartbeat h) => new()
    {
        Id = h.Id,
        RecordedAtUtc = h.RecordedAtUtc,
        HuboneServiceStatus = h.HuboneServiceStatus,
        PbxServiceStatus = h.PbxServiceStatus,
        DatabaseServiceStatus = h.DatabaseServiceStatus,
        DiskFreeBytes = h.DiskFreeBytes,
        MemoryAvailableBytes = h.MemoryAvailableBytes,
        UptimeSeconds = h.UptimeSeconds,
        AgentVersion = h.AgentVersion,
        AppVersion = h.AppVersion,
        HealthStatus = h.HealthStatus.ToString(),
        ErrorCodes = ParseErrorCodes(h.ErrorCodesJson),
        UsageQueueLength = h.UsageQueueLength,
        UsageQueueOldestPendingAtUtc = h.UsageQueueOldestPendingAtUtc,
        UsageLastSyncSuccessAtUtc = h.UsageLastSyncSuccessAtUtc,
    };

    private static AuditLogResponse MapAuditLog(AuditLog a) => new()
    {
        Id = a.Id,
        TenantId = a.TenantId,
        DeviceId = a.DeviceId,
        ActorType = a.ActorType.ToString(),
        ActorId = a.ActorId,
        Action = a.Action,
        TargetType = a.TargetType,
        TargetId = a.TargetId,
        MetadataJson = a.MetadataJson,
        CreatedAtUtc = a.CreatedAtUtc,
    };
}
