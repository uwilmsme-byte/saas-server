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

/// <summary>
/// 병원 포털(2단계 추가)이 자기 Tenant 데이터만 조회할 때 쓰는 헤더. Admin/Device 인증과 완전히 분리된다.
/// 초기에는 인증 UI가 없으므로 운영자가 발급한 키를 향후 HUBONE 설정 화면/포털이 직접 사용한다고 가정한다.
/// </summary>
public static class PortalAuthHeaders
{
    public const string TenantId = "X-Hubone-Portal-Tenant-Id";
    public const string ApiKey = "X-Hubone-Portal-Api-Key";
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
    public const string PortalAuthInvalid = "PORTAL_AUTH_INVALID";
    public const string UsageServiceCodeUnknown = "USAGE_SERVICE_CODE_UNKNOWN";
    public const string UsageAuthorizationNotFound = "USAGE_AUTHORIZATION_NOT_FOUND";
    public const string UsageQueuePersistenceFailure = "USAGE_QUEUE_PERSISTENCE_FAILURE";
    public const string UsageQueueSyncFailure = "USAGE_QUEUE_SYNC_FAILURE";
}
