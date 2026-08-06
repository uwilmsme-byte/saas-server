namespace Hubone.Shared.Dto;

/// <summary>
/// Device support API(GET /api/devices/support-requests 등) 및 Local Agent 로컬(loopback)
/// support API(/local/support/*) 공용 계약. 병원 승인(AwaitingClinicApproval→Approved/Rejected)
/// 없이는 어떤 진단 요청도 수집 단계로 넘어가지 않는다 — 이 DTO 계약 자체가 그 순서를 강제한다
/// (수집 시작 API 자체가 존재하지 않고, upload-url/complete는 Approved 상태에서만 허용된다).
/// </summary>
public sealed class PendingDiagnosticRequestDto
{
    public Guid RequestId { get; set; }
    public required string ProfileCode { get; set; }
    public required string ReasonCode { get; set; }

    /// <summary>운영자가 병원에 보이는 짧은 메시지 — 환자정보를 담지 않는다(운영 규칙).</summary>
    public string? MessageToClinic { get; set; }

    public DateTime RequestedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public sealed class PendingRemoteActionDto
{
    public Guid ActionId { get; set; }

    /// <summary>RemoteActionCode 문자열 — 이 값이 5개 허용 목록 밖이면 애초에 레코드가 존재할 수 없다.</summary>
    public required string ActionCode { get; set; }

    public string? ParametersJson { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

/// <summary>
/// GET /api/devices/support-requests 및 GET /local/support/pending-requests 공용 응답.
/// Local UI는 이 고정 DTO만 그려야 한다 — 중앙이 보낸 임의 HTML을 렌더링하지 않는다.
/// </summary>
public sealed class PendingSupportRequestsResponse
{
    public List<PendingDiagnosticRequestDto> DiagnosticRequests { get; set; } = new();
    public List<PendingRemoteActionDto> RemoteActions { get; set; } = new();
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>POST /api/devices/diagnostic-requests/{id}/status. 병원 승인 결과를 중앙에 보고한다.</summary>
public sealed class DiagnosticRequestStatusUpdateRequest
{
    /// <summary>DiagnosticRequestStatus 문자열. Local Agent가 직접 Approved로 못 넣도록 서버가 전이표를 검증한다.</summary>
    public required string Status { get; set; }

    /// <summary>병원 승인/거부자 식별자(로컬 계정명 등) — 환자정보가 아닌 직원 식별값만.</summary>
    public string? DecidedBy { get; set; }
    public string? RejectionReason { get; set; }
    public string? FailureCode { get; set; }
}

/// <summary>POST /api/devices/diagnostic-requests/{id}/upload-url. Approved 상태에서만 발급된다.</summary>
public sealed class DiagnosticUploadUrlRequest
{
    public long ExpectedSizeBytes { get; set; }
}

public sealed class DiagnosticUploadUrlResponse
{
    public required string UploadUrl { get; set; }
    public required string StorageObjectKey { get; set; }
    public DateTime UploadUrlExpiresAtUtc { get; set; }
}

/// <summary>POST /api/devices/diagnostic-requests/{id}/complete. 업로드 완료 후 체크섬/매니페스트를 보고한다.</summary>
public sealed class DiagnosticCompleteRequest
{
    /// <summary>"Succeeded" | "Failed".</summary>
    public required string Outcome { get; set; }

    public string? StorageObjectKey { get; set; }
    public string? Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public string? RedactionPolicyVersion { get; set; }

    /// <summary>마스킹 종류별 횟수 집계만 담는다 — 원본 값은 절대 포함하지 않는다.</summary>
    public string? RedactionSummaryJson { get; set; }

    public string? BundleManifestJson { get; set; }
    public string? FailureCode { get; set; }
}

public sealed class DiagnosticCompleteResponse
{
    public Guid RequestId { get; set; }
    public required string Status { get; set; }
    public DateTime? RetentionUntilUtc { get; set; }
}

/// <summary>POST /api/devices/remote-actions/{id}/status. 병원 승인 결과를 중앙에 보고한다.</summary>
public sealed class RemoteActionStatusUpdateRequest
{
    /// <summary>RemoteActionStatus 문자열.</summary>
    public required string Status { get; set; }
    public string? DecidedBy { get; set; }
    public string? RejectionReason { get; set; }
    public string? FailureCode { get; set; }
}

/// <summary>POST /api/devices/remote-actions/{id}/complete. 5개 허용 액션 실행 결과만 보고한다.</summary>
public sealed class RemoteActionCompleteRequest
{
    /// <summary>"Succeeded" | "Failed".</summary>
    public required string Outcome { get; set; }

    /// <summary>구조화된 결과(JSON) — 예: 재시작 후 서비스 상태. 자유 텍스트 로그 원문을 넣지 않는다.</summary>
    public string? ResultJson { get; set; }

    public string? FailureCode { get; set; }
}

public sealed class RemoteActionCompleteResponse
{
    public Guid ActionId { get; set; }
    public required string Status { get; set; }
}

/// <summary>
/// Local UI(HUBONE 앱) → Local Agent 승인/거부 요청. Local UI는 승인자 식별값만 넘기고,
/// 상태 전이(AwaitingClinicApproval→Approved/Rejected)와 중앙 보고는 Local Agent가 책임진다.
/// </summary>
public sealed class LocalSupportDecisionRequest
{
    public required string DecidedBy { get; set; }
    public string? RejectionReason { get; set; }
}
