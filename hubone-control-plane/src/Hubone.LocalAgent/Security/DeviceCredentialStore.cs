using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Security;

public sealed record DeviceCredentialRecord(Guid DeviceId, Guid TenantId, Guid SiteId, string Credential);

/// <summary>
/// device credential을 OS 권한이 제한된 파일에 저장/로드한다.
/// 이 파일의 내용(원문 credential)은 절대 로그에 출력하지 않는다.
/// </summary>
public sealed class DeviceCredentialStore
{
    private readonly string _path;
    private readonly ILogger<DeviceCredentialStore> _logger;

    public DeviceCredentialStore(string path, ILogger<DeviceCredentialStore> logger)
    {
        _path = path;
        _logger = logger;
    }

    public DeviceCredentialRecord? Load()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize<DeviceCredentialRecord>(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogError(ex, "Failed to read device credential file at {Path}. errorCode=CREDENTIAL_FILE_CORRUPT", _path);
            return null;
        }
    }

    public void Save(DeviceCredentialRecord record)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(record);
        var tmpPath = _path + ".tmp";
        File.WriteAllText(tmpPath, json);

        if (!OperatingSystem.IsWindows())
        {
            // 소유자만 읽고 쓸 수 있도록 제한 (rw-------).
            File.SetUnixFileMode(tmpPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(tmpPath, _path, overwrite: true);
        _logger.LogInformation("Device credential saved to {Path} (device {DeviceId}).", _path, record.DeviceId);
    }
}
