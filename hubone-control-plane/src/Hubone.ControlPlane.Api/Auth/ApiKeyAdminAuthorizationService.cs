using System.Security.Cryptography;
using System.Text;
using Hubone.ControlPlane.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Auth;

/// <summary>development/초기 운영용 단일 API key 비교 구현. 향후 교체 대상.</summary>
public sealed class ApiKeyAdminAuthorizationService : IAdminAuthorizationService
{
    private readonly ControlPlaneOptions _options;

    public ApiKeyAdminAuthorizationService(IOptions<ControlPlaneOptions> options)
    {
        _options = options.Value;
    }

    public Task<bool> IsAuthorizedAsync(string? providedApiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(providedApiKey) || string.IsNullOrEmpty(_options.AdminApiKey))
        {
            return Task.FromResult(false);
        }

        var expected = Encoding.UTF8.GetBytes(_options.AdminApiKey);
        var provided = Encoding.UTF8.GetBytes(providedApiKey);

        // 길이가 달라도 타이밍 공격 방지를 위해 고정 길이 비교로 처리한다.
        if (expected.Length != provided.Length)
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(CryptographicOperations.FixedTimeEquals(expected, provided));
    }
}
