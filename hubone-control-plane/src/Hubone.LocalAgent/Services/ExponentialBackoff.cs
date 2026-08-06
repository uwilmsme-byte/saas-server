namespace Hubone.LocalAgent.Services;

/// <summary>중앙 API 접속 실패 시 사용하는 지수 백오프 카운터. 성공하면 Reset한다.</summary>
public sealed class ExponentialBackoff
{
    private readonly TimeSpan _baseDelay;
    private readonly TimeSpan _maxDelay;
    private int _failureCount;

    public ExponentialBackoff(TimeSpan baseDelay, TimeSpan maxDelay)
    {
        _baseDelay = baseDelay;
        _maxDelay = maxDelay;
    }

    public TimeSpan NextDelay()
    {
        _failureCount++;
        var factor = Math.Pow(2, Math.Min(_failureCount - 1, 10));
        var delayMs = Math.Min(_baseDelay.TotalMilliseconds * factor, _maxDelay.TotalMilliseconds);

        // ±20% jitter로 여러 장비가 동시에 재시도하며 몰리는 것을 완화한다.
        var jitter = 1.0 + (Random.Shared.NextDouble() * 0.4 - 0.2);
        return TimeSpan.FromMilliseconds(delayMs * jitter);
    }

    public void Reset() => _failureCount = 0;
}
