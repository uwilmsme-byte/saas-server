namespace Hubone.Updater.Abstractions;

public interface IHealthChecker
{
    /// <summary>지정된 모든 endpoint가 timeout 안에 성공 응답(2xx)하는지 확인한다.</summary>
    Task<bool> CheckAllAsync(string baseUrl, IReadOnlyCollection<string> endpoints, TimeSpan timeout, CancellationToken ct = default);
}
