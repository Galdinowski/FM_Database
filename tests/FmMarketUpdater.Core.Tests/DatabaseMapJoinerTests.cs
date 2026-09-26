using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using Microsoft.Extensions.Logging.Abstractions;

namespace FmMarketUpdater.Core.Tests;

public class DatabaseMapJoinerTests
{
    [Fact]
    public void Unique_name_and_resolved_clubs_become_editor_xml()
    {
        var players = new[]
        {
            new FmMappedPlayer(85139014, "Kylian", "Mbappé", ".?AVACTUAL_PLAYER@db@@"),
            new FmMappedPlayer(1, "David", "Silva", ".?AVACTUAL_PLAYER@db@@"),
            new FmMappedPlayer(2, "David", "Silva", ".?AVACTUAL_PLAYER@db@@"),
            new FmMappedPlayer(3, "", "", ".?AVVIRTUAL_PLAYER@db@@")
        };
        var transfers = new[]
        {
            Move("Kylian Mbappé", "Paris Saint-Germain", "Real Madrid", new DateOnly(2024, 7, 1)),
            Move("David Silva", "Real Madrid", "Paris Saint-Germain", new DateOnly(2024, 7, 2)),
            Move("Unknown Player", "Real Madrid", "Paris Saint-Germain", new DateOnly(2024, 7, 3))
        };

        var join = DatabaseMapJoiner.Join(players, transfers, EuropeanClubs());
        var xml = new EditorXmlExporter().ExportClubChanges(join.Changes, new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.Zero));

        join.PlayersNamed.Should().Be(3);
        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(85139014);
        join.Ambiguous.Should().Be(1);
        join.Unmatched.Should().Be(1);
        xml.Should().Contain("db_unique_id");
        xml.Should().Contain(FmId.FromShort(85139014).LongId.ToString());
        xml.Should().Contain("<record>");
    }

    [Fact]
    public void Same_player_keeps_the_latest_transfer()
    {
        var players = new[] { new FmMappedPlayer(10, "Erling", "Haaland", ".?AVACTUAL_PLAYER@db@@") };
        var transfers = new[]
        {
            Move("Erling Haaland", "Borussia Dortmund", "Manchester City", new DateOnly(2022, 7, 1)),
            Move("Erling Haaland", "Manchester City", "Real Madrid", new DateOnly(2026, 7, 1))
        };

        var join = DatabaseMapJoiner.Join(players, transfers, EuropeanClubs());

        join.Changes.Should().ContainSingle();
        join.Changes[0].ToClub.ShortId.Should().Be(1736);
        join.Rows.Should().Contain(row => row.Outcome == "já coberto por transferência mais recente" && row.Date == new DateOnly(2022, 7, 1));
    }

    private static ExternalTransfer Move(string player, string from, string to, DateOnly date) =>
        new("bzzoiro", player, player, date, "transfer", new ExternalClub("bzzoiro", from, from), new ExternalClub("bzzoiro", to, to));

    private static FmMappedClub[] EuropeanClubs() =>
    [
        Club(1118, "Paris Saint-Germain"),
        Club(1736, "Real Madrid"),
        Club(679, "Manchester City"),
        Club(157, "Borussia Dortmund")
    ];

    private static FmMappedClub Club(long uid, string name) => new(uid, name, name);

    [Fact]
    public void Loaded_short_name_maps_sao_paulo_to_the_playable_uid()
    {
        var players = new[] { new FmMappedPlayer(9, "Aurelio", "Buta", ".?AVACTUAL_PLAYER@db@@") };
        var clubs = new[]
        {
            new FmMappedClub(1, "Royal Antwerp", "Antwerp", 6200),
            new FmMappedClub(337, "São Paulo FC", "São Paulo", 7500),
            new FmMappedClub(2000211203, "São Paulo FC", "São Paulo", 4200, true),
            new FmMappedClub(19295784, "São Paulo Football Club", "São Paulo Football Club"),
            new FmMappedClub(99, "São Paulo FC (RN)", "São Paulo RN")
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Aurelio Buta", "Royal Antwerp", "São Paulo", new DateOnly(2026, 9, 1))],
            clubs);

        join.Changes.Should().ContainSingle();
        join.Changes[0].ToClub.ShortId.Should().Be(337);
        join.Changes[0].FromClub.ShortId.Should().NotBe(337);
    }

    [Fact]
    public void Shared_short_name_picks_the_mens_club_over_the_womens_club()
    {
        var index = LiveClubIndex.Create(
        [
            new FmMappedClub(868, "FC København", "FC København", 6800),
            new FmMappedClub(2000000868, "FC København", "FC København", 4100, true),
            new FmMappedClub(337, "São Paulo FC", "São Paulo", 7500),
            new FmMappedClub(2000211203, "São Paulo FC", "São Paulo", 4200, true)
        ]);

        index.Resolve("FC København")!.Id.ShortId.Should().Be(868);
        index.Resolve("São Paulo")!.Id.ShortId.Should().Be(337);
        index.Resolve("São Paulo (women)")!.Id.ShortId.Should().Be(337);
        LiveClubIndex.Create([new FmMappedClub(2000211203, "São Paulo FC", "São Paulo", 4200, true)])
            .Resolve("São Paulo")
            .Should()
            .BeNull();
    }

    [Fact]
    public void Full_legal_name_does_not_fuzzy_match_a_homonym()
    {
        var players = new[] { new FmMappedPlayer(9, "Aurelio", "Buta", ".?AVACTUAL_PLAYER@db@@") };
        var clubs = new[]
        {
            new FmMappedClub(1, "Royal Antwerp", "Antwerp"),
            new FmMappedClub(337, "São Paulo FC", "São Paulo"),
            new FmMappedClub(99, "São Paulo FC (RN)", "São Paulo RN")
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Aurelio Buta", "Royal Antwerp", "São Paulo FC", new DateOnly(2026, 9, 1))],
            clubs);

        join.Changes[0].ToClub.ShortId.Should().Be(337);
    }

    [Fact]
    public void Shared_short_name_without_gender_keeps_the_higher_reputation()
    {
        var index = LiveClubIndex.Create(
        [
            new FmMappedClub(337, "São Paulo FC", "São Paulo", 7500),
            new FmMappedClub(2000211203, "São Paulo FC", "São Paulo", 4200)
        ]);

        index.Resolve("São Paulo")!.Id.ShortId.Should().Be(337);
    }

    [Fact]
    public void Shared_short_name_stays_unresolved()
    {
        var players = new[] { new FmMappedPlayer(9, "Aurelio", "Buta", ".?AVACTUAL_PLAYER@db@@") };
        var clubs = new[]
        {
            new FmMappedClub(1, "Royal Antwerp", "Antwerp"),
            new FmMappedClub(335, "Santos FC", "Santos"),
            new FmMappedClub(50, "Santos Laguna", "Santos")
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Aurelio Buta", "Royal Antwerp", "Santos", new DateOnly(2026, 9, 1))],
            clubs);

        join.Changes.Should().BeEmpty();
        join.ClubsUnresolved.Should().Be(1);
    }
}

