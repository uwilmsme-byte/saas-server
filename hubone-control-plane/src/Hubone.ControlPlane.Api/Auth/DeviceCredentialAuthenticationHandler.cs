using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Security;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Auth;

/// <summary>
/// device credential(장기 secret) 기반 인증. 등록(enroll) 자체는 이 스킴을 쓰지 않는다(엔롤 토큰은 body로 전달).
/// 인증에는 성공하되 장비가 revoke/pending 상태이면 "device_active" claim을 false로 채워
/// ActiveDeviceOnly 정책에서 403으로 걸러지도록 한다 (자격증명 자체가 틀린 401과 구분).
/// </summary>
public sealed class DeviceCredentialAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "DeviceCredential";
    public const string DeviceActiveClaimType = "device_active";
    public const string DeviceIdClaimType = "device_id";
    public const string TenantIdClaimType = "tenant_id";
    public const string SiteIdClaimType = "site_id";

    private readonly ControlPlaneDbContext _db;

    public DeviceCredentialAuthenticationHandler(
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
        if (!Request.Headers.TryGetValue(DeviceAuthHeaders.DeviceId, out var deviceIdValues) ||
            !Request.Headers.TryGetValue(DeviceAuthHeaders.DeviceCredential, out var credentialValues))
        {
            return AuthenticateResult.Fail("Missing device credential headers.");
        }

        if (!Guid.TryParse(deviceIdValues.ToString(), out var deviceId))
        {
            return AuthenticateResult.Fail("Invalid device id.");
        }

        var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId);
        var providedHash = SecretHasher.Hash(credentialValues.ToString());

        if (device is null || string.IsNullOrEmpty(device.CredentialHash) || !HashesEqual(device.CredentialHash, providedHash))
        {
            Logger.LogWarning(
                "Device auth rejected: credential mismatch for device {DeviceId}. errorCode={ErrorCode}",
                deviceId, HuboneErrorCodes.DeviceCredentialInvalid);
            return AuthenticateResult.Fail("Invalid device credential.");
        }

        var isActive = device.EnrollmentStatus == EnrollmentStatus.Active;
        if (!isActive)
        {
            Logger.LogWarning(
                "Device auth: device {DeviceId} authenticated but not active (status={Status}). errorCode={ErrorCode}",
                deviceId, device.EnrollmentStatus, HuboneErrorCodes.DeviceRevoked);
        }

        var claims = new[]
        {
            new Claim(DeviceIdClaimType, device.Id.ToString()),
            new Claim(TenantIdClaimType, device.TenantId.ToString()),
            new Claim(SiteIdClaimType, device.SiteId.ToString()),
            new Claim(DeviceActiveClaimType, isActive.ToString()),
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return AuthenticateResult.Success(ticket);
    }

    private static bool HashesEqual(string a, string b)
    {
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        if (bytesA.Length != bytesB.Length)
        {
            return false;
        }
        return CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }
}
