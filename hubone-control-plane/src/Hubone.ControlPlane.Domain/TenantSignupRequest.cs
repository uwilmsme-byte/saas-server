namespace Hubone.ControlPlane.Domain;

/// <summary>
/// 공개 가입 신청 페이지(wwwroot/signup/)에서 접수된 요청. 이 레코드만으로는 아무 것도 활성화되지
/// 않는다 — 운영자가 Admin 콘솔에서 승인해야만 Tenant/Site/enrollment token이 만들어진다
/// (셀프서비스처럼 보이지만 실제로는 "신청 접수 자동화"이지 "가입 자동화"가 아니다. 아무나 임의로
/// tenant를 만들 수 있게 하는 완전 자동 가입은 이번 단계 범위 밖 — README 참고).
/// </summary>
public class TenantSignupRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string ClinicName { get; set; }
    public required string ContactName { get; set; }
    public required string ContactEmail { get; set; }
    public string? ContactPhone { get; set; }

    /// <summary>지점 수, 희망 시작일 등 자유 기재. 신청자가 입력하는 값이라 운영자가 직접 검토 후 신뢰한다.</summary>
    public string? Message { get; set; }

    public TenantSignupStatus Status { get; set; } = TenantSignupStatus.Pending;

    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewedBy { get; set; }
    public string? RejectionReason { get; set; }

    /// <summary>승인 시 만들어진 Tenant. 이 값이 채워져 있으면 이미 승인 처리된 것이다.</summary>
    public Guid? ResultingTenantId { get; set; }
    public Guid? ResultingSiteId { get; set; }

    /// <summary>제출한 클라이언트의 IP 원문이 아니라 해시만 남긴다 — 남용/스팸 패턴 파악용, 개인정보 최소화.</summary>
    public string? SubmitterIpHash { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
