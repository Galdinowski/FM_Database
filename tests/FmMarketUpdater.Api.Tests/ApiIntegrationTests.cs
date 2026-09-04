using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Api.Tests;

public sealed class CatalogApiTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public CatalogApiTests(ApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Health_ReportsCatalogsAndUnconfiguredProviders()
    {
        var response = await _client.GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        root.GetProperty("status").GetString().Should().Be("ok");
        root.GetProperty("clubs").GetInt32().Should().BeGreaterThan(1000);
        root.GetProperty("nations").GetInt32().Should().BeGreaterThan(100);
        root.GetProperty("fmPlayers").GetInt32().Should().BeGreaterThanOrEqualTo(0);
        root.GetProperty("defaultSource").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("providers").EnumerateArray().Should().HaveCount(4);
    }

    [Fact]
    public async Task Clubs_FindsManchesterCity()
    {
        var clubs = await _client.GetFromJsonAsync<JsonElement>("/clubs?q=Manchester%20City");
        clubs.GetArrayLength().Should().BeGreaterThan(0);
        clubs[0].GetProperty("shortId").GetInt64().Should().Be(679);
    }

    [Fact]
    public async Task CatalogPlayers_UpsertAndSearch()
    {
        var post = await _client.PostAsJsonAsync("/catalog/players", new
        {
            players = new[]
            {
                new { shortId = 48043873, name = "Neymar", birthDate = "1992-02-05", nationality = "Brazil", clubShortId = 868, position = "AM" }
            }
        });
        post.StatusCode.Should().Be(HttpStatusCode.OK);

        var found = await _client.GetFromJsonAsync<JsonElement>("/catalog/players?q=Neymar");
        found.GetArrayLength().Should().Be(1);
        found[0].GetProperty("shortId").GetInt64().Should().Be(48043873);
    }

    [Fact]
    public async Task CatalogPlayers_EmptyBody_IsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/catalog/players", new { players = Array.Empty<object>() });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Paths_And_Metrics_AreReachable()
    {
        var paths = await _client.GetAsync("/paths");
        paths.StatusCode.Should().Be(HttpStatusCode.OK);
        var metrics = await _client.GetAsync("/metrics");
        metrics.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

public sealed class IdentityAndExportApiTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public IdentityAndExportApiTests(ApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Identities_CreateListAndDelete()
    {
        var created = await _client.PostAsJsonAsync("/identities", new
        {
            source = FootballSources.ApiFootball,
            externalPlayerId = "276",
            fmPlayerShortId = 48043873,
            displayName = "Neymar"
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK);

        var list = await _client.GetFromJsonAsync<JsonElement>("/identities");
        list.EnumerateArray().Should().Contain(item => item.GetProperty("externalPlayerId").GetString() == "276");

        var deleted = await _client.DeleteAsync($"/identities/{FootballSources.ApiFootball}/276");
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.DeleteAsync($"/identities/{FootballSources.ApiFootball}/276")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ExportXml_ReturnsPgeDocument()
    {
        var response = await _client.PostAsJsonAsync("/export/xml", new
        {
            changes = new[]
            {
                new { fmPlayerId = 48043873L, fromClubId = 868L, toClubId = 679L }
            }
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/xml");
        var xml = await response.Content.ReadAsStringAsync();
        xml.Should().Contain("206346863356221281").And.Contain("orvs\" value=\"2620\"");
    }

    [Fact]
    public async Task ExportXml_NegativeId_IsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/export/xml", new
        {
            changes = new[]
            {
                new { fmPlayerId = -1L, fromClubId = 868L, toClubId = 679L }
            }
        });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Sync_WithoutProvider_IsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/sync/transfers", new { teamId = "50" });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().Contain("provider");
    }

    [Fact]
    public async Task ExportFromTransfers_WithoutIds_IsBadRequest()
    {
        var response = await _client.PostAsJsonAsync("/export/from-transfers", new { source = "api-football" });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}

public sealed class ReviewFlowApiTests : IDisposable
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public ReviewFlowApiTests()
    {
        _factory = new ApiFactory { Provider = new StubFootballProvider() };
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task SyncConfirmExport_OnlyConfirmedEntersXml()
    {
        var catalog = await _client.PostAsJsonAsync("/catalog/players", new
        {
            players = new[]
            {
                new { shortId = 48043873, name = "Neymar", birthDate = "1992-02-05", nationality = "Brazil", clubShortId = 868, position = "AM" }
            }
        });
        catalog.StatusCode.Should().Be(HttpStatusCode.OK);

        var sync = await _client.PostAsJsonAsync("/sync/transfers", new { source = FootballSources.ApiFootball, teamId = "85" });
        sync.StatusCode.Should().Be(HttpStatusCode.OK);
        var synced = await sync.Content.ReadFromJsonAsync<JsonElement>();
        synced.GetProperty("count").GetInt32().Should().Be(1);
        var item = synced.GetProperty("items")[0];
        item.GetProperty("matchStatus").GetString().Should().Be(nameof(MatchStatus.ReviewRequired));
        item.GetProperty("fmPlayerId").GetInt64().Should().Be(48043873);
        item.TryGetProperty("willExport", out _).Should().BeFalse();
        var matchKey = item.GetProperty("matchKey").GetString();
        matchKey.Should().NotBeNullOrWhiteSpace();

        var before = await _client.PostAsJsonAsync("/export/confirmed", new { source = FootballSources.ApiFootball, scopeKind = "team", scopeId = "85" });
        before.StatusCode.Should().Be(HttpStatusCode.OK);
        var beforeBody = await before.Content.ReadFromJsonAsync<JsonElement>();
        beforeBody.GetProperty("exported").GetInt32().Should().Be(0);
        beforeBody.GetProperty("xml").ValueKind.Should().Be(JsonValueKind.Null);

        var confirm = await _client.PostAsJsonAsync("/matches/confirm", new { matchKey });
        confirm.StatusCode.Should().Be(HttpStatusCode.OK);
        (await confirm.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("matchStatus").GetString()
            .Should().Be(nameof(MatchStatus.Confirmed));

        var after = await _client.PostAsJsonAsync("/export/confirmed", new { source = FootballSources.ApiFootball, scopeKind = "team", scopeId = "85" });
        after.StatusCode.Should().Be(HttpStatusCode.OK);
        var exported = await after.Content.ReadFromJsonAsync<JsonElement>();
        exported.GetProperty("exported").GetInt32().Should().Be(1);
        exported.GetProperty("xml").GetString().Should().Contain("206346863356221281");
        exported.GetProperty("items")[0].GetProperty("willExport").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Reject_KeepsMatchOutOfXml()
    {
        await _client.PostAsJsonAsync("/catalog/players", new
        {
            players = new[]
            {
                new { shortId = 48043873, name = "Neymar", birthDate = "1992-02-05", nationality = "Brazil", clubShortId = 868, position = "AM" }
            }
        });
        var sync = await _client.PostAsJsonAsync("/sync/transfers", new { source = FootballSources.ApiFootball, teamId = "85" });
        var matchKey = (await sync.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("matchKey").GetString();

        var reject = await _client.PostAsJsonAsync("/matches/reject", new { matchKey });
        reject.StatusCode.Should().Be(HttpStatusCode.OK);

        var exported = await _client.PostAsJsonAsync("/export/confirmed", new { source = FootballSources.ApiFootball });
        (await exported.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("exported").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Providers_ListsStubAsConfigured()
    {
        var payload = await _client.GetFromJsonAsync<JsonElement>("/providers");
        payload.GetProperty("defaultSource").GetString().Should().Be(FootballSources.ApiFootball);
        payload.GetProperty("providers").EnumerateArray()
            .Should().Contain(p => p.GetProperty("source").GetString() == FootballSources.ApiFootball
                                   && p.GetProperty("configured").GetBoolean());
    }

    [Fact]
    public async Task Teams_UsesStub()
    {
        var teams = await _client.GetFromJsonAsync<JsonElement>("/teams?source=api-football&q=City");
        teams[0].GetProperty("name").GetString().Should().Be("Manchester City");
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
