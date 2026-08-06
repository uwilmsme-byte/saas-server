using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Security;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Auth;

/// <summary>
/// 병원 포털 API 인증. Admin/Device 인증과 완전히 분리된 별도 스킴이며, 성공 시에도
/// 요청 헤더의 TenantId claim만 신뢰 경계로 사용해 다른 Tenant 데이터를 볼 수 없게 한다.
/// </summary>
public sealed class TenantPortalAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "TenantPortalApiKey";
    public const string TenantIdClaimType = "portal_tenant_id";

    private readonly ControlPlaneDbContext _db;

    public TenantPortalAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        ControlPlaneDbContext db)
        : base(options, logger, encoder)
    {
        _db = db;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(PortalAuthHeaders.TenantId, out var tenantIdValues) ||
            !Request.Headers.TryGetValue(PortalAuthHeaders.ApiKey, out var apiKeyValues))
        {
            return AuthenticateResult.Fail("Missing portal auth headers.");
        }

        if (!Guid.TryParse(tenantIdValues.ToString(), out var tenantId))
        {
            return AuthenticateResult.Fail("Invalid tenant id.");
        }

        var providedHash = SecretHasher.Hash(apiKeyValues.ToString());
        var key = await _db.TenantPortalApiKeys.AsNoTracking()
            .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.KeyHash == providedHash && !k.IsRevoked);

        if (key is null)
        {
            Logger.LogWarning("Portal auth rejected for tenant {TenantId}. errorCode={ErrorCode}", tenantId, HuboneErrorCodes.PortalAuthInvalid);
            return AuthenticateResult.Fail("Invalid portal API key.");
        }

        var identity = new ClaimsIdentity(new[] { new Claim(TenantIdClaimType, tenantId.ToString()) }, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
