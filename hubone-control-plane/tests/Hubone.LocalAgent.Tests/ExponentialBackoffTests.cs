using Hubone.LocalAgent.Services;
using Xunit;

namespace Hubone.LocalAgent.Tests;

public class ExponentialBackoffTests
{
    [Fact]
    public void NextDelay_IncreasesOnRepeatedFailures()
    {
        var backoff = new ExponentialBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(900));

        var first = backoff.NextDelay();
        var second = backoff.NextDelay();
        var third = backoff.NextDelay();

        // 지터가 있어도 각 단계는 대략 2배씩 증가하는 추세를 보여야 한다 (하한을 널널하게 잡아 flake 방지).
        Assert.True(second.TotalMilliseconds > first.TotalMilliseconds * 1.3);
        Assert.True(third.TotalMilliseconds > second.TotalMilliseconds * 1.3);
    }

    [Fact]
    public void NextDelay_NeverExceedsConfiguredMax()
    {
        var backoff = new ExponentialBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60));

        TimeSpan last = TimeSpan.Zero;
        for (var i = 0; i < 20; i++)
        {
            last = backoff.NextDelay();
        }

        // ±20% 지터를 감안해도 max*1.2를 넘지 않아야 한다.
        Assert.True(last.TotalSeconds <= 72);
    }

    [Fact]
    public void Reset_BringsDelayBackToBaseline()
    {
        var backoff = new ExponentialBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(900));
        backoff.NextDelay();
        backoff.NextDelay();
        backoff.NextDelay();

        backoff.Reset();
        var afterReset = backoff.NextDelay();

        // 리셋 후 첫 지연은 base(10s) 근방이어야 한다 (지터 ±20%).
        Assert.InRange(afterReset.TotalSeconds, 7.5, 12.5);
    }
}
