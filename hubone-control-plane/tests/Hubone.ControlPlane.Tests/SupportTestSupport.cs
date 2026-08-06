using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hubone.ControlPlane.Tests;

/// <summary>4단계(진단/원격조치) 테스트가 공유하는 셋업 헬퍼.</summary>
internal static class SupportTestSupport
{
    /// <summary>SeedData가 만드는 5개 기본 프로필과 별개로, 테스트 전용 프로필을 하나 만든다(다른 테스트와 충돌 방지).</summary>
    public static async Task<string> SeedDiagnosticProfileAsync(
        ControlPlaneWebApplicationFactory factory, long maxBundleSizeBytes = 50 * 1024 * 1024, int defaultRetentionDays = 7)
    {
        var profileCode = $"test.profile.{Guid.NewGuid():N}";
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        db.DiagnosticProfiles.Add(new DiagnosticProfile
        {
            ProfileCode = profileCode,
            DisplayName = "Test Profile",
            AllowedCollectorsJson = "[]",
            MaxBundleSizeBytes = maxBundleSizeBytes,
            DefaultRetentionDays = defaultRetentionDays,
            MaxRetentionDays = 30,
        });
        await db.SaveChangesAsync();
        return profileCode;
    }

    public static async Task<DiagnosticRequestResponse> CreateDiagnosticRequestAsync(
        HttpClient admin, Guid tenantId, Guid siteId, Guid deviceId, string profileCode)
    {
        var resp = await admin.PostAsJsonAsync($"api/admin/tenants/{tenantId}/diagnostics/requests", new CreateDiagnosticRequestRequest
        {
            SiteId = siteId,
            DeviceId = deviceId,
            ProfileCode = profileCode,
            ReasonCode = "test",
        });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<DiagnosticRequestResponse>())!;
    }

    public static async Task SetDiagnosticRequestStatusDirectlyAsync(ControlPlaneWebApplicationFactory factory, Guid requestId, DiagnosticRequestStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var request = await db.DiagnosticRequests.FirstAsync(r => r.Id == requestId);
        request.Status = status;
        await db.SaveChangesAsync();
    }
}
