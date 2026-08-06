namespace Hubone.ControlPlane.Domain.Support;

/// <summary>
/// 운영자가 특정 장비에 대해 만드는 진단 로그 요청. 병원 승인(Approved) 없이는 어떤 파일도
/// 수집·업로드되지 않는다 — 이 요구사항이 상태 전이 순서 자체로 강제된다.
/// </summary>
public class DiagnosticRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }
    public Guid DeviceId { get; set; }

    /// <summary>
    /// 연관된 사고/이슈 식별자. 이 코드베이스에는 아직 별도 DeviceIncident 엔터티가 없어
    /// 느슨한(비FK) 상관관계 값으로만 둔다 — README "가정" 절 참고.
    /// </summary>
    public Guid? IncidentId { get; set; }

    public required string RequestedByAdminId { get; set; }
    public required string ProfileCode { get; set; }
    public string? ReasonCode { get; set; }

    /// <summary>병원 승인 화면에 그대로 노출되는 문구. 환자정보를 절대 넣지 않는다(운영 규칙, 강제 검증은 아님).</summary>
    public string? MessageToClinic { get; set; }

    public DiagnosticRequestStatus Status { get; set; } = DiagnosticRequestStatus.Requested;

    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>기본 72시간 후 만료.</summary>
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddHours(72);

    public DateTime? ClinicDecisionAtUtc { get; set; }
    public string? ClinicDecisionBy { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? FailureCode { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public static readonly HashSet<DiagnosticRequestStatus> TerminalStatuses = new()
    {
        DiagnosticRequestStatus.Rejected, DiagnosticRequestStatus.Completed,
        DiagnosticRequestStatus.Expired, DiagnosticRequestStatus.Failed, DiagnosticRequestStatus.Cancelled,
    };

    public bool IsTerminal => TerminalStatuses.Contains(Status);
}
