using System.Security.Claims;
using System.Text.Encodings.Web;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Auth;

public sealed class AdminApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "AdminApiKey";

    private readonly IAdminAuthorizationService _authorizationService;

    public AdminApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IAdminAuthorizationService authorizationService)
        : base(options, logger, encoder)
    {
        _authorizationService = authorizationService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(AdminAuthHeaders.ApiKey, out var apiKeyValues))
        {
            return AuthenticateResult.Fail("Missing admin API key header.");
        }

        var apiKey = apiKeyValues.ToString();
        var authorized = await _authorizationService.IsAuthorizedAsync(apiKey);
        if (!authorized)
        {
            Logger.LogWarning("Admin auth rejected: invalid API key. errorCode={ErrorCode}", HuboneErrorCodes.AdminAuthInvalid);
            return AuthenticateResult.Fail("Invalid admin API key.");
        }

        var claims = new[] { new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "admin") };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return AuthenticateResult.Success(ticket);
    }
}
