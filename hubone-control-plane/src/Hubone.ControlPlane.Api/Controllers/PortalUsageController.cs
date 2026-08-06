using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 병원 자신이 자신의 사용량만 조회하는 API (향후 HUBONE 설정 화면/고객 포털용).
/// 인증 UI는 아직 없지만, TenantPortalApiKey 스킴으로 Tenant 범위 격리는 이미 강제된다 —
/// 토큰의 tenant claim 밖의 데이터는 어떤 쿼리 파라미터로도 조회할 수 없다.
/// </summary>
[ApiController]
[Route("api/portal/usage")]
[Authorize(AuthenticationSchemes = TenantPortalAuthenticationHandler.SchemeName)]
public class PortalUsageController : ControllerBase
{
    private readonly IUsagePolicyResolver _policyResolver;
    private readonly IUsageSummaryService _summaryService;

    public PortalUsageController(IUsagePolicyResolver policyResolver, IUsageSummaryService summaryService)
    {
        _policyResolver = policyResolver;
        _summaryService = summaryService;
    }

    [HttpGet("current")]
    public async Task<ActionResult<UsagePolicyResponse>> GetCurrent(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);
        var policies = await _policyResolver.ResolveAllAsync(TenantId(), now, ct);

        var services = new List<UsageServicePolicyDto>();
        foreach (var policy in policies)
        {
            var summary = await _summaryService.GetOrCreateAsync(TenantId(), policy.ServiceCode, periodStart, policy, ct);
            services.Add(UsageEventIngestionService.ToDto(policy, summary));
        }

        return Ok(new UsagePolicyResponse { ServerTimeUtc = now, PeriodStartUtc = periodStart, Services = services });
    }

    [HttpGet("history")]
    public async Task<ActionResult<List<UsagePolicyResponse>>> GetHistory([FromQuery] int months, CancellationToken ct)
    {
        var effectiveMonths = Math.Clamp(months == 0 ? 3 : months, 1, 24);
        var now = DateTime.UtcNow;
        var result = new List<UsagePolicyResponse>();

        for (var i = 0; i < effectiveMonths; i++)
        {
            var monthAnchor = now.AddMonths(-i);
            var periodStart = IUsageSummaryService.GetPeriodStartUtc(monthAnchor);
            var policies = await _policyResolver.ResolveAllAsync(TenantId(), periodStart, ct);

            var services = new List<UsageServicePolicyDto>();
            foreach (var policy in policies)
            {
                var summary = await _summaryService.GetOrCreateAsync(TenantId(), policy.ServiceCode, periodStart, policy, ct);
                services.Add(UsageEventIngestionService.ToDto(policy, summary));
            }

            result.Add(new UsagePolicyResponse { ServerTimeUtc = now, PeriodStartUtc = periodStart, Services = services });
        }

        return Ok(result);
    }

    [HttpGet("limits")]
    public async Task<ActionResult<List<UsageServicePolicyDto>>> GetLimits(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var policies = await _policyResolver.ResolveAllAsync(TenantId(), now, ct);
        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);

        var result = new List<UsageServicePolicyDto>();
        foreach (var policy in policies)
        {
            var summary = await _summaryService.GetOrCreateAsync(TenantId(), policy.ServiceCode, periodStart, policy, ct);
            result.Add(UsageEventIngestionService.ToDto(policy, summary));
        }
        return Ok(result);
    }

    private Guid TenantId() => Guid.Parse(User.FindFirstValue(TenantPortalAuthenticationHandler.TenantIdClaimType)!);
}
