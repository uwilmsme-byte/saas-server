namespace Hubone.Updater.Abstractions;

/// <summary>HUBONE 앱 자신의 로컬 DB schema 버전을 조회한다. 실제 값은 HUBONE 앱이 별도로 관리한다.</summary>
public interface ILocalEnvironmentInfo
{
    /// <summary>알 수 없으면 0 — 이 경우 schema 호환성 검사는 경고만 남기고 통과시킨다(과도한 차단 방지).</summary>
    int GetDatabaseSchemaVersion();
}
