using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>운영자가 공개 가입 신청을 검토·승인·거부하는 API. 승인만이 Tenant/Site/enrollment token을 만든다.</summary>
[ApiController]
[Route("api/admin/signup-requests")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminSignupRequestsController : ControllerBase
{
    private readonly ITenantSignupService _signupService;

    public AdminSignupRequestsController(ITenantSignupService signupService) => _signupService = signupService;

    [HttpGet]
    public async Task<ActionResult<List<TenantSignupRequestResponse>>> List([FromQuery] string? status, CancellationToken ct)
    {
        TenantSignupStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<TenantSignupStatus>(status, ignoreCase: true, out var s))
            {
                return BadRequest(new { errorCode = "UNKNOWN_STATUS" });
            }
            parsedStatus = s;
        }

        var requests = await _signupService.ListAsync(parsedStatus, ct);
        return Ok(requests.Select(Map).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TenantSignupRequestResponse>> Get(Guid id, CancellationToken ct)
    {
        var request = await _signupService.GetAsync(id, ct);
        return request is null ? NotFound() : Ok(Map(request));
    }

    [HttpPost("{id:guid}/approve")]
    public async Task<ActionResult<ApproveSignupResponse>> Approve(Guid id, CancellationToken ct)
    {
        try
        {
            var result = await _signupService.ApproveAsync(id, AdminActorId(), ct);
            return Ok(new ApproveSignupResponse
            {
                RequestId = result.Request.Id,
                TenantId = result.Tenant.Id,
                SiteId = result.Site.Id,
                EnrollmentToken = result.EnrollmentToken,
                EnrollmentTokenExpiresAtUtc = result.EnrollmentTokenExpiresAtUtc,
            });
        }
        catch (SignupRequestNotFoundException)
        {
            return NotFound();
        }
        catch (SignupRequestAlreadyReviewedException ex)
        {
            return Conflict(new { errorCode = "ALREADY_REVIEWED", message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult<TenantSignupRequestResponse>> Reject(Guid id, [FromBody] RejectSignupRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _signupService.RejectAsync(id, AdminActorId(), request.Reason, ct);
            return Ok(Map(result));
        }
        catch (SignupRequestNotFoundException)
        {
            return NotFound();
        }
        catch (SignupRequestAlreadyReviewedException ex)
        {
            return Conflict(new { errorCode = "ALREADY_REVIEWED", message = ex.Message });
        }
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static TenantSignupRequestResponse Map(TenantSignupRequest r) => new()
    {
        Id = r.Id,
        ClinicName = r.ClinicName,
        ContactName = r.ContactName,
        ContactEmail = r.ContactEmail,
        ContactPhone = r.ContactPhone,
        Message = r.Message,
        Status = r.Status.ToString(),
        SubmittedAtUtc = r.SubmittedAtUtc,
        ReviewedAtUtc = r.ReviewedAtUtc,
        ReviewedBy = r.ReviewedBy,
        RejectionReason = r.RejectionReason,
        ResultingTenantId = r.ResultingTenantId,
    };
}
