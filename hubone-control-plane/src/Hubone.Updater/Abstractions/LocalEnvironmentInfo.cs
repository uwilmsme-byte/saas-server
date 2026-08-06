using Hubone.Updater.Options;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

/// <summary>
/// {SharedDirectory}/db-schema-version 파일에서 정수 하나를 읽는다. HUBONE 앱이 자신의
/// migration을 적용할 때마다 이 파일을 갱신한다고 가정한다(README에 근거 기록, 이 리포지토리
/// 밖의 구현 사항).
/// </summary>
public sealed class LocalEnvironmentInfo : ILocalEnvironmentInfo
{
    private readonly string _schemaVersionFilePath;
    private readonly ILogger<LocalEnvironmentInfo> _logger;

    public LocalEnvironmentInfo(UpdaterOptions options, ILogger<LocalEnvironmentInfo> logger)
    {
        _schemaVersionFilePath = Path.Combine(options.SharedDirectory, "db-schema-version");
        _logger = logger;
    }

    public int GetDatabaseSchemaVersion()
    {
        try
        {
            if (File.Exists(_schemaVersionFilePath) && int.TryParse(File.ReadAllText(_schemaVersionFilePath).Trim(), out var version))
            {
                return version;
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to read DB schema version marker at {Path}.", _schemaVersionFilePath);
        }
        return 0;
    }
}
