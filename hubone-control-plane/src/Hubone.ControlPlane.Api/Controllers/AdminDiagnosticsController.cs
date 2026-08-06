using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 운영자용 진단 요청/번들 관리 API. 병원 승인 전에는 collection이 시작되지 않으므로 여기엔
/// "지금 바로 수집해라" 같은 엔드포인트가 없다 — 요청 생성/조회/취소와, 완료된 번들의 열람/삭제뿐이다.
/// </summary>
[ApiController]
[Route("api/admin/tenants/{tenantId:guid}/diagnostics")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminDiagnosticsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IDiagnosticRequestService _requests;
    private readonly IArtifactStorage _storage;
    private readonly IAuditLogService _auditLog;
    private readonly ControlPlaneOptions _options;

    public AdminDiagnosticsController(
        ControlPlaneDbContext db, IDiagnosticRequestService requests, IArtifactStorage storage,
        IAuditLogService auditLog, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _requests = requests;
        _storage = storage;
        _auditLog = auditLog;
        _options = options.Value;
    }

    [HttpPost("requests")]
    public async Task<ActionResult<DiagnosticRequestResponse>> Create(Guid tenantId, [FromBody] CreateDiagnosticRequestRequest body, CancellationToken ct)
    {
        var deviceOk = await _db.Devices.AnyAsync(d => d.Id == body.DeviceId && d.TenantId == tenantId, ct);
        if (!deviceOk)
        {
            return NotFound(new { errorCode = "DEVICE_NOT_FOUND" });
        }

        try
        {
            var request = await _requests.CreateAsync(new CreateDiagnosticRequestInput(
                tenantId, body.SiteId, body.DeviceId, AdminActorId(), body.ProfileCode, body.ReasonCode, body.MessageToClinic, body.IncidentId), ct);
            return Ok(Map(request));
        }
        catch (DiagnosticProfileNotFoundException)
        {
            return BadRequest(new { errorCode = "UNKNOWN_PROFILE" });
        }
    }

    [HttpGet("requests")]
    public async Task<ActionResult<List<DiagnosticRequestResponse>>> List(Guid tenantId, [FromQuery] Guid? deviceId, CancellationToken ct)
    {
        var requests = await _requests.ListAsync(tenantId, deviceId, ct);
        return Ok(requests.Select(Map).ToList());
    }

    [HttpGet("requests/{requestId:guid}")]
    public async Task<ActionResult<DiagnosticRequestResponse>> Get(Guid tenantId, Guid requestId, CancellationToken ct)
    {
        var request = await _requests.GetAsync(tenantId, requestId, ct);
        return request is null ? NotFound() : Ok(Map(request));
    }

    [HttpPost("requests/{requestId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid tenantId, Guid requestId, CancellationToken ct)
    {
        var request = await _requests.CancelAsync(tenantId, requestId, AdminActorId(), ct);
        return request is null ? NotFound() : NoContent();
    }

    [HttpGet("requests/{requestId:guid}/bundle")]
    public async Task<ActionResult<DiagnosticBundleResponse>> GetBundle(Guid tenantId, Guid requestId, CancellationToken ct)
    {
        var bundle = await _requests.GetBundleAsync(tenantId, requestId, ct);
        return bundle is null ? NotFound() : Ok(MapBundle(bundle));
    }

    [HttpPost("bundles/{bundleId:guid}/download-url")]
    public async Task<ActionResult<DiagnosticBundleDownloadUrlResponse>> IssueDownloadUrl(Guid tenantId, Guid bundleId, CancellationToken ct)
    {
        var bundle = await _db.DiagnosticBundles.FirstOrDefaultAsync(b => b.TenantId == tenantId && b.Id == bundleId, ct);
        if (bundle is null)
        {
            return NotFound();
        }
        if (bundle.Status != DiagnosticBundleStatus.Available)
        {
            return Conflict(new { errorCode = "BUNDLE_UNAVAILABLE", status = bundle.Status.ToString() });
        }

        var ttl = TimeSpan.FromMinutes(_options.DiagnosticDownloadUrlTtlMinutes);
        var url = _storage.CreatePresignedDownloadUrl(bundle.StorageObjectKey, ttl);

        _db.DiagnosticBundleAccessLogs.Add(new DiagnosticBundleAccessLog
        {
            DiagnosticBundleId = bundle.Id,
            ActorType = ActorType.Admin,
            ActorId = AdminActorId(),
            Action = DiagnosticAccessAction.DownloadUrlIssued,
        });
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DiagnosticBundleDownloadUrlIssued,
            "DiagnosticBundle", bundle.Id.ToString(), tenantId: tenantId, deviceId: bundle.DeviceId, ct: ct);

        return Ok(new DiagnosticBundleDownloadUrlResponse { DownloadUrl = url, ExpiresAtUtc = DateTime.UtcNow.Add(ttl) });
    }

    [HttpDelete("bundles/{bundleId:guid}")]
    public async Task<IActionResult> DeleteBundle(Guid tenantId, Guid bundleId, CancellationToken ct)
    {
        var bundle = await _db.DiagnosticBundles.FirstOrDefaultAsync(b => b.TenantId == tenantId && b.Id == bundleId, ct);
        if (bundle is null)
        {
            return NotFound();
        }
        if (bundle.Status == DiagnosticBundleStatus.Deleted)
        {
            return NoContent();
        }

        _storage.Delete(bundle.StorageObjectKey);
        bundle.Status = DiagnosticBundleStatus.Deleted;
        bundle.UpdatedAtUtc = DateTime.UtcNow;

        _db.DiagnosticBundleAccessLogs.Add(new DiagnosticBundleAccessLog
        {
            DiagnosticBundleId = bundle.Id,
            ActorType = ActorType.Admin,
            ActorId = AdminActorId(),
            Action = DiagnosticAccessAction.Deleted,
        });
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.DiagnosticBundleDeleted,
            "DiagnosticBundle", bundle.Id.ToString(), tenantId: tenantId, deviceId: bundle.DeviceId,
            metadata: new { Reason = "ManualDelete" }, ct: ct);

        return NoContent();
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static DiagnosticRequestResponse Map(DiagnosticRequest r) => new()
    {
        Id = r.Id,
        TenantId = r.TenantId,
        SiteId = r.SiteId,
        DeviceId = r.DeviceId,
        IncidentId = r.IncidentId,
        RequestedByAdminId = r.RequestedByAdminId,
        ProfileCode = r.ProfileCode,
        ReasonCode = r.ReasonCode,
        MessageToClinic = r.MessageToClinic,
        Status = r.Status.ToString(),
        RequestedAtUtc = r.RequestedAtUtc,
        ExpiresAtUtc = r.ExpiresAtUtc,
        ClinicDecisionAtUtc = r.ClinicDecisionAtUtc,
        ClinicDecisionBy = r.ClinicDecisionBy,
        CompletedAtUtc = r.CompletedAtUtc,
        FailureCode = r.FailureCode,
    };

    private static DiagnosticBundleResponse MapBundle(DiagnosticBundle b) => new()
    {
        Id = b.Id,
        DiagnosticRequestId = b.DiagnosticRequestId,
        ProfileCode = b.ProfileCode,
        Sha256 = b.Sha256,
        SizeBytes = b.SizeBytes,
        EncryptionMode = b.EncryptionMode,
        RedactionPolicyVersion = b.RedactionPolicyVersion,
        RedactionSummaryJson = b.RedactionSummaryJson,
        BundleManifestJson = b.BundleManifestJson,
        UploadedAtUtc = b.UploadedAtUtc,
        RetentionUntilUtc = b.RetentionUntilUtc,
        Status = b.Status.ToString(),
    };
}
