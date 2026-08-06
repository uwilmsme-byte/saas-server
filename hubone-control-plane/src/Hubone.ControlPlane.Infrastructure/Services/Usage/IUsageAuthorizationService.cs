using Hubone.ControlPlane.Domain.Usage;
using Hubone.Shared.Dto;
using Hubone.Shared.Usage;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public interface IUsageAuthorizationService
{
    Task<(UsageAuthorization Record, UsageAuthorizationResult Result)> AuthorizeAsync(
        Guid tenantId, Guid siteId, Guid deviceId, UsageAuthorizationRequest request, CancellationToken ct = default);

    Task<UsageCompletionResponse> CompleteAsync(
        Guid tenantId, Guid siteId, Guid deviceId, Guid authorizationId, UsageCompletionRequest request, CancellationToken ct = default);

    Task<UsageCompletionResponse> CancelAsync(
        Guid tenantId, Guid siteId, Guid deviceId, Guid authorizationId, string? reason, CancellationToken ct = default);
}

public sealed class UsageAuthorizationNotFoundException : Exception
{
    public UsageAuthorizationNotFoundException(Guid authorizationId) : base($"Usage authorization {authorizationId} not found for this tenant/device.")
    {
    }
}

public sealed class UsageServiceUnknownException : Exception
{
    public UsageServiceUnknownException(string serviceCode) : base($"Unknown usage service code '{serviceCode}'.")
    {
    }
}