public class DatabaseMapServiceTests
{
    [Fact]
    public async Task Map_JoinsTheWholeSnapshotNotTheFirstMarketPage()
    {
        var items = Enumerable.Range(1, 100)
            .Select(index => Move($"Outro {index:000}", "Nowhere", "Elsewhere"))
            .ToList();
        items[90] = Move("Ada Lovelace", "Barcelona", "Paris Saint Germain");
        var store = new MemoryTransferSnapshots();
        await store.SaveAsync(new TransferSnapshot(
            FootballSources.Bzzoiro,
            new DateOnly(2026, 7, 20),
            new DateOnly(2026, 9, 11),
            DateTimeOffset.Parse("2026-09-12T00:00:00Z"),
            items), CancellationToken.None);
        var provider = new FakeFootballProvider(source: FootballSources.Bzzoiro);
        var router = new FootballDataRouter([provider]);
        var search = new TransferSearchService(router, store, new TransferFetchNotice());
        var service = new DatabaseMapService(
            new FixedLiveDatabase(),
            search,
            new EditorXmlExporter(),
            router,
            NullLogger<DatabaseMapService>.Instance);

        var result = await service.MapAsync(FootballSources.Bzzoiro, CancellationToken.None);

        result.Transfers.Should().Be(100);
        result.Rows.Should().HaveCount(100);
        result.Exported.Should().Be(1);
        result.Rows.Should().Contain(row => row.Player == "Ada Lovelace" && row.Outcome == "exportado" && row.FmUid == 42);
        provider.LastTransferMode.Should().BeNull();
        result.Xml.Should().NotContain("1348691320");
    }

    [Fact]
    public async Task Map_WritesContractExpiryAndWeeklyWageFromThePlayerProfile()
    {
        var store = new MemoryTransferSnapshots();
        await store.SaveAsync(new TransferSnapshot(
            FootballSources.Bzzoiro,
            new DateOnly(2026, 7, 20),
            new DateOnly(2026, 9, 11),
            DateTimeOffset.Parse("2026-09-12T00:00:00Z"),
            [Move("Ada Lovelace", "Barcelona", "Paris Saint Germain")]), CancellationToken.None);
        var provider = new FakeFootballProvider(
            source: FootballSources.Bzzoiro,
            playersById: new Dictionary<string, ExternalPlayer>
            {
                ["Ada Lovelace"] = new(
                    FootballSources.Bzzoiro,
                    "Ada Lovelace",
                    "Ada Lovelace",
                    null,
                    null,
                    null,
                    null,
                    new DateOnly(2028, 6, 30),
                    10_124_400)
            });
        var router = new FootballDataRouter([provider]);
        var search = new TransferSearchService(router, store, new TransferFetchNotice());
        var service = new DatabaseMapService(
            new FixedLiveDatabase(),
            search,
            new EditorXmlExporter(),
            router,
            NullLogger<DatabaseMapService>.Instance);

        var result = await service.MapAsync(FootballSources.Bzzoiro, CancellationToken.None);

        result.Xml.Should().Contain("1348691320");
        result.Xml.Should().Contain("<date id=\"new_value\" day=\"30\" month=\"6\" year=\"2028\"/>");
        result.Xml.Should().Contain("1348695911");
        result.Xml.Should().Contain("<string id=\"new_value\" value=\"194700\"/>");
    }

    private static ExternalTransfer Move(string player, string from, string to) =>
        new(
            FootballSources.Bzzoiro,
            player,
            player,
            new DateOnly(2026, 8, 6),
            "transfer",
            new ExternalClub(FootballSources.Bzzoiro, from, from),
            new ExternalClub(FootballSources.Bzzoiro, to, to),
            "Liga",
            "Liga");

    private sealed class FixedLiveDatabase : IFmLiveDatabase
    {
        public Task<FmLiveDatabaseSnapshot> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FmLiveDatabaseSnapshot(
                "6000",
                "fm26",
                "abc",
                1,
                [new FmMappedPlayer(42, "Ada", "Lovelace", ".?AVACTUAL_PLAYER@db@@")],
                [
                    new FmMappedClub(10, "Futbol Club Barcelona", "Barcelona"),
                    new FmMappedClub(11, "Paris Saint-Germain FC", "Paris Saint-Germain")
                ]));
    }
}
