using System.Net;
using System.Net.Http.Json;
using Hubone.ControlPlane.Api.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>서비스 카탈로그/플랜 기본값/Rate Card 관리 API ("요금 정책" 화면이 쓰는 엔드포인트).</summary>
public class UsagePolicyAdminTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;
    public UsagePolicyAdminTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    // ── 서비스 카탈로그 ──

    [Fact]
    public async Task CreateCatalogEntry_ThenListIncludesIt()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.service.{Guid.NewGuid():N}";

        var createResp = await admin.PostAsJsonAsync("api/admin/usage-catalog", new CreateUsageCatalogEntryRequest
        {
            ServiceCode = code, DisplayName = "테스트 서비스", Unit = "count",
        });
        createResp.EnsureSuccessStatusCode();

        var listResp = await admin.GetAsync("api/admin/usage-catalog");
        var list = (await listResp.Content.ReadFromJsonAsync<List<UsageCatalogEntryResponse>>())!;
        Assert.Contains(list, e => e.ServiceCode == code && e.DisplayName == "테스트 서비스");
    }

    [Fact]
    public async Task CreateCatalogEntry_DuplicateServiceCode_Conflicts()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.service.{Guid.NewGuid():N}";
        var body = new CreateUsageCatalogEntryRequest { ServiceCode = code, DisplayName = "A", Unit = "count" };

        (await admin.PostAsJsonAsync("api/admin/usage-catalog", body)).EnsureSuccessStatusCode();
        var secondResp = await admin.PostAsJsonAsync("api/admin/usage-catalog", body);

        Assert.Equal(HttpStatusCode.Conflict, secondResp.StatusCode);
    }

    [Fact]
    public async Task CreateCatalogEntry_UnknownFeatureCode_IsRejected()
    {
        var admin = _factory.CreateAdminClient();
        var resp = await admin.PostAsJsonAsync("api/admin/usage-catalog", new CreateUsageCatalogEntryRequest
        {
            ServiceCode = $"test.service.{Guid.NewGuid():N}", DisplayName = "A", Unit = "count",
            RequiredFeatureCode = "not.a.real.feature",
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task UpdateCatalogEntry_ChangesReflectedInList()
    {
        var admin = _factory.CreateAdminClient();
        var code = $"test.service.{Guid.NewGuid():N}";
        await admin.PostAsJsonAsync("api/admin/usage-catalog", new CreateUsageCatalogEntryRequest
        {
            ServiceCode = code, DisplayName = "원래이름", Unit = "count",
        });

        var updateResp = await admin.PutAsJsonAsync($"api/admin/usage-catalog/{code}", new UpdateUsageCatalogEntryRequest
        {
            DisplayName = "바뀐이름", Unit = "count", IsMetered = true, DefaultEnabled = false, SupportsOfflineAllowance = true,
        });
        updateResp.EnsureSuccessStatusCode();
        var updated = (await updateResp.Content.ReadFromJsonAsync<UsageCatalogEntryResponse>())!;

        Assert.Equal("바뀐이름", updated.DisplayName);
        Assert.False(updated.DefaultEnabled);
        Assert.True(updated.SupportsOfflineAllowance);
    }

    [Fact]
    public async Task UpdateCatalogEntry_UnknownServiceCode_404()
    {
        var admin = _factory.CreateAdminClient();
        var resp = await admin.PutAsJsonAsync("api/admin/usage-catalog/does.not.exist", new UpdateUsageCatalogEntryRequest
        {
            DisplayName = "x", Unit = "count",
        });
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    // ── 플랜 기본값 ──

    [Fact]
    public async Task UpsertPlanAllowance_ThenGetReflectsIt()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);
        var planCode = $"test-plan-{Guid.NewGuid():N}";

        var putResp = await admin.PutAsJsonAsync($"api/admin/usage-plans/{planCode}/{serviceCode}", new UpsertUsagePlanAllowanceRequest
        {
            IncludedQuantity = 100, HardLimitQuantity = 200, OverageAllowed = true, OfflineEmergencyAllowance = 10,
        });
        putResp.EnsureSuccessStatusCode();

        var getResp = await admin.GetAsync($"api/admin/usage-plans/{planCode}");
        var list = (await getResp.Content.ReadFromJsonAsync<List<UsagePlanAllowanceResponse>>())!;
        var entry = Assert.Single(list, a => a.ServiceCode == serviceCode);
        Assert.Equal(100, entry.IncludedQuantity);
        Assert.Equal(200, entry.HardLimitQuantity);
        Assert.True(entry.OverageAllowed);
    }

    [Fact]
    public async Task UpsertPlanAllowance_HardLimitBelowIncluded_IsRejected()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);
        var planCode = $"test-plan-{Guid.NewGuid():N}";

        var resp = await admin.PutAsJsonAsync($"api/admin/usage-plans/{planCode}/{serviceCode}", new UpsertUsagePlanAllowanceRequest
        {
            IncludedQuantity = 500, HardLimitQuantity = 100,
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task UpsertPlanAllowance_UnknownServiceCode_IsRejected()
    {
        var admin = _factory.CreateAdminClient();
        var resp = await admin.PutAsJsonAsync($"api/admin/usage-plans/test-plan/does.not.exist", new UpsertUsagePlanAllowanceRequest
        {
            IncludedQuantity = 10,
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task DeletePlanAllowance_RemovesIt_AndIsIdempotent()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);
        var planCode = $"test-plan-{Guid.NewGuid():N}";
        await admin.PutAsJsonAsync($"api/admin/usage-plans/{planCode}/{serviceCode}", new UpsertUsagePlanAllowanceRequest { IncludedQuantity = 50 });

        var firstDelete = await admin.DeleteAsync($"api/admin/usage-plans/{planCode}/{serviceCode}");
        Assert.Equal(HttpStatusCode.NoContent, firstDelete.StatusCode);
        var secondDelete = await admin.DeleteAsync($"api/admin/usage-plans/{planCode}/{serviceCode}");
        Assert.Equal(HttpStatusCode.NoContent, secondDelete.StatusCode); // 이미 없어도 에러 아님

        var getResp = await admin.GetAsync($"api/admin/usage-plans/{planCode}");
        var list = (await getResp.Content.ReadFromJsonAsync<List<UsagePlanAllowanceResponse>>())!;
        Assert.DoesNotContain(list, a => a.ServiceCode == serviceCode);
    }

    // ── Rate Card ──

    [Fact]
    public async Task CreateRateCard_IsAlwaysDraft()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);

        var resp = await admin.PostAsJsonAsync("api/admin/rate-cards", new CreateRateCardRequest
        {
            Version = $"test-{Guid.NewGuid():N}",
            Items = new List<RateCardItemInput> { new() { ServiceCode = serviceCode, UnitPrice = 10 } },
        });
        resp.EnsureSuccessStatusCode();
        var card = (await resp.Content.ReadFromJsonAsync<RateCardResponse>())!;

        Assert.Equal("Draft", card.Status);
        Assert.Single(card.Items);
    }

    [Fact]
    public async Task CreateRateCard_UnknownServiceCode_IsRejected()
    {
        var admin = _factory.CreateAdminClient();
        var resp = await admin.PostAsJsonAsync("api/admin/rate-cards", new CreateRateCardRequest
        {
            Version = $"test-{Guid.NewGuid():N}",
            Items = new List<RateCardItemInput> { new() { ServiceCode = "does.not.exist", UnitPrice = 10 } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task CreateRateCard_DuplicateVersion_Conflicts()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);
        var version = $"test-{Guid.NewGuid():N}";
        var body = new CreateRateCardRequest { Version = version, Items = new List<RateCardItemInput> { new() { ServiceCode = serviceCode, UnitPrice = 5 } } };

        (await admin.PostAsJsonAsync("api/admin/rate-cards", body)).EnsureSuccessStatusCode();
        var secondResp = await admin.PostAsJsonAsync("api/admin/rate-cards", body);

        Assert.Equal(HttpStatusCode.Conflict, secondResp.StatusCode);
    }

    [Fact]
    public async Task ActivatingNewRateCard_RetiresThePreviouslyActiveOne()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);

        var firstCard = await CreateAndActivateRateCardAsync(admin, serviceCode);
        var secondCard = await CreateAndActivateRateCardAsync(admin, serviceCode);

        var firstAfter = (await (await admin.GetAsync($"api/admin/rate-cards/{firstCard.Id}")).Content.ReadFromJsonAsync<RateCardResponse>())!;
        var secondAfter = (await (await admin.GetAsync($"api/admin/rate-cards/{secondCard.Id}")).Content.ReadFromJsonAsync<RateCardResponse>())!;

        Assert.Equal("Retired", firstAfter.Status);
        Assert.Equal("Active", secondAfter.Status);

        var allCards = (await (await admin.GetAsync("api/admin/rate-cards")).Content.ReadFromJsonAsync<List<RateCardResponse>>())!;
        Assert.Single(allCards.Where(c => c.Status == "Active" && (c.Id == firstCard.Id || c.Id == secondCard.Id)));
    }

    [Fact]
    public async Task ActivateRetiredRateCard_IsRejected()
    {
        var admin = _factory.CreateAdminClient();
        var serviceCode = await CreateCatalogEntryAsync(admin);
        var card = await CreateAndActivateRateCardAsync(admin, serviceCode);

        await admin.PostAsync($"api/admin/rate-cards/{card.Id}/retire", content: null);
        var reactivateResp = await admin.PostAsync($"api/admin/rate-cards/{card.Id}/activate", content: null);

        Assert.Equal(HttpStatusCode.Conflict, reactivateResp.StatusCode);
    }

    private static async Task<string> CreateCatalogEntryAsync(HttpClient admin)
    {
        var code = $"test.service.{Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("api/admin/usage-catalog", new CreateUsageCatalogEntryRequest
        {
            ServiceCode = code, DisplayName = "테스트", Unit = "count",
        })).EnsureSuccessStatusCode();
        return code;
    }

    private static async Task<RateCardResponse> CreateAndActivateRateCardAsync(HttpClient admin, string serviceCode)
    {
        var createResp = await admin.PostAsJsonAsync("api/admin/rate-cards", new CreateRateCardRequest
        {
            Version = $"test-{Guid.NewGuid():N}",
            Items = new List<RateCardItemInput> { new() { ServiceCode = serviceCode, UnitPrice = 1 } },
        });
        createResp.EnsureSuccessStatusCode();
        var card = (await createResp.Content.ReadFromJsonAsync<RateCardResponse>())!;

        var activateResp = await admin.PostAsync($"api/admin/rate-cards/{card.Id}/activate", content: null);
        activateResp.EnsureSuccessStatusCode();
        return (await activateResp.Content.ReadFromJsonAsync<RateCardResponse>())!;
    }
}
