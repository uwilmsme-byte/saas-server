namespace Hubone.Updater.Abstractions;

/// <summary>
/// "/opt/hubone" immutable release 디렉터리 구조를 다룬다. 실행 중인 current를 제자리에서
/// 절대 덮어쓰지 않는다 — 항상 releases/{version}에 완전히 준비한 뒤 symlink만 원자적으로 바꾼다.
/// </summary>
public interface IReleaseFileSystem
{
    bool ReleaseExists(string version);

    /// <summary>artifact(zip)를 staging/{version}에 압축 해제한다. current/shared는 건드리지 않는다.</summary>
    Task ExtractArchiveToStagingAsync(string version, Stream archiveStream, CancellationToken ct = default);

    /// <summary>검증이 끝난 staging/{version}을 releases/{version}으로 옮긴다(같은 파일시스템 내 rename, 원자적).</summary>
    void PromoteStagingToRelease(string version);

    /// <summary>current 심볼릭 링크가 가리키는 release 디렉터리 이름(버전). 없으면 null.</summary>
    string? GetCurrentVersion();

    /// <summary>previous 심볼릭 링크가 가리키는 release 디렉터리 이름(버전). 없으면 null.</summary>
    string? GetPreviousVersion();

    /// <summary>
    /// 현재 current를 previous로 보존하고, current를 releases/{newVersion}으로 원자적으로 전환한다.
    /// 전환 도중 전원이 나가도 최소한 "이전 심볼릭 링크가 그대로 남아있거나, 완전히 새 링크로 바뀌어있거나"
    /// 둘 중 하나만 관측된다(중간 상태 없음) — POSIX rename의 원자성에 의존한다.
    /// </summary>
    void SwitchCurrentTo(string newVersion);

    /// <summary>current를 지금의 previous가 가리키는 release로 되돌린다(rollback). previous는 바뀌지 않는다.</summary>
    void RevertCurrentToPrevious();

    long GetFreeDiskBytes();
}
