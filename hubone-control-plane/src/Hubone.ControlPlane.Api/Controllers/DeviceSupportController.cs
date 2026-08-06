using System.Security.Claims;
using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Services.Support;
using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// Local Agent가 폴링하는 진단/원격조치 Device API. 모든 조회·보고는 인증된 device의 claim에서
/// 얻은 (tenantId, deviceId)로만 스코프된다 — device는 자기 앞으로 온 요청만 볼 수 있다.
/// </summary>
[ApiController]
[Route("api/devices")]
[Authorize(AuthenticationSchemes = DeviceCredentialAuthenticationHandler.SchemeName, Policy = AuthorizationPolicies.ActiveDeviceOnly)]
public class DeviceSupportController : ControllerBase
{
    private readonly IDiagnosticRequestService _diagnostics;
    private readonly IRemoteActionService _remoteActions;

    public DeviceSupportController(IDiagnosticRequestService diagnostics, IRemoteActionService remoteActions)
    {
        _diagnostics = diagnostics;
        _remoteActions = remoteActions;
    }

    [HttpGet("support-requests")]
    public async Task<ActionResult<PendingSupportRequestsResponse>> GetPending(CancellationToken ct)
    {
        var diagnosticRequests = await _diagnostics.GetPendingForDeviceAsync(TenantId(), DeviceId(), ct);
        var remoteActions = await _remoteActions.GetPendingForDeviceAsync(TenantId(), DeviceId(), ct);

        return Ok(new PendingSupportRequestsResponse
        {
            DiagnosticRequests = diagnosticRequests.Select(r => new PendingDiagnosticRequestDto
            {
                RequestId = r.Id,
                ProfileCode = r.ProfileCode,
                ReasonCode = r.ReasonCode ?? string.Empty,
                MessageToClinic = r.MessageToClinic,
                RequestedAtUtc = r.RequestedAtUtc,
                ExpiresAtUtc = r.ExpiresAtUtc,
            }).ToList(),
            RemoteActions = remoteActions.Select(a => new PendingRemoteActionDto
            {
                ActionId = a.Id,
                ActionCode = a.ActionCode.ToString(),
                ParametersJson = a.ParametersJson,
                RequestedAtUtc = a.RequestedAtUtc,
                ExpiresAtUtc = a.ExpiresAtUtc,
            }).ToList(),
        });
    }

    [HttpPost("diagnostic-requests/{requestId:guid}/status")]
    public async Task<IActionResult> UpdateDiagnosticStatus(Guid requestId, [FromBody] DiagnosticRequestStatusUpdateRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<DiagnosticRequestStatus>(request.Status, out var status))
        {
            return BadRequest(new { errorCode = "UNKNOWN_STATUS" });
        }

        try
        {
            await _diagnostics.ReportStatusAsync(TenantId(), DeviceId(), requestId, status,
                request.DecidedBy, request.RejectionReason, request.FailureCode, ct);
            return NoContent();
        }
        catch (DiagnosticRequestNotFoundException)
        {
            return NotFound();
        }
        catch (DiagnosticRequestInvalidStateException ex)
        {
            return Conflict(new { errorCode = "INVALID_STATE_TRANSITION", message = ex.Message });
        }
    }

    [HttpPost("diagnostic-requests/{requestId:guid}/upload-url")]
    public async Task<ActionResult<DiagnosticUploadUrlResponse>> CreateUploadUrl(Guid requestId, [FromBody] DiagnosticUploadUrlRequest request, CancellationToken ct)
    {
        try
        {
            var response = await _diagnostics.CreateUploadUrlAsync(TenantId(), DeviceId(), requestId, request.ExpectedSizeBytes, ct);
            return Ok(response);
        }
        catch (DiagnosticRequestNotFoundException)
        {
            return NotFound();
        }
        catch (DiagnosticProfileNotFoundException)
        {
            return NotFound();
        }
        catch (DiagnosticRequestInvalidStateException ex)
        {
            // 승인 전(Approved 아님) 상태에서의 시도 — 4단계 핵심 안전장치가 여기서 걸린다.
            return Conflict(new { errorCode = "APPROVAL_REQUIRED", message = ex.Message });
        }
    }

    [HttpPost("diagnostic-requests/{requestId:guid}/complete")]
    public async Task<ActionResult<DiagnosticCompleteResponse>> CompleteDiagnostic(Guid requestId, [FromBody] DiagnosticCompleteRequest request, CancellationToken ct)
    {
        try
        {
            var response = await _diagnostics.CompleteAsync(TenantId(), DeviceId(), requestId, request, ct);
            return Ok(response);
        }
        catch (DiagnosticRequestNotFoundException)
        {
            return NotFound();
        }
        catch (DiagnosticRequestInvalidStateException ex)
        {
            return Conflict(new { errorCode = "INVALID_STATE_TRANSITION", message = ex.Message });
        }
    }

    [HttpPost("remote-actions/{actionId:guid}/status")]
    public async Task<IActionResult> UpdateRemoteActionStatus(Guid actionId, [FromBody] RemoteActionStatusUpdateRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<RemoteActionStatus>(request.Status, out var status))
        {
            return BadRequest(new { errorCode = "UNKNOWN_STATUS" });
        }

        try
        {
            await _remoteActions.ReportStatusAsync(TenantId(), DeviceId(), actionId, status,
                request.DecidedBy, request.RejectionReason, request.FailureCode, ct);
            return NoContent();
        }
        catch (RemoteActionNotFoundException)
        {
            return NotFound();
        }
        catch (RemoteActionInvalidStateException ex)
        {
            return Conflict(new { errorCode = "INVALID_STATE_TRANSITION", message = ex.Message });
        }
    }

    [HttpPost("remote-actions/{actionId:guid}/complete")]
    public async Task<ActionResult<RemoteActionCompleteResponse>> CompleteRemoteAction(Guid actionId, [FromBody] RemoteActionCompleteRequest request, CancellationToken ct)
    {
        try
        {
            var response = await _remoteActions.CompleteAsync(TenantId(), DeviceId(), actionId, request, ct);
            return Ok(response);
        }
        catch (RemoteActionNotFoundException)
        {
            return NotFound();
        }
        catch (RemoteActionInvalidStateException ex)
        {
            return Conflict(new { errorCode = "INVALID_STATE_TRANSITION", message = ex.Message });
        }
    }

    private Guid TenantId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.TenantIdClaimType)!);
    private Guid DeviceId() => Guid.Parse(User.FindFirstValue(DeviceCredentialAuthenticationHandler.DeviceIdClaimType)!);
}
