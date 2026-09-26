using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.ApiFootball;
using FmMarketUpdater.Core.Infrastructure.Bzzoiro;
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
        var act = () => PlayerIdentityBinder.Bind("bzzoiro", null, null, 1, null);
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
            new RouterFakeProvider(FootballSources.Bzzoiro, configured: true)
        ]);

        router.DefaultSource.Should().Be(FootballSources.Bzzoiro);
        router.Resolve(null).Source.Should().Be(FootballSources.Bzzoiro);
        router.Resolve("bzzoiro").Source.Should().Be(FootballSources.Bzzoiro);
    }

    [Fact]
    public void DefaultLatestSource_SkipsProvidersWithoutGlobalFeed()
    {
        var router = new FootballDataRouter(
        [
            new FakeFootballProvider(source: FootballSources.ApiFootball, supportsLatestTransfers: false),
            new FakeFootballProvider(source: FootballSources.Bzzoiro)
        ]);

        router.DefaultSource.Should().Be(FootballSources.ApiFootball);
        router.DefaultLatestSource.Should().Be(FootballSources.Bzzoiro);
    }

    [Fact]
    public void DefaultLatestSource_ThrowsWhenNoneHaveGlobalFeed()
    {
        var router = new FootballDataRouter(
            [new FakeFootballProvider(source: FootballSources.ApiFootball, supportsLatestTransfers: false)]);

        var act = () => router.DefaultLatestSource;
        act.Should().Throw<InvalidOperationException>().WithMessage("*feed global*");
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
        public bool SupportsLatestTransfers => false;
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

        public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken) =>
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

    [Fact]
    public void Bzzoiro_ParsesLatestTransfersEnvelope()
    {
        var provider = new BzzoiroProvider(
            new HttpClient(),
            Options.Create(new BzzoiroOptions { ApiToken = "x" }),
            NullLogger<BzzoiroProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            {
              "count": 1,
              "results": [
                {
                  "date": "2026-08-15",
                  "type": "permanent",
                  "player": { "id": 12994, "name": "Lionel Messi" },
                  "from_team": { "id": 1, "name": "Barcelona" },
                  "to_team": { "id": 2953, "name": "Inter Miami" },
                  "league": { "id": 8, "name": "MLS" }
                }
              ]
            }
            """);

        var move = provider.ParseTransfers(doc.RootElement).Should().ContainSingle().Subject;
        move.Source.Should().Be(FootballSources.Bzzoiro);
        move.PlayerExternalId.Should().Be("12994");
        move.PlayerName.Should().Be("Lionel Messi");
        move.From!.Name.Should().Be("Barcelona");
        move.To!.ExternalId.Should().Be("2953");
        move.Date.Should().Be(new DateOnly(2026, 8, 15));
        move.Type.Should().Be("permanent");
        move.LeagueName.Should().Be("MLS");
    }

    [Fact]
    public void Bzzoiro_ParsesFlatLiveTransferShape()
    {
        var provider = new BzzoiroProvider(
            new HttpClient(),
            Options.Create(new BzzoiroOptions { ApiToken = "x" }),
            NullLogger<BzzoiroProvider>.Instance);
        using var doc = JsonDocument.Parse(
            """
            {
              "count": 1,
              "results": [
                {
                  "transfer_date": "2026-09-09",
                  "transfer_type": 2,
                  "player": { "id": 63895, "name": "Andrei Ionica" },
                  "from_team_id": null,
                  "from_team_name": "",
                  "to_team_id": 368,
                  "to_team_name": "FC Dinamo Bucuresti",
                  "fee_eur": 0
                }
              ]
            }
            """);

        var move = provider.ParseTransfers(doc.RootElement).Should().ContainSingle().Subject;
        move.PlayerName.Should().Be("Andrei Ionica");
        move.Date.Should().Be(new DateOnly(2026, 9, 9));
        move.To!.ExternalId.Should().Be("368");
        move.From.Should().BeNull();
        move.LeagueName.Should().BeNull();
    }

    [Fact]
    public void Bzzoiro_ParsesFlatTransferAndSquadPlayer()
    {
        var provider = new BzzoiroProvider(
            new HttpClient(),
            Options.Create(new BzzoiroOptions { ApiToken = "x" }),
            NullLogger<BzzoiroProvider>.Instance);
        using var transfers = JsonDocument.Parse(
            """
            {
              "results": [
                {
                  "player_id": 42,
                  "player_name": "Test Player",
                  "from_team_id": 10,
                  "from_team_name": "Club A",
                  "to_team_id": 20,
                  "to_team_name": "Club B",
                  "date": "2026-09-01",
                  "fee_eur": 0
                }
              ]
            }
            """);
        using var squad = JsonDocument.Parse(
            """
            {
              "name": "Club B",
              "results": [
                {
                  "id": 42,
                  "name": "Test Player",
                  "date_of_birth": "1999-03-04",
                  "nationality": "Brazil",
                  "team_id": 20
                }
              ]
            }
            """);

        var move = provider.ParseTransfers(transfers.RootElement).Should().ContainSingle().Subject;
        move.PlayerExternalId.Should().Be("42");
        move.From!.ExternalId.Should().Be("10");
        move.To!.Name.Should().Be("Club B");
        move.Type.Should().Be("Transferência sem custo");

        var player = provider.ParsePlayers(squad.RootElement, "20", "Club B").Should().ContainSingle().Subject;
        player.BirthDate.Should().Be(new DateOnly(1999, 3, 4));
        player.Nationality.Should().Be("Brazil");
        player.TeamId.Should().Be("20");
        player.ContractUntil.Should().BeNull();
        player.AnnualWageEur.Should().BeNull();
    }

    [Fact]
    public void Bzzoiro_ReadsContractUntilAndAnnualWageFromThePlayerProfile()
    {
        var provider = new BzzoiroProvider(
            new HttpClient(),
            Options.Create(new BzzoiroOptions { ApiToken = "x" }),
            NullLogger<BzzoiroProvider>.Instance);
        using var listed = JsonDocument.Parse(
            """
            {
              "results": [{
                "id": 5821,
                "name": "Sandro Tonali",
                "contract_until": "2032-06-30",
                "wage_eur_annual": 10124400,
                "current_team": { "id": 50, "name": "Arsenal" }
              }]
            }
            """);

        var player = provider.ParsePlayers(listed.RootElement, null, null).Should().ContainSingle().Subject;

        player.ContractUntil.Should().Be(new DateOnly(2032, 6, 30));
        player.AnnualWageEur.Should().Be(10124400);
        player.TeamName.Should().Be("Arsenal");
        ContractWage.WeeklyFromAnnual(player.AnnualWageEur).Should().Be(194700);
        ContractWage.WeeklyFromAnnual(null).Should().BeNull();
        ContractWage.WeeklyFromAnnual(0).Should().BeNull();
    }
}
