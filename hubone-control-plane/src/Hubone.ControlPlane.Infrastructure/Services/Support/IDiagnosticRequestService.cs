using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.Shared.Dto;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed record CreateDiagnosticRequestInput(
    Guid TenantId,
    Guid SiteId,
    Guid DeviceId,
    string RequestedByAdminId,
    string ProfileCode,
    string? ReasonCode,
    string? MessageToClinic,
    Guid? IncidentId);

/// <summary>
/// 진단 요청의 승인 게이팅 상태 머신을 소유한다. 병원 승인(Approved) 전에는 upload-url 발급도,
/// Completed 전이도 절대 허용하지 않는다 — 이 서비스가 그 순서를 강제하는 유일한 지점이다.
/// </summary>
public interface IDiagnosticRequestService
{
    Task<DiagnosticRequest> CreateAsync(CreateDiagnosticRequestInput input, CancellationToken ct = default);

    /// <summary>device가 자기 앞으로 온 미완료 요청을 폴링한다. 조회와 동시에 Requested→DeliveredToDevice 전이, 만료 스윕을 수행한다.</summary>
    Task<List<DiagnosticRequest>> GetPendingForDeviceAsync(Guid tenantId, Guid deviceId, CancellationToken ct = default);

    /// <summary>device(Local Agent)가 병원 승인/거부 등 상태 변화를 보고한다. 허용되지 않는 전이는 예외를 던진다.</summary>
    Task<DiagnosticRequest> ReportStatusAsync(
        Guid tenantId, Guid deviceId, Guid requestId, DiagnosticRequestStatus newStatus,
        string? decidedBy, string? rejectionReason, string? failureCode, CancellationToken ct = default);

    /// <summary>Approved 상태에서만 발급 가능 — 그 외 상태에서 호출하면 DiagnosticRequestInvalidStateException.</summary>
    Task<DiagnosticUploadUrlResponse> CreateUploadUrlAsync(
        Guid tenantId, Guid deviceId, Guid requestId, long expectedSizeBytes, CancellationToken ct = default);

    /// <summary>업로드 완료 보고. 체크섬을 서버가 재계산해 일치할 때만 번들을 Available로 전환한다.</summary>
    Task<DiagnosticCompleteResponse> CompleteAsync(
        Guid tenantId, Guid deviceId, Guid requestId, DiagnosticCompleteRequest request, CancellationToken ct = default);

    Task<DiagnosticRequest?> CancelAsync(Guid tenantId, Guid requestId, string cancelledBy, CancellationToken ct = default);

    /// <summary>만료 시각이 지난 미종결 요청을 Expired로 전이하고 알림을 낸다. 정리 워커/폴링 양쪽에서 호출된다.</summary>
    Task<int> ExpireStaleAsync(CancellationToken ct = default);

    Task<List<DiagnosticRequest>> ListAsync(Guid tenantId, Guid? deviceId, CancellationToken ct = default);
    Task<DiagnosticRequest?> GetAsync(Guid tenantId, Guid requestId, CancellationToken ct = default);
    Task<DiagnosticBundle?> GetBundleAsync(Guid tenantId, Guid requestId, CancellationToken ct = default);
}

public sealed class DiagnosticRequestNotFoundException : Exception
{
    public DiagnosticRequestNotFoundException(Guid requestId) : base($"Diagnostic request {requestId} not found.")
    {
    }
}

public sealed class DiagnosticProfileNotFoundException : Exception
{
    public DiagnosticProfileNotFoundException(string profileCode) : base($"Diagnostic profile '{profileCode}' not found or inactive.")
    {
    }
}

/// <summary>허용되지 않는 상태 전이 — 병원 승인 없이 수집/업로드로 넘어가려는 시도를 여기서 막는다.</summary>
public sealed class DiagnosticRequestInvalidStateException : Exception
{
    public DiagnosticRequestInvalidStateException(string message) : base(message)
    {
    }
}
