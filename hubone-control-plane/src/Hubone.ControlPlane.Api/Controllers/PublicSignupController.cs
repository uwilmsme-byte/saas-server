using System.Text.RegularExpressions;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Infrastructure.Security;
using Hubone.ControlPlane.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 인증 없이 접근 가능한 공개 가입 신청 API — wwwroot/signup/ 페이지가 호출한다.
/// 이 컨트롤러가 하는 일은 "신청 접수"뿐이다. Tenant/Site/enrollment token은 절대 여기서
/// 만들어지지 않는다 — 운영자가 Admin 콘솔에서 승인해야 한다(AdminSignupRequestsController).
/// </summary>
[ApiController]
[Route("api/public")]
[AllowAnonymous]
[EnableRateLimiting("signup")]
public class PublicSignupController : ControllerBase
{
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private readonly ITenantSignupService _signupService;
    private readonly ILogger<PublicSignupController> _logger;

    public PublicSignupController(ITenantSignupService signupService, ILogger<PublicSignupController> logger)
    {
        _signupService = signupService;
        _logger = logger;
    }

    [HttpPost("signup")]
    public async Task<ActionResult<SubmitSignupResponse>> Submit([FromBody] SubmitSignupRequest request, CancellationToken ct)
    {
        // 허니팟에 값이 있으면 봇 — 아무 것도 저장하지 않지만, 정상 응답처럼 보이게 해서 봇이
        // "막혔다"는 신호를 얻지 못하게 한다.
        if (!string.IsNullOrEmpty(request.Website))
        {
            _logger.LogInformation("Signup honeypot triggered — silently dropped.");
            return Ok(new SubmitSignupResponse { RequestId = Guid.NewGuid(), Message = "신청이 접수되었습니다." });
        }

        if (string.IsNullOrWhiteSpace(request.ClinicName) || string.IsNullOrWhiteSpace(request.ContactName)
            || string.IsNullOrWhiteSpace(request.ContactEmail))
        {
            return BadRequest(new { errorCode = "MISSING_REQUIRED_FIELD" });
        }
        if (!EmailPattern.IsMatch(request.ContactEmail.Trim()))
        {
            return BadRequest(new { errorCode = "INVALID_EMAIL" });
        }
        if (request.ClinicName.Length > 200 || request.ContactName.Length > 100
            || (request.Message?.Length ?? 0) > 2000)
        {
            return BadRequest(new { errorCode = "FIELD_TOO_LONG" });
        }

        var ipHash = HttpContext.Connection.RemoteIpAddress is { } ip ? SecretHasher.Hash(ip.ToString()) : null;

        var result = await _signupService.SubmitAsync(new SubmitSignupInput(
            request.ClinicName, request.ContactName, request.ContactEmail, request.ContactPhone, request.Message, ipHash), ct);

        return Ok(new SubmitSignupResponse { RequestId = result.Id, Message = "신청이 접수되었습니다. 검토 후 담당자가 연락드립니다." });
    }
}
