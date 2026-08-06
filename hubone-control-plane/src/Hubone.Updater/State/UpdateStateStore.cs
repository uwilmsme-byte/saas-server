using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.State;

/// <summary>
/// update-state.json을 항상 "임시 파일에 쓰고 rename" 방식으로 저장한다 — 쓰는 도중 전원이
/// 나가도 파일이 반쯤 쓰인 상태로 남지 않는다(기존 파일 그대로 있거나, 새 내용으로 완전히 바뀌어있거나).
/// </summary>
public sealed class UpdateStateStore
{
    private readonly string _path;
    private readonly ILogger<UpdateStateStore> _logger;
    private readonly object _lock = new();

    public UpdateStateStore(string path, ILogger<UpdateStateStore> logger)
    {
        _path = path;
        _logger = logger;
    }

    public UpdateState Load()
    {
        lock (_lock)
        {
            if (!File.Exists(_path))
            {
                return new UpdateState();
            }
            try
            {
                var json = File.ReadAllText(_path);
                return JsonSerializer.Deserialize<UpdateState>(json) ?? new UpdateState();
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                _logger.LogError(ex, "Failed to read update-state.json at {Path}; treating as Idle (no known state).", _path);
                return new UpdateState();
            }
        }
    }

    public void Save(UpdateState state)
    {
        state.UpdatedAtUtc = DateTime.UtcNow;

        lock (_lock)
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
            var tmpPath = _path + ".tmp";
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, _path, overwrite: true);
        }
    }
}
