namespace Hubone.ControlPlane.Api.Dto;

/// <summary>공개 가입 신청 페이지(wwwroot/signup/)가 보내는 요청.</summary>
public sealed class SubmitSignupRequest
{
    public required string ClinicName { get; set; }
    public required string ContactName { get; set; }
    public required string ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Message { get; set; }

    /// <summary>허니팟 — 사람 눈에는 안 보이는 필드. 값이 채워져 있으면 봇으로 간주하고 조용히 성공 응답만 준다.</summary>
    public string? Website { get; set; }
}

public sealed class SubmitSignupResponse
{
    public Guid RequestId { get; set; }
    public required string Message { get; set; }
}

public sealed class TenantSignupRequestResponse
{
    public Guid Id { get; set; }
    public required string ClinicName { get; set; }
    public required string ContactName { get; set; }
    public required string ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Message { get; set; }
    public required string Status { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewedBy { get; set; }
    public string? RejectionReason { get; set; }
    public Guid? ResultingTenantId { get; set; }
}

public sealed class RejectSignupRequest
{
    public required string Reason { get; set; }
}

/// <summary>승인 결과 — enrollment token 원문은 이 응답에서 딱 한 번만 노출된다(기존 토큰 발급 API와 동일한 원칙).</summary>
public sealed class ApproveSignupResponse
{
    public Guid RequestId { get; set; }
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }
    public required string EnrollmentToken { get; set; }
    public DateTime EnrollmentTokenExpiresAtUtc { get; set; }
}
