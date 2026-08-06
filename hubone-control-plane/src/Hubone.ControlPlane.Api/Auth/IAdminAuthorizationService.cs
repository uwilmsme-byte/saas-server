namespace Hubone.ControlPlane.Api.Auth;

/// <summary>
/// 운영자 API 인증 판단을 추상화한다. 초기 MVP는 단일 API key 비교로 구현하지만,
/// 이 인터페이스만 교체하면 향후 OAuth/관리자 계정 시스템으로 전환할 수 있다.
/// </summary>
public interface IAdminAuthorizationService
{
    Task<bool> IsAuthorizedAsync(string? providedApiKey, CancellationToken ct = default);
}
