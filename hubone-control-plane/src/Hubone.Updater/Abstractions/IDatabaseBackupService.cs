namespace Hubone.Updater.Abstractions;

public sealed record BackupResult(bool Success, string? BackupLocation, string? ErrorCodeSafe);

/// <summary>
/// DB backup/schema snapshot 실행을 추상화한다. 실제 어떤 DB 엔진을 쓰든(HUBONE 자체 backup 도구
/// 포함) 이 인터페이스 뒤에서 교체할 수 있다 — Updater는 pg_dump 등 특정 도구에 종속되지 않는다.
/// </summary>
public interface IDatabaseBackupService
{
    Task<BackupResult> BackupAsync(string label, CancellationToken ct = default);
}
