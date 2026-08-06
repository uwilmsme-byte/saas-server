using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Hubone.Shared.Dto;
using Hubone.Shared.Usage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// Local Agent가 호출하는 사용량 관련 Device API. 인증/활성 장비 요구사항은 DevicesController와 동일하다.
/// 모든 엔드포인트는 device credential claim에서 얻은 TenantId/SiteId/DeviceId만 신뢰한다 — 요청 본문에
/// tenantId 같은 필드를 받지 않으므로 다른 Tenant 데이터를 기록/조회할 방법이 구조적으로 없다.
/// </summary>
[ApiController]
[Route("api/devices")]
[Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
public class DeviceUsageController : ControllerBase
{
    private readonly IUsageEventIngestionService _ingestionService;
    private readonly IUsagePolicyResolver _policyResolver;
    private readonly IUsageSummaryService _summaryService;
    private readonly IUsageAuthorizationService _authorizationService;
    private readonly ControlPlaneOptions _options;

    public DeviceUsageController(
        IUsageEventIngestionService ingestionService,
        IUsagePolicyResolver policyResolver,
        IUsageSummaryService summaryService,
        IUsageAuthorizationService authorizationService,
        IOptions<ControlPlaneOptions> options)
    {
        _ingestionService = ingestionService;
        _policyResolver = policyResolver;
        _summaryService = summaryService;
        _authorizationService = authorizationService;
        _options = options.Value;
    }

    [HttpPost("usage-events/batch")]
    public async Task<ActionResult<UsageEventBatchResponse>> IngestBatch([FromBody] UsageEventBatchRequest request, CancellationToken ct)
    {
        var response = await _ingestionService.IngestAsync(TenantId(), SiteId(), DeviceId(), request, ct);
        return Ok(response);
    }

    [HttpGet("usage-policy")]
    public async Task<ActionResult<UsagePolicyResponse>> GetPolicy(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var policies = await _policyResolver.ResolveAllAsync(TenantId(), now, ct);

        // 현재 소비량도 함께 내려줘야 Local Agent가 오프라인 때 재사용할 기준을 캐시할 수 있다.
        var periodStart = IUsageSummaryService.GetPeriodStartUtc(now);
        var dtos = new List<UsageServicePolicyDto>();
        foreach (var policy in policies)
        {
            var summary = await _summaryService.GetOrCreateAsync(TenantId(), policy.ServiceCode, periodStart, policy, ct);
            dtos.Add(UsageEventIngestionService.ToDto(policy, summary));
        }

        return Ok(new UsagePolicyResponse { ServerTimeUtc = now, PeriodStartUtc = periodStart, Services = dtos });
    }

    [HttpPost("usage-authorizations")]
    public async Task<ActionResult<UsageAuthorizationResponse>> Authorize([FromBody] UsageAuthorizationRequest request, CancellationToken ct)
    {
        try
        {
            var (record, result) = await _authorizationService.AuthorizeAsync(TenantId(), SiteId(), DeviceId(), request, ct);
            return Ok(new UsageAuthorizationResponse
            {
                AuthorizationId = record.AuthorizationId,
                Decision = result.Decision.ToString(),
                ApprovedQuantity = result.ApprovedQuantity,
                RemainingQuantity = result.RemainingIncludedQuantity,
                ReasonCode = result.ReasonCode,
                IsOfflineDecision = false,
                ExpiresAtUtc = record.ExpiresAtUtc,
            });
        }
        catch (UsageServiceUnknownException)
        {
            return BadRequest(new { errorCode = HuboneErrorCodes.UsageServiceCodeUnknown, message = $"Unknown service code '{request.ServiceCode}'." });
        }
    }

    [HttpPost("usage-authorizations/{authorizationId:guid}/complete")]
    public async Task<ActionResult<UsageCompletionResponse>> Complete(Guid authorizationId, [FromBody] UsageCompletionRequest request, CancellationToken ct)
    {
        try
        {
            var response = await _authorizationService.CompleteAsync(TenantId(), SiteId(), DeviceId(), authorizationId, request, ct);
            return Ok(response);
        }
        catch (UsageAuthorizationNotFoundException)
        {
            return NotFound(new { errorCode = HuboneErrorCodes.UsageAuthorizationNotFound });
        }
    }

    [HttpPost("usage-authorizations/{authorizationId:guid}/cancel")]
    public async Task<ActionResult<UsageCompletionResponse>> Cancel(Guid authorizationId, [FromQuery] string? reason, CancellationToken ct)
    {
        try
        {
            var response = await _authorizationService.CancelAsync(TenantId(), SiteId(), DeviceId(), authorizationId, reason, ct);
            return Ok(response);
        }
        catch (UsageAuthorizationNotFoundException)
        {
            return NotFound(new { errorCode = HuboneErrorCodes.UsageAuthorizationNotFound });
        }
    }

    private Guid TenantId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.TenantIdClaimType)!);
    private Guid SiteId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.SiteIdClaimType)!);
    private Guid DeviceId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.DeviceIdClaimType)!);
}
