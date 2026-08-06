using System.Net;
using System.Net.Http.Json;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.LocalAgent.Tests;

/// <summary>
/// 중앙 API에 대한 일시적 접속 실패가 예외로 명확히 드러나고(조용히 무시되지 않고),
/// 이후 재시도가 가능한 상태로 남는다는 것을 검증한다. 실제 backoff/루프 스케줄링은
/// AgentWorker가 담당하며 여기서는 ExponentialBackoffTests가 그 부분을 다룬다.
/// </summary>
public class ControlPlaneApiClientResilienceTests
{
    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses;

        public SequenceHandler(params Func<HttpResponseMessage>[] responses)
        {
            _responses = new Queue<Func<HttpResponseMessage>>(responses);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No more canned responses configured.");
            }
            return Task.FromResult(_responses.Dequeue()());
        }
    }

    [Fact]
    public async Task TransientFailure_ThrowsTypedException_AndDoesNotCorruptClientForNextAttempt()
    {
        var handler = new SequenceHandler(
            () => throw new HttpRequestException("simulated network outage"),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new HeartbeatResponse { ServerTimeUtc = DateTime.UtcNow }),
            });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://control-plane.invalid/") };
        var client = new ControlPlaneApiClient(httpClient, NullLogger<ControlPlaneApiClient>.Instance);

        var deviceId = Guid.NewGuid();

        // 1차 시도: 네트워크 예외가 그대로 전파된다 (조용히 삼켜지지 않음) — 호출부(AgentWorker)가 backoff로 재시도할 근거.
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SendHeartbeatAsync(deviceId, "cred", new HeartbeatRequest { HealthStatus = "Healthy" }, CancellationToken.None));

        // 2차 시도(재시도): 같은 client 인스턴스로 정상 응답을 받을 수 있어야 한다 — 상태가 깨지지 않았음을 증명.
        var response = await client.SendHeartbeatAsync(deviceId, "cred", new HeartbeatRequest { HealthStatus = "Healthy" }, CancellationToken.None);

        Assert.True(response.ServerTimeUtc > DateTime.MinValue);
    }

    [Fact]
    public async Task NonSuccessStatusCode_ThrowsControlPlaneApiExceptionWithDetails()
    {
        var handler = new SequenceHandler(
            () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("maintenance") });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://control-plane.invalid/") };
        var client = new ControlPlaneApiClient(httpClient, NullLogger<ControlPlaneApiClient>.Instance);

        var ex = await Assert.ThrowsAsync<ControlPlaneApiException>(
            () => client.SendHeartbeatAsync(Guid.NewGuid(), "cred", new HeartbeatRequest { HealthStatus = "Healthy" }, CancellationToken.None));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.Equal("heartbeat", ex.Operation);
    }
}
