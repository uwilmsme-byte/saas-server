using Hubone.ControlPlane.Domain.Support;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

/// <summary>
/// 4단계 진단/원격조치 알림. UsageAlertService(2단계)/UpdateAlertService(3단계)와 같은 dedupe 패턴
/// (동일 (Tenant, AlertType, DedupeKey) 조합은 한 번만 발송) — 세부 구현은 이후 통합 검토 대상.
/// </summary>
public interface ISupportAlertService
{
    Task OnApprovalPendingTooLongAsync(DiagnosticRequest request, CancellationToken ct = default);
    Task OnApprovalPendingTooLongAsync(RemoteActionRequest action, CancellationToken ct = default);

    Task OnRequestExpiredAsync(DiagnosticRequest request, CancellationToken ct = default);
    Task OnRequestExpiredAsync(RemoteActionRequest action, CancellationToken ct = default);

    Task OnCollectionOrUploadFailedAsync(DiagnosticRequest request, string reasonCode, CancellationToken ct = default);
    Task OnChecksumVerificationFailedAsync(DiagnosticRequest request, CancellationToken ct = default);
    Task OnRetentionDeletionFailedAsync(DiagnosticBundle bundle, string reasonCode, CancellationToken ct = default);
    Task OnBundleSizeExceededAsync(DiagnosticRequest request, long actualSizeBytes, long maxSizeBytes, CancellationToken ct = default);
    Task OnRedactionViolationDetectedAsync(DiagnosticRequest request, string detailSafe, CancellationToken ct = default);

    Task OnRemoteActionExecutionFailedAsync(RemoteActionRequest action, string reasonCode, CancellationToken ct = default);

    /// <summary>같은 (Device, ActionCode)의 반복 실패를 사고 단위로 묶어 알린다.</summary>
    Task OnRemoteActionRepeatedFailureAsync(Guid tenantId, Guid deviceId, string actionCode, int failureCount, CancellationToken ct = default);
}
