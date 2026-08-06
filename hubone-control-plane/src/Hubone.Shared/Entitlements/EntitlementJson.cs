using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hubone.Shared.Entitlements;

/// <summary>
/// 서명 대상 payload를 결정적으로(바이트 단위로 동일하게) 직렬화하기 위한 공용 규약.
/// Api(서명 시)와 LocalAgent(검증 시)가 반드시 동일한 옵션을 사용해야 한다.
/// </summary>
public static class EntitlementJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>서명/검증 대상이 되는 canonical UTF-8 바이트.</summary>
    public static byte[] GetCanonicalBytes(EntitlementPayload payload)
        => JsonSerializer.SerializeToUtf8Bytes(payload, Options);

    public static string Serialize(EntitlementPayload payload)
        => JsonSerializer.Serialize(payload, Options);

    public static EntitlementPayload? Deserialize(string json)
        => JsonSerializer.Deserialize<EntitlementPayload>(json, Options);
}
