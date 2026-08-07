namespace Hubone.ControlPlane.Infrastructure.Services;

public sealed record SubmitSignupInput(
    string ClinicName, string ContactName, string ContactEmail, string? ContactPhone, string? Message, string? SubmitterIpHash);

public sealed record ApprovedSignupResult(
    Domain.TenantSignupRequest Request, Domain.Tenant Tenant, Domain.Site Site, string EnrollmentToken, DateTime EnrollmentTokenExpiresAtUtc);

/// <summary>
/// 공개 가입 신청 페이지(wwwroot/signup/)와 Admin 콘솔의 검토 화면이 공유하는 서비스.
/// 승인(ApproveAsync) 전에는 Tenant/Site/enrollment token 중 어느 것도 만들어지지 않는다 —
/// "셀프서비스"는 신청 접수까지고, 실제 활성화는 항상 운영자 승인을 거친다.
/// </summary>
public interface ITenantSignupService
{
    Task<Domain.TenantSignupRequest> SubmitAsync(SubmitSignupInput input, CancellationToken ct = default);

    Task<List<Domain.TenantSignupRequest>> ListAsync(Domain.TenantSignupStatus? status, CancellationToken ct = default);

    Task<Domain.TenantSignupRequest?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tenant+Site 생성 + 첫 enrollment token 발급까지 한 번에 처리한다. 이미 검토된 요청이면 예외.</summary>
    Task<ApprovedSignupResult> ApproveAsync(Guid id, string reviewedBy, CancellationToken ct = default);

    Task<Domain.TenantSignupRequest> RejectAsync(Guid id, string reviewedBy, string reason, CancellationToken ct = default);
}

public sealed class SignupRequestNotFoundException : Exception
{
    public SignupRequestNotFoundException(Guid id) : base($"Tenant signup request {id} not found.")
    {
    }
}

public sealed class SignupRequestAlreadyReviewedException : Exception
{
    public SignupRequestAlreadyReviewedException(Guid id, Domain.TenantSignupStatus currentStatus)
        : base($"Tenant signup request {id} is already {currentStatus} — cannot review again.")
    {
    }
}
