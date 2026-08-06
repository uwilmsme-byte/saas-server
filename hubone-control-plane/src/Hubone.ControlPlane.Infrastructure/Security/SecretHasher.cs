using System.Security.Cryptography;
using System.Text;

namespace Hubone.ControlPlane.Infrastructure.Security;

/// <summary>
/// enrollment token / device credential 공용 해시·생성 유틸.
/// 원문은 절대 DB에 저장하지 않고, 이 클래스로 만든 해시만 저장한다.
/// </summary>
public static class SecretHasher
{
    /// <summary>원문 secret의 SHA-256 해시를 소문자 hex 문자열로 반환한다.</summary>
    public static string Hash(string secret)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>암호학적으로 안전한 난수 기반 URL-safe secret을 생성한다 (기본 32바이트 엔트로피).</summary>
    public static string GenerateSecret(int byteLength = 32)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
