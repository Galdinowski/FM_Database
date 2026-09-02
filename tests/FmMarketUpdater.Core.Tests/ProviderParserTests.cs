using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.ApiFootball;
using FmMarketUpdater.Core.Infrastructure.ISports;
using FmMarketUpdater.Core.Infrastructure.Sportmonks;
using FmMarketUpdater.Core.Infrastructure.Transfermarkt;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Tests;

public class PlayerIdentityBinderTests
{
    [Fact]
    public void Bind_LegacyApiFootballId_DefaultsSource()
    {
        var identity = PlayerIdentityBinder.Bind(null, null, 42, 48043873, "Kolomuani");
        Assert.Equal(FootballSources.ApiFootball, identity.Source);
        Assert.Equal("42", identity.ExternalPlayerId);
        Assert.Equal(48043873, identity.FmPlayerShortId);
    }

    [Fact]
    public void Bind_RequiresExternalId()
    {
        Assert.Throws<InvalidOperationException>(() =>
            PlayerIdentityBinder.Bind("sportmonks", null, null, 1, null));
    }
}

public class FootballDataRouterTests
{
    [Fact]
    public void Resolve_UsesDefaultConfiguredSource()
    {
        var router = new FootballDataRouter(
        [
            new FakeProvider(FootballSources.ApiFootball, configured: false),
            new FakeProvider(FootballSources.Sportmonks, configured: true)
        ]);

        Assert.Equal(FootballSources.Sportmonks, router.DefaultSource);
        Assert.Equal(FootballSources.Sportmonks, router.Resolve(null).Source);
        Assert.Equal(FootballSources.Sportmonks, router.Resolve("sportmonks").Source);
    }

    [Fact]
    public void Resolve_UnknownSource_Throws()
    {
        var router = new FootballDataRouter([new FakeProvider(FootballSources.ApiFootball, true)]);
        Assert.Throws<InvalidOperationException>(() => router.Resolve("odds-api"));
    }

    private sealed class FakeProvider : IFootballDataProvider
    {
        public FakeProvider(string source, bool configured)
        {
            Source = source;
            IsConfigured = configured;
        }

        public string Source { get; }
        public string DisplayName => Source;
        public bool OfficialApi => true;
        public bool IsConfigured { get; }
        public string FreeTierNote => "test";
        public IReadOnlyList<string> Endpoints => [];
        public string MissingConfigMessage => "missing";

        public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ExternalClub>>([]);

        public Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ExternalPlayer>>([]);

        public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ExternalPlayer>>([]);

        public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ExternalTransfer>>([]);

        public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ExternalTransfer>>([]);
    }
}

public class ProviderParserTests
{
    [Fact]
    public void ApiFootball_ParsesTransfers()
    {
        var provider = new ApiFootballProvider(
            new HttpClient(),
            Options.Create(new ApiFootballOptions { ApiKey = "x" }),
            NullLogger<ApiFootballProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            [
              {
                "player": { "id": 276, "name": "Neymar" },
                "transfers": [
                  {
                    "date": "2017-08-03",
                    "type": "N/A",
                    "teams": {
                      "in": { "id": 85, "name": "Paris Saint Germain" },
                      "out": { "id": 541, "name": "Barcelona" }
                    }
                  }
                ]
              }
            ]
            """);

        var transfers = provider.ParseTransfers(doc.RootElement);
        var move = Assert.Single(transfers);
        Assert.Equal(FootballSources.ApiFootball, move.Source);
        Assert.Equal("276", move.PlayerExternalId);
        Assert.Equal("Paris Saint Germain", move.To?.Name);
        Assert.Equal("541", move.From?.ExternalId);
        Assert.Equal(new DateOnly(2017, 8, 3), move.Date);
    }

    [Fact]
    public void Sportmonks_ParsesCompletedTransfer()
    {
        var provider = new SportmonksProvider(
            new HttpClient(),
            Options.Create(new SportmonksOptions { ApiToken = "x" }),
            NullLogger<SportmonksProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            {
              "data": [
                {
                  "player_id": 758,
                  "from_team_id": 62,
                  "to_team_id": 53,
                  "date": "2024-07-01",
                  "completed": true,
                  "player": { "id": 758, "display_name": "James Tavernier" },
                  "fromTeam": { "id": 62, "name": "Rangers" },
                  "toTeam": { "id": 53, "name": "Celtic" }
                }
              ]
            }
            """);

        var transfers = provider.ParseTransfers(doc.RootElement, null);
        var move = Assert.Single(transfers);
        Assert.Equal(FootballSources.Sportmonks, move.Source);
        Assert.Equal("758", move.PlayerExternalId);
        Assert.Equal("Rangers", move.From?.Name);
        Assert.Equal("53", move.To?.ExternalId);
    }

    [Fact]
    public void ISports_ParsesEnvelope()
    {
        var provider = new ISportsProvider(
            new HttpClient(),
            Options.Create(new ISportsOptions { ApiKey = "x" }),
            NullLogger<ISportsProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            {
              "code": 0,
              "message": "success",
              "data": [
                {
                  "playerId": "1001",
                  "playerName": "Test Player",
                  "fromTeamId": "10",
                  "fromTeam": "Club A",
                  "toTeamId": "20",
                  "toTeam": "Club B",
                  "transferTime": 1722470400,
                  "type": "Owned Wholly"
                }
              ]
            }
            """);

        var transfers = provider.ParseTransfers(doc.RootElement);
        var move = Assert.Single(transfers);
        Assert.Equal("1001", move.PlayerExternalId);
        Assert.Equal("Club A", move.From?.Name);
        Assert.Equal("20", move.To?.ExternalId);
        Assert.Equal("Owned Wholly", move.Type);
        Assert.Equal(new DateOnly(2024, 8, 1), move.Date);
    }

    [Fact]
    public void Transfermarkt_ParsesPlayerTransfers()
    {
        var provider = new TransfermarktProvider(
            new HttpClient(),
            Options.Create(new TransfermarktOptions { Enabled = true }),
            NullLogger<TransfermarktProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            {
              "id": "28003",
              "name": "Lionel Messi",
              "transfers": [
                {
                  "clubFrom": { "id": "131", "name": "FC Barcelona" },
                  "clubTo": { "id": "583", "name": "Paris Saint-Germain" },
                  "date": "Aug 10, 2021",
                  "upcoming": false,
                  "fee": "free transfer"
                }
              ]
            }
            """);

        var transfers = provider.ParsePlayerTransfers(doc.RootElement, "28003", "Lionel Messi");
        var move = Assert.Single(transfers);
        Assert.Equal(FootballSources.Transfermarkt, move.Source);
        Assert.Equal("28003", move.PlayerExternalId);
        Assert.Equal("FC Barcelona", move.From?.Name);
        Assert.Equal("583", move.To?.ExternalId);
        Assert.Equal(new DateOnly(2021, 8, 10), move.Date);
        Assert.Equal("free transfer", move.Type);
    }
}
