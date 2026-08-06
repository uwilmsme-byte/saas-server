using Hubone.ControlPlane.Domain;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 시나리오 #17: 원격 조치는 shell에 임의 문자열을 넘기지 않는다 — RemoteActionCode가 정확히
/// 5개 값으로 고정된 enum이라는 사실 자체가 그 보장이다(문자열→shell 실행 경로가 존재하지 않는다).
/// 이 테스트는 향후 누군가 enum에 값을 몰래 추가하는 회귀를 막는 가드레일이다.
/// </summary>
public class RemoteActionAllowlistTests
{
    [Fact]
    public void RemoteActionCode_HasExactlyTheFiveApprovedValues()
    {
        var expected = new[]
        {
            "ServiceStatusRefresh", "HuboneServiceRestart", "HuboneLocalAgentRestart",
            "HuboneUpdaterRetryHealthCheck", "UpdatePlanCheck",
        };

        var actual = Enum.GetNames<RemoteActionCode>();

        Assert.Equal(expected.OrderBy(x => x), actual.OrderBy(x => x));
    }
}
