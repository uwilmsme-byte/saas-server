using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services;

public sealed class TenantSignupService : ITenantSignupService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;
    private readonly ControlPlaneOptions _options;

    public TenantSignupService(ControlPlaneDbContext db, IAuditLogService auditLog, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _auditLog = auditLog;
        _options = options.Value;
    }

    public async Task<TenantSignupRequest> SubmitAsync(SubmitSignupInput input, CancellationToken ct = default)
    {
        var request = new TenantSignupRequest
        {
            ClinicName = input.ClinicName.Trim(),
            ContactName = input.ContactName.Trim(),
            ContactEmail = input.ContactEmail.Trim(),
            ContactPhone = string.IsNullOrWhiteSpace(input.ContactPhone) ? null : input.ContactPhone.Trim(),
            Message = string.IsNullOrWhiteSpace(input.Message) ? null : input.Message.Trim(),
            SubmitterIpHash = input.SubmitterIpHash,
        };
        _db.TenantSignupRequests.Add(request);
        await _db.SaveChangesAsync(ct);

        // actor는 아직 관리자가 아니라 신청자 본인 — Device도 Admin도 아니므로 System으로 기록한다
        // (신청 단계에는 아직 인증된 주체가 없다).
        await _auditLog.LogAsync(ActorType.System, request.ContactEmail, AuditActions.TenantSignupRequestSubmitted,
            "TenantSignupRequest", request.Id.ToString(), metadata: new { request.ClinicName }, ct: ct);

        return request;
    }

    public Task<List<TenantSignupRequest>> ListAsync(TenantSignupStatus? status, CancellationToken ct = default)
        => _db.TenantSignupRequests
            .Where(r => status == null || r.Status == status)
            .OrderByDescending(r => r.SubmittedAtUtc)
            .ToListAsync(ct);

    public Task<TenantSignupRequest?> GetAsync(Guid id, CancellationToken ct = default)
        => _db.TenantSignupRequests.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<ApprovedSignupResult> ApproveAsync(Guid id, string reviewedBy, CancellationToken ct = default)
    {
        var request = await _db.TenantSignupRequests.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new SignupRequestNotFoundException(id);

        if (request.Status != TenantSignupStatus.Pending)
        {
            throw new SignupRequestAlreadyReviewedException(id, request.Status);
        }

        var tenant = new Tenant { Name = request.ClinicName };
        var site = new Site { TenantId = tenant.Id, Name = "본원", TimeZone = "Asia/Seoul" };
        _db.Tenants.Add(tenant);
        _db.Sites.Add(site);

        var plaintextToken = SecretHasher.GenerateSecret();
        var enrollmentToken = new EnrollmentToken
        {
            TenantId = tenant.Id,
            SiteId = site.Id,
            TokenHash = SecretHasher.Hash(plaintextToken),
            ExpiresAtUtc = DateTime.UtcNow.AddMinutes(_options.EnrollmentTokenTtlMinutes),
        };
        _db.EnrollmentTokens.Add(enrollmentToken);

        request.Status = TenantSignupStatus.Approved;
        request.ReviewedAtUtc = DateTime.UtcNow;
        request.ReviewedBy = reviewedBy;
        request.ResultingTenantId = tenant.Id;
        request.ResultingSiteId = site.Id;
        request.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, reviewedBy, AuditActions.TenantCreated, "Tenant", tenant.Id.ToString(),
            tenantId: tenant.Id, metadata: new { source = "signup_request", signupRequestId = request.Id }, ct: ct);
        await _auditLog.LogAsync(ActorType.Admin, reviewedBy, AuditActions.SiteCreated, "Site", site.Id.ToString(),
            tenantId: tenant.Id, ct: ct);
        await _auditLog.LogAsync(ActorType.Admin, reviewedBy, AuditActions.EnrollmentTokenIssued, "EnrollmentToken", enrollmentToken.Id.ToString(),
            tenantId: tenant.Id, ct: ct);
        await _auditLog.LogAsync(ActorType.Admin, reviewedBy, AuditActions.TenantSignupRequestApproved, "TenantSignupRequest", request.Id.ToString(),
            tenantId: tenant.Id, ct: ct);

        return new ApprovedSignupResult(request, tenant, site, plaintextToken, enrollmentToken.ExpiresAtUtc);
    }

    public async Task<TenantSignupRequest> RejectAsync(Guid id, string reviewedBy, string reason, CancellationToken ct = default)
    {
        var request = await _db.TenantSignupRequests.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new SignupRequestNotFoundException(id);

        if (request.Status != TenantSignupStatus.Pending)
        {
            throw new SignupRequestAlreadyReviewedException(id, request.Status);
        }

        request.Status = TenantSignupStatus.Rejected;
        request.ReviewedAtUtc = DateTime.UtcNow;
        request.ReviewedBy = reviewedBy;
        request.RejectionReason = reason;
        request.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, reviewedBy, AuditActions.TenantSignupRequestRejected, "TenantSignupRequest", request.Id.ToString(),
            metadata: new { reason }, ct: ct);

        return request;
    }
}
