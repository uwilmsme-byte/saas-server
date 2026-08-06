using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hubone.Shared.Updates;

/// <summary>ReleaseManifest의 결정적 직렬화 규약. 서명/검증 양쪽이 반드시 동일한 옵션을 써야 한다.</summary>
public static class ReleaseManifestJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static byte[] GetCanonicalBytes(ReleaseManifest manifest)
        => JsonSerializer.SerializeToUtf8Bytes(manifest, Options);

    public static string Serialize(ReleaseManifest manifest)
        => JsonSerializer.Serialize(manifest, Options);

    public static ReleaseManifest? Deserialize(string json)
        => JsonSerializer.Deserialize<ReleaseManifest>(json, Options);
}
