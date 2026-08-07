using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 공개 가입 신청(/api/public/signup) → 운영자 검토/승인(/api/admin/signup-requests) 흐름.
/// 다른 테스트 클래스와 달리 IClassFixture(클래스 전체가 팩토리 하나를 공유)를 쓰지 않는다 —
/// /api/public/signup에는 IP당 5회/시간 rate limit이 걸려 있어서, 팩토리를 공유하면 이 클래스
/// 안의 여러 테스트가 같은 "IP" 파티션의 한도를 나눠 쓰게 되어 실행 순서에 따라 무관한 테스트가
/// 429로 실패하는 걸 실제로 겪었다. xUnit은 [Fact]마다 테스트 클래스 인스턴스를 새로 만들므로,
/// 생성자에서 매번 새 팩토리를 만들면(IDisposable로 정리) 테스트마다 완전히 격리된다.
/// </summary>
public class SignupTests : IDisposable
{
    private readonly ControlPlaneWebApplicationFactory _factory = new();
    public void Dispose() => _factory.Dispose();

    private static SubmitSignupRequest MakeRequest(string? suffix = null) => new()
    {
        ClinicName = $"테스트치과 {suffix ?? Guid.NewGuid().ToString("N")}",
        ContactName = "홍길동",
        ContactEmail = $"test-{Guid.NewGuid():N}@example.com",
        ContactPhone = "010-1234-5678",
        Message = "3개 지점, 다음 달 도입 희망",
    };

    [Fact]
    public async Task Submit_CreatesAPendingRequest_VisibleToAdmin()
    {
        var client = _factory.CreateClient();
        var body = MakeRequest();

        var resp = await client.PostAsJsonAsync("api/public/signup", body);
        resp.EnsureSuccessStatusCode();
        var result = (await resp.Content.ReadFromJsonAsync<SubmitSignupResponse>())!;

        var admin = _factory.CreateAdminClient();
        var getResp = await admin.GetAsync($"api/admin/signup-requests/{result.RequestId}");
        getResp.EnsureSuccessStatusCode();
        var request = (await getResp.Content.ReadFromJsonAsync<TenantSignupRequestResponse>())!;

        Assert.Equal(body.ClinicName, request.ClinicName);
        Assert.Equal("Pending", request.Status);
        Assert.Null(request.ResultingTenantId);
    }

    [Fact]
    public async Task Submit_MissingRequiredField_IsRejected()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("api/public/signup", new SubmitSignupRequest
        {
            ClinicName = "", ContactName = "홍길동", ContactEmail = "a@b.com",
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Submit_InvalidEmail_IsRejected()
    {
        var client = _factory.CreateClient();
        var body = MakeRequest();
        body.ContactEmail = "not-an-email";
        var resp = await client.PostAsJsonAsync("api/public/signup", body);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Submit_WithHoneypotFilled_LooksSuccessfulButCreatesNoRequest()
    {
        var client = _factory.CreateClient();
        var body = MakeRequest();
        body.Website = "http://spam.example.com"; // 허니팟 — 사람은 절대 채우지 않는 필드

        var resp = await client.PostAsJsonAsync("api/public/signup", body);
        resp.EnsureSuccessStatusCode(); // 봇에게는 성공한 것처럼 보여야 한다

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.False(await db.TenantSignupRequests.AnyAsync(r => r.ClinicName == body.ClinicName));
    }

    [Fact]
    public async Task Approve_CreatesTenantSiteAndEnrollmentToken()
    {
        var client = _factory.CreateClient();
        var body = MakeRequest();
        var submitResp = await client.PostAsJsonAsync("api/public/signup", body);
        var submitted = (await submitResp.Content.ReadFromJsonAsync<SubmitSignupResponse>())!;

        var admin = _factory.CreateAdminClient();
        var approveResp = await admin.PostAsync($"api/admin/signup-requests/{submitted.RequestId}/approve", content: null);
        approveResp.EnsureSuccessStatusCode();
        var approved = (await approveResp.Content.ReadFromJsonAsync<ApproveSignupResponse>())!;

        Assert.NotEqual(Guid.Empty, approved.TenantId);
        Assert.NotEqual(Guid.Empty, approved.SiteId);
        Assert.False(string.IsNullOrWhiteSpace(approved.EnrollmentToken));
        Assert.True(approved.EnrollmentTokenExpiresAtUtc > DateTime.UtcNow);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.True(await db.Tenants.AnyAsync(t => t.Id == approved.TenantId && t.Name == body.ClinicName));
        Assert.True(await db.Sites.AnyAsync(s => s.Id == approved.SiteId && s.TenantId == approved.TenantId));
        Assert.True(await db.EnrollmentTokens.AnyAsync(e => e.TenantId == approved.TenantId));

        // 승인된 요청은 재승인/재거부할 수 없다.
        var secondApprove = await admin.PostAsync($"api/admin/signup-requests/{submitted.RequestId}/approve", content: null);
        Assert.Equal(HttpStatusCode.Conflict, secondApprove.StatusCode);
    }

    [Fact]
    public async Task Reject_MarksRequestRejected_AndDoesNotCreateTenant()
    {
        var client = _factory.CreateClient();
        var body = MakeRequest();
        var submitResp = await client.PostAsJsonAsync("api/public/signup", body);
        var submitted = (await submitResp.Content.ReadFromJsonAsync<SubmitSignupResponse>())!;

        var admin = _factory.CreateAdminClient();
        var rejectResp = await admin.PostAsJsonAsync($"api/admin/signup-requests/{submitted.RequestId}/reject",
            new RejectSignupRequest { Reason = "중복 신청" });
        rejectResp.EnsureSuccessStatusCode();
        var rejected = (await rejectResp.Content.ReadFromJsonAsync<TenantSignupRequestResponse>())!;

        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal("중복 신청", rejected.RejectionReason);
        Assert.Null(rejected.ResultingTenantId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        Assert.False(await db.Tenants.AnyAsync(t => t.Name == body.ClinicName));
    }

    [Fact]
    public async Task AdminSignupEndpoints_RequireAdminAuth()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("api/admin/signup-requests");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Submit_IsRateLimitedPerIp()
    {
        // TestServer 요청은 같은 커넥션 정보를 공유하므로 IP 파티션이 하나로 뭉친다 —
        // PermitLimit(5)/hour를 넘기면 6번째부터 429가 나와야 한다.
        var client = _factory.CreateClient();

        HttpResponseMessage? last = null;
        for (var i = 0; i < 6; i++)
        {
            last = await client.PostAsJsonAsync("api/public/signup", MakeRequest($"rl{i}"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }
}
