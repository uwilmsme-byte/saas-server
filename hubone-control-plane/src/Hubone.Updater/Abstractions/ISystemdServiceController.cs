namespace Hubone.Updater.Abstractions;

/// <summary>
/// hubone.service 제어를 추상화한다. Updater는 이 인터페이스로만 서비스를 건드리며,
/// 임의 shell 명령을 실행하지 않는다(systemctl stop/start/is-active/show 4가지 동작으로 제한).
/// </summary>
public interface ISystemdServiceController
{
    /// <summary>정상 종료(SIGTERM)를 요청하고 timeout 안에 inactive가 되는지 기다린다. 강제 kill은 하지 않는다.</summary>
    Task<bool> StopGracefullyAsync(string unitName, TimeSpan timeout, CancellationToken ct = default);

    Task StartAsync(string unitName, CancellationToken ct = default);

    Task<bool> IsActiveAsync(string unitName, CancellationToken ct = default);

    /// <summary>최근 관측 구간 동안의 재시작 횟수 — restart loop 감지용.</summary>
    Task<int> GetRecentRestartCountAsync(string unitName, CancellationToken ct = default);
}
