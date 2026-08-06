using System.Security.Cryptography;
using System.Text;

namespace Hubone.Shared.Util;

/// <summary>
/// 같은 (namespace, name) 입력이면 항상 같은 Guid를 만든다. Local Agent가 authorizationId로부터
/// UsageEvent.EventId를 파생시켜, "/local/usage/report" 호출이 재시도로 여러 번 들어와도
/// 매번 같은 EventId가 생성되게 해 중앙 원장의 idempotency(EventId 유니크)와 자연스럽게 맞물리게 한다.
/// 암호학적 용도가 아니라 "결정적 유일 식별자 생성"이 목적이므로 SHA-256 앞 16바이트만 사용한다.
/// </summary>
public static class DeterministicGuid
{
    public static Guid FromName(string ns, string name)
    {
        var input = Encoding.UTF8.GetBytes($"{ns}:{name}");
        var hash = SHA256.HashData(input);
        return new Guid(hash[..16]);
    }
}
