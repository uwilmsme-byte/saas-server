namespace Hubone.Updater.Abstractions;

/// <summary>
/// Asterisk의 현재 통화 수를 읽기 전용으로 조회한다. 설정 변경이나 강제 종료 기능은 없다.
/// </summary>
public interface ICallActivityChecker
{
    Task<int> GetActiveCallCountAsync(CancellationToken ct = default);
}
