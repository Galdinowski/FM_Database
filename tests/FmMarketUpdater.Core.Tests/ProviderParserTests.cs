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
        identity.Source.Should().Be(FootballSources.ApiFootball);
        identity.ExternalPlayerId.Should().Be("42");
        identity.FmPlayerShortId.Should().Be(48043873);
        identity.DisplayName.Should().Be("Kolomuani");
    }

    [Fact]
    public void Bind_RequiresExternalId()
    {
        var act = () => PlayerIdentityBinder.Bind("sportmonks", null, null, 1, null);
        act.Should().Throw<InvalidOperationException>().WithMessage("*externalPlayerId*");
    }

    [Fact]
    public void Bind_RejectsNonPositiveFmId()
    {
        var act = () => PlayerIdentityBinder.Bind("api-football", "1", null, 0, "X");
        act.Should().Throw<InvalidOperationException>().WithMessage("*Unique ID*");
    }
}

public class FootballDataRouterTests
{
    [Fact]
    public void Resolve_UsesDefaultConfiguredSource()
    {
        var router = new FootballDataRouter(
        [
            new RouterFakeProvider(FootballSources.ApiFootball, configured: false),
            new RouterFakeProvider(FootballSources.Sportmonks, configured: true)
        ]);

        router.DefaultSource.Should().Be(FootballSources.Sportmonks);
        router.Resolve(null).Source.Should().Be(FootballSources.Sportmonks);
        router.Resolve("sportmonks").Source.Should().Be(FootballSources.Sportmonks);
    }

    [Fact]
    public void Resolve_UnknownSource_Throws()
    {
        var router = new FootballDataRouter([new RouterFakeProvider(FootballSources.ApiFootball, true)]);
        var act = () => router.Resolve("odds-api");
        act.Should().Throw<InvalidOperationException>().WithMessage("*desconhecida*");
    }

    [Fact]
    public void Resolve_UnconfiguredSource_ThrowsMissingConfig()
    {
        var router = new FootballDataRouter([new RouterFakeProvider(FootballSources.ApiFootball, configured: false)]);
        var act = () => router.Resolve("api-football");
        act.Should().Throw<InvalidOperationException>().WithMessage("missing");
    }

    [Fact]
    public void Describe_ListsPreferredOrder()
    {
        var router = new FootballDataRouter(
        [
            new RouterFakeProvider(FootballSources.Transfermarkt, true),
            new RouterFakeProvider(FootballSources.ApiFootball, true)
        ]);

        router.Describe().Select(x => x.Source).Should().Equal(
            FootballSources.ApiFootball,
            FootballSources.Transfermarkt);
    }

    private sealed class RouterFakeProvider : IFootballDataProvider
    {
        public RouterFakeProvider(string source, bool configured)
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

        var move = provider.ParseTransfers(doc.RootElement).Should().ContainSingle().Subject;
        move.Source.Should().Be(FootballSources.ApiFootball);
        move.PlayerExternalId.Should().Be("276");
        move.To!.Name.Should().Be("Paris Saint Germain");
        move.From!.ExternalId.Should().Be("541");
        move.Date.Should().Be(new DateOnly(2017, 8, 3));
    }

    [Fact]
    public void ApiFootball_ParsesSquadPlayerBirthAndNation()
    {
        var provider = new ApiFootballProvider(
            new HttpClient(),
            Options.Create(new ApiFootballOptions { ApiKey = "x" }),
            NullLogger<ApiFootballProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            [
              {
                "player": {
                  "id": 276,
                  "name": "Neymar",
                  "nationality": "Brazil",
                  "birth": { "date": "1992-02-05" }
                },
                "statistics": [{ "team": { "id": 85, "name": "Paris Saint Germain" } }]
              }
            ]
            """);

        var player = provider.ParseSquadPlayers(doc.RootElement).Should().ContainSingle().Subject;
        player.BirthDate.Should().Be(new DateOnly(1992, 2, 5));
        player.Nationality.Should().Be("Brazil");
        player.TeamId.Should().Be("85");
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

        var move = provider.ParseTransfers(doc.RootElement, null).Should().ContainSingle().Subject;
        move.Source.Should().Be(FootballSources.Sportmonks);
        move.PlayerExternalId.Should().Be("758");
        move.From!.Name.Should().Be("Rangers");
        move.To!.ExternalId.Should().Be("53");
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

        var move = provider.ParseTransfers(doc.RootElement).Should().ContainSingle().Subject;
        move.PlayerExternalId.Should().Be("1001");
        move.From!.Name.Should().Be("Club A");
        move.To!.ExternalId.Should().Be("20");
        move.Type.Should().Be("Owned Wholly");
        move.Date.Should().Be(new DateOnly(2024, 8, 1));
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

        var move = provider.ParsePlayerTransfers(doc.RootElement, "28003", "Lionel Messi").Should().ContainSingle().Subject;
        move.Source.Should().Be(FootballSources.Transfermarkt);
        move.PlayerExternalId.Should().Be("28003");
        move.From!.Name.Should().Be("FC Barcelona");
        move.To!.ExternalId.Should().Be("583");
        move.Date.Should().Be(new DateOnly(2021, 8, 10));
        move.Type.Should().Be("free transfer");
    }
}
