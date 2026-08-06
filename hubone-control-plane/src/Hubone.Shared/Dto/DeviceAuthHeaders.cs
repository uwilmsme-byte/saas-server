namespace Hubone.Shared.Dto;

/// <summary>Device API 인증에 사용하는 HTTP 헤더 이름. 운영자 API 인증과는 완전히 분리된 체계.</summary>
public static class DeviceAuthHeaders
{
    public const string DeviceId = "X-Hubone-Device-Id";
    public const string DeviceCredential = "X-Hubone-Device-Credential";
}

/// <summary>운영자 API 인증에 사용하는 헤더/스킴. 초기 MVP는 API key 방식.</summary>
public static class AdminAuthHeaders
{
    public const string ApiKey = "X-Hubone-Admin-Api-Key";
}

/// <summary>Local Agent/Api 공용 구조화 오류 코드. 새 실패 유형은 여기에 추가한다.</summary>
public static class HuboneErrorCodes
{
    public const string EnrollmentTokenInvalid = "ENROLLMENT_TOKEN_INVALID";
    public const string EnrollmentTokenExpired = "ENROLLMENT_TOKEN_EXPIRED";
    public const string EnrollmentTokenAlreadyUsed = "ENROLLMENT_TOKEN_ALREADY_USED";
    public const string DeviceCredentialInvalid = "DEVICE_CREDENTIAL_INVALID";
    public const string DeviceRevoked = "DEVICE_REVOKED";
    public const string EntitlementSignatureInvalid = "ENTITLEMENT_SIGNATURE_INVALID";
    public const string EntitlementCacheMissing = "ENTITLEMENT_CACHE_MISSING";
    public const string EntitlementCacheCorrupt = "ENTITLEMENT_CACHE_CORRUPT";
    public const string CentralApiUnreachable = "CENTRAL_API_UNREACHABLE";
    public const string AdminAuthInvalid = "ADMIN_AUTH_INVALID";
}
