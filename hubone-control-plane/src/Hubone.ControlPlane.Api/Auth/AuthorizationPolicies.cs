namespace Hubone.ControlPlane.Api.Auth;

public static class AuthorizationPolicies
{
    /// <summary>device credential은 유효하지만 EnrollmentStatus != Active인 장비(예: Revoked)를 걸러낸다.</summary>
    public const string ActiveDeviceOnly = "ActiveDeviceOnly";
}
