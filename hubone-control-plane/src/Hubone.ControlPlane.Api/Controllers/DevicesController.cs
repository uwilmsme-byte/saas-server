using System.Security.Claims;
using System.Text.Json;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Security;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.ControlPlane.Infrastructure.Services.Usage;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 병원 현장 Local Agent(향후 Windows 클라이언트)가 호출하는 API.
/// enroll을 제외한 모든 엔드포인트는 device credential 인증 + 활성 상태를 요구한다.
/// </summary>
[ApiController]
[Route("api/devices")]
public class DevicesController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _audit;
    private readonly IEntitlementIssuer _entitlementIssuer;
    private readonly IUsageAlertService _usageAlertService;
    private readonly ControlPlaneOptions _options;
    private readonly ILogger<DevicesController> _logger;

    public DevicesController(
        ControlPlaneDbContext db,
        IAuditLogService audit,
        IEntitlementIssuer entitlementIssuer,
        IUsageAlertService usageAlertService,
        IOptions<ControlPlaneOptions> options,
        ILogger<DevicesController> logger)
    {
        _db = db;
        _audit = audit;
        _entitlementIssuer = entitlementIssuer;
        _usageAlertService = usageAlertService;
        _options = options.Value;
        _logger = logger;
    }

    [HttpPost("enroll")]
    [AllowAnonymous]
    public async Task<ActionResult<EnrollResponse>> Enroll([FromBody] EnrollRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EnrollmentToken) || string.IsNullOrWhiteSpace(request.Hostname))
        {
            return BadRequest(new { errorCode = HuboneErrorCodes.EnrollmentTokenInvalid, message = "enrollmentToken and hostname are required." });
        }

        if (!Enum.TryParse<DeviceType>(request.DeviceType, ignoreCase: true, out var deviceType))
        {
            return BadRequest(new { errorCode = HuboneErrorCodes.EnrollmentTokenInvalid, message = "Unknown deviceType." });
        }

        var tokenHash = SecretHasher.Hash(request.EnrollmentToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var token = await _db.EnrollmentTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);
        if (token is null)
        {
            _logger.LogWarning("Enroll rejected: token not found. errorCode={ErrorCode}", HuboneErrorCodes.EnrollmentTokenInvalid);
            return Unauthorized(new { errorCode = HuboneErrorCodes.EnrollmentTokenInvalid, message = "Enrollment token is invalid." });
        }

        if (token.IsUsed)
        {
            _logger.LogWarning("Enroll rejected: token {TokenId} already used. errorCode={ErrorCode}", token.Id, HuboneErrorCodes.EnrollmentTokenAlreadyUsed);
            return Conflict(new { errorCode = HuboneErrorCodes.EnrollmentTokenAlreadyUsed, message = "Enrollment token has already been used." });
        }

        if (token.IsExpired(DateTime.UtcNow))
        {
            _logger.LogWarning("Enroll rejected: token {TokenId} expired. errorCode={ErrorCode}", token.Id, HuboneErrorCodes.EnrollmentTokenExpired);
            return BadRequest(new { errorCode = HuboneErrorCodes.EnrollmentTokenExpired, message = "Enrollment token has expired." });
        }

        var credentialPlaintext = SecretHasher.GenerateSecret();
        var device = new Device
        {
            TenantId = token.TenantId,
            SiteId = token.SiteId,
            DeviceType = deviceType,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.Hostname : request.DisplayName,
            Hostname = request.Hostname,
            OsDescription = request.OsDescription,
            AgentVersion = request.AgentVersion,
            EnrollmentStatus = EnrollmentStatus.Active,
            CredentialHash = SecretHasher.Hash(credentialPlaintext),
            CredentialIssuedAtUtc = DateTime.UtcNow,
            RegisteredAtUtc = DateTime.UtcNow,
        };
        _db.Devices.Add(device);

        token.UsedAtUtc = DateTime.UtcNow;
        token.UsedByDeviceId = device.Id;

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await _audit.LogAsync(ActorType.Device, device.Id.ToString(), AuditActions.DeviceEnrolled, "Device", device.Id.ToString(),
            tenantId: device.TenantId, deviceId: device.Id, ct: ct);

        return Ok(new EnrollResponse
        {
            DeviceId = device.Id,
            TenantId = device.TenantId,
            SiteId = device.SiteId,
            DeviceCredential = credentialPlaintext,
            EnrollmentStatus = device.EnrollmentStatus.ToString(),
        });
    }

    [HttpPost("heartbeat")]
    [Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
    public async Task<ActionResult<HeartbeatResponse>> Heartbeat([FromBody] HeartbeatRequest request, CancellationToken ct)
    {
        var deviceId = CurrentDeviceId();
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null)
        {
            return Unauthorized();
        }

        if (!Enum.TryParse<HealthStatus>(request.HealthStatus, ignoreCase: true, out var healthStatus))
        {
            healthStatus = HealthStatus.Warning;
        }

        var heartbeat = new DeviceHeartbeat
        {
            DeviceId = device.Id,
            RecordedAtUtc = DateTime.UtcNow,
            HuboneServiceStatus = request.HuboneServiceStatus,
            PbxServiceStatus = request.PbxServiceStatus,
            DatabaseServiceStatus = request.DatabaseServiceStatus,
            DiskFreeBytes = request.DiskFreeBytes,
            MemoryAvailableBytes = request.MemoryAvailableBytes,
            UptimeSeconds = request.UptimeSeconds,
            AgentVersion = request.AgentVersion,
            AppVersion = request.AppVersion,
            HealthStatus = healthStatus,
            ErrorCodesJson = request.ErrorCodes is { Count: > 0 } ? JsonSerializer.Serialize(request.ErrorCodes) : null,
            UsageQueueLength = request.UsageQueueLength,
            UsageQueueOldestPendingAtUtc = request.UsageQueueOldestPendingAtUtc,
            UsageLastSyncSuccessAtUtc = request.UsageLastSyncSuccessAtUtc,
        };
        _db.DeviceHeartbeats.Add(heartbeat);

        device.LastSeenAtUtc = heartbeat.RecordedAtUtc;
        device.UpdatedAtUtc = heartbeat.RecordedAtUtc;
        if (!string.IsNullOrWhiteSpace(request.AgentVersion))
        {
            device.AgentVersion = request.AgentVersion;
        }
        if (!string.IsNullOrWhiteSpace(request.AppVersion))
        {
            device.CurrentAppVersion = request.AppVersion;
        }
        if (!string.IsNullOrWhiteSpace(request.ChartAppVersion))
        {
            device.CurrentChartAppVersion = request.ChartAppVersion;
        }

        await _db.SaveChangesAsync(ct);

        // 사용량 큐가 오래 동기화되지 않으면 운영자 알림 — 큐 자체가 없으면(값 null) 검사하지 않는다.
        if (request.UsageQueueLength is > 0 or null && request.UsageLastSyncSuccessAtUtc is not null)
        {
            await _usageAlertService.CheckQueueSyncStaleAsync(
                device.TenantId, device.Id, request.UsageLastSyncSuccessAtUtc,
                TimeSpan.FromHours(_options.UsageQueueSyncStaleHours), ct);
        }

        return Ok(new HeartbeatResponse { ServerTimeUtc = DateTime.UtcNow });
    }

    [HttpGet("entitlement")]
    [Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
    public async Task<IActionResult> GetEntitlement(CancellationToken ct)
    {
        var deviceId = CurrentDeviceId();
        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null)
        {
            return Unauthorized();
        }

        var signed = await _entitlementIssuer.IssueAsync(device, ct);
        return Ok(signed);
    }

    [HttpGet("config")]
    [Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
    public ActionResult<DeviceConfigResponse> GetConfig()
    {
        return Ok(new DeviceConfigResponse
        {
            ServerTimeUtc = DateTime.UtcNow,
            HeartbeatIntervalSeconds = _options.HeartbeatIntervalSeconds,
            EntitlementRefreshIntervalSeconds = _options.EntitlementRefreshIntervalSeconds,
            GracePeriodDays = _options.GracePeriodDays,
        });
    }

    private Guid CurrentDeviceId()
        => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.DeviceIdClaimType)!);
}
