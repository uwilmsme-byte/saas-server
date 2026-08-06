using System.Diagnostics;
using Hubone.Updater.Options;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

/// <summary>
/// 설정된 외부 스크립트(기본 /opt/hubone/shared/hooks/backup.sh)를 실행해 DB backup/schema
/// snapshot을 만든다. 이 스크립트의 내용(pg_dump든 다른 도구든)은 HUBONE 서버 배포판이 채운다 —
/// Updater는 "성공/실패"와 "백업 위치"만 알면 된다. stdout/stderr는 비밀값이 섞일 수 있어 로그에
/// 원문을 남기지 않는다(종료 코드만 기록).
/// </summary>
public sealed class ScriptDatabaseBackupService : IDatabaseBackupService
{
    private readonly UpdaterOptions _options;
    private readonly ILogger<ScriptDatabaseBackupService> _logger;

    public ScriptDatabaseBackupService(UpdaterOptions options, ILogger<ScriptDatabaseBackupService> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<BackupResult> BackupAsync(string label, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_options.BackupsDirectory);

        if (!File.Exists(_options.DatabaseBackupScriptPath))
        {
            _logger.LogError("Database backup script not found at {Path}.", _options.DatabaseBackupScriptPath);
            return new BackupResult(false, null, "BACKUP_SCRIPT_MISSING");
        }

        var backupPath = Path.Combine(_options.BackupsDirectory, $"{label}-{DateTime.UtcNow:yyyyMMddHHmmss}");

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _options.DatabaseBackupScriptPath,
                    ArgumentList = { backupPath },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                },
            };
            process.Start();
            await process.WaitForExitAsync(ct);

            // 비밀값 유출 방지를 위해 stdout/stderr 원문은 절대 로그에 남기지 않는다 — 종료 코드만.
            if (process.ExitCode != 0)
            {
                _logger.LogError("Database backup script exited with code {ExitCode}.", process.ExitCode);
                return new BackupResult(false, null, "BACKUP_SCRIPT_FAILED");
            }

            PruneOldBackups();
            return new BackupResult(true, backupPath, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database backup script threw an exception.");
            return new BackupResult(false, null, "BACKUP_SCRIPT_EXCEPTION");
        }
    }

    private void PruneOldBackups()
    {
        try
        {
            var entries = new DirectoryInfo(_options.BackupsDirectory).GetFileSystemInfos()
                .OrderByDescending(e => e.CreationTimeUtc)
                .ToList();

            var cutoff = DateTime.UtcNow.AddDays(-_options.BackupRetentionDays);
            foreach (var entry in entries.Skip(_options.BackupRetentionCount).Concat(entries.Where(e => e.CreationTimeUtc < cutoff)).Distinct())
            {
                if (entry is DirectoryInfo dir)
                {
                    dir.Delete(recursive: true);
                }
                else
                {
                    entry.Delete();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to prune old backups (non-fatal).");
        }
    }
}
