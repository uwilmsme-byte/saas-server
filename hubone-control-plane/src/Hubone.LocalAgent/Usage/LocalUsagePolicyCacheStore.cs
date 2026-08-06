using System.Text.Json;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Usage;

/// <summary>
/// 마지막으로 받은 usage policy(포함량/한도/오프라인 허용 여부) 캐시.
/// entitlement 캐시와 달리 서명하지 않는다 — 위변조되어도 피해가 offline emergency allowance
/// 판단에 국한되고(작은 한도, core.local_operations 무관), 온라인 시 항상 중앙이 재검증하기 때문이다.
/// </summary>
public sealed class LocalUsagePolicyCacheStore
{
    private readonly string _path;
    private readonly ILogger<LocalUsagePolicyCacheStore> _logger;

    public LocalUsagePolicyCacheStore(string path, ILogger<LocalUsagePolicyCacheStore> logger)
    {
        _path = path;
        _logger = logger;
    }

    public void Save(UsagePolicyResponse response)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(response);
        var tmpPath = _path + ".tmp";
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, _path, overwrite: true);
    }

    public UsagePolicyResponse? Load()
    {
        if (!File.Exists(_path))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<UsagePolicyResponse>(File.ReadAllText(_path));
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read cached usage policy at {Path}.", _path);
            return null;
        }
    }
}
