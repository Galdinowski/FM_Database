using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;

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

    private static FmMappedClub Club(long uid, string full, string? shortName = null, int reputation = 0) =>
        new(uid, full, shortName ?? full, reputation);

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

    [Fact]
    public void Common_name_matches_when_the_legal_name_is_different()
    {
        var players = new[]
        {
            Player(8, "Marcos", "do Nascimento Teixeira", "Marcão", 40)
        };
        var clubs = new[]
        {
            Club(40, "São José", "São José"),
            Club(337, "São Paulo FC", "São Paulo", 7500)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Marcão", "EC São José", "São Paulo", new DateOnly(2026, 8, 28))],
            clubs);

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(8);
        join.Changes[0].FromClub.ShortId.Should().Be(40);
        join.Changes[0].ToClub.ShortId.Should().Be(337);
    }

    [Fact]
    public void Middle_name_matches_when_the_api_omits_it()
    {
        var players = new[] { Player(11, "Iago Amaral", "Borduchi", club: 20) };
        var clubs = new[]
        {
            Club(20, "Esporte Clube Bahia", "Bahia", 7000),
            Club(337, "São Paulo FC", "São Paulo", 7500)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Iago Borduchi", "Bahia", "São Paulo", new DateOnly(2026, 8, 6))],
            clubs);

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(11);
    }

    [Fact]
    public void Single_token_does_not_match_a_longer_different_name()
    {
        var players = new[] { Player(3, "Maikon", "Leandro", club: 337) };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Maik", "São Paulo", "Dukla Banská Bystrica", new DateOnly(2026, 9, 4))],
            [Club(337, "São Paulo FC", "São Paulo", 7500), Club(70, "Dukla Banská Bystrica", "Dukla")]);

        join.Changes.Should().BeEmpty();
        join.Unmatched.Should().Be(1);
    }

    [Fact]
    public void Club_picks_the_homonym_already_at_the_transfer_club()
    {
        var players = new[]
        {
            Player(1, "Diego", "Moreira", club: 337),
            Player(2, "André", "Moreira", club: 80)
        };
        var clubs = new[]
        {
            Club(337, "São Paulo FC", "São Paulo", 7500),
            Club(80, "Portimonense", "Portimonense"),
            Club(90, "Al-Nasr Dubai", "Al-Nasr")
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Moreira", "São Paulo", "Al-Nasr Dubai", new DateOnly(2026, 7, 28))],
            clubs);

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(1);
    }

    [Fact]
    public void Shared_exact_name_stays_ambiguous_when_both_play_at_the_club()
    {
        var players = new[]
        {
            Player(1, "João", "Pedro", club: 337),
            Player(2, "João", "Pedro", club: 337)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("João Pedro", "São Paulo U20", "São Paulo", new DateOnly(2026, 7, 1))],
            [Club(337, "São Paulo FC", "São Paulo", 7500)]);

        join.Changes.Should().BeEmpty();
        join.Ambiguous.Should().Be(1);
    }

    [Fact]
    public void Youth_move_inside_the_same_club_is_not_a_club_change()
    {
        var players = new[]
        {
            Player(1, "João", "Pedro", club: 337),
            Player(2, "João", "Pedro", club: 80)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("João Pedro", "São Paulo U20", "São Paulo", new DateOnly(2026, 7, 1))],
            [Club(337, "São Paulo FC", "São Paulo", 7500), Club(80, "Santos FC", "Santos")]);

        join.Changes.Should().BeEmpty();
        join.Ambiguous.Should().Be(0);
        join.ClubsUnresolved.Should().Be(0);
        join.Rows.Should().ContainSingle(row => row.FmUid == 1 && row.Outcome == DatabaseMapJoiner.SameClub);
    }

    [Fact]
    public void Api_name_with_one_extra_token_matches_the_shorter_database_name()
    {
        var players = new[] { Player(15, "Alan", "Franco", club: 337) };
        var clubs = new[]
        {
            Club(337, "São Paulo FC", "São Paulo", 7500),
            Club(91, "Tigres de la UANL", "Tigres", 6800)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Alan Javier Franco", "São Paulo", "Tigres UANL", new DateOnly(2026, 7, 15))],
            clubs);

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(15);
        join.Changes[0].ToClub.ShortId.Should().Be(91);
    }

    [Fact]
    public void No_team_rescinds_the_contract_and_leaves_the_player_without_a_club()
    {
        var players = new[] { Player(4, "Luan", "Santos", club: 337) };
        var clubs = new[] { Club(337, "São Paulo FC", "São Paulo", 7500) };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Luan Santos", "São Paulo", "No team", new DateOnly(2026, 9, 11))],
            clubs);

        join.ClubsUnresolved.Should().Be(0);
        join.Changes.Should().ContainSingle();
        join.Changes[0].ReleaseContract.Should().BeTrue();
        join.Changes[0].Player.ShortId.Should().Be(4);
        join.Changes[0].FromClub.ShortId.Should().Be(337);
        join.Rows.Should().ContainSingle(row => row.FmUid == 4 && row.ToClub == "sem clube" && row.Outcome == "exportado");

        var xml = new EditorXmlExporter().ExportClubChanges(join.Changes, new DateTimeOffset(2026, 9, 11, 12, 0, 0, TimeSpan.Zero));
        xml.Should().Contain("<integer id=\"DBID\" value=\"-1\"/>");
        xml.Should().Contain($"<large id=\"Ttea\" value=\"{FmId.FromShort(337).LongId}\"/>");
        xml.Should().NotContain("1348691320");
        xml.Should().NotContain("1348695911");
    }

    [Fact]
    public void Origin_club_picks_the_homonym_leaving_that_club()
    {
        var players = new[]
        {
            Player(1, "Pedro", "Lima", club: 300),
            Player(2, "Pedro", "Lima", club: 337)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Pedro Lima", "Wolverhampton", "São Paulo", new DateOnly(2026, 9, 11))],
            WolvesAndSaoPaulo());

        join.Ambiguous.Should().Be(0);
        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(1);
        join.Changes[0].FromClub.ShortId.Should().Be(300);
        join.Changes[0].ToClub.ShortId.Should().Be(337);
    }

    [Fact]
    public void Origin_club_accepts_middle_name_and_particle_when_first_and_last_match()
    {
        var players = new[]
        {
            Player(1, "Pedro Henrique", "de Lima", club: 300),
            Player(2, "Pedro", "Lima", club: 337)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Pedro Lima", "Wolverhampton", "São Paulo", new DateOnly(2026, 9, 11))],
            WolvesAndSaoPaulo());

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(1);
    }

    [Fact]
    public void Origin_club_prefers_the_exact_name_over_a_longer_variation()
    {
        var players = new[]
        {
            Player(1, "Pedro Henrique", "Lima", club: 300),
            Player(2, "Pedro", "Lima", club: 300)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Pedro Lima", "Wolverhampton", "São Paulo", new DateOnly(2026, 9, 11))],
            WolvesAndSaoPaulo());

        join.Changes.Should().ContainSingle();
        join.Changes[0].Player.ShortId.Should().Be(2);
    }

    [Fact]
    public void Two_first_and_last_matches_at_the_origin_stay_ambiguous()
    {
        var players = new[]
        {
            Player(1, "Pedro Henrique", "Lima", club: 300),
            Player(2, "Pedro Miguel", "de Lima", club: 300)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Pedro Lima", "Wolverhampton", "São Paulo", new DateOnly(2026, 9, 11))],
            WolvesAndSaoPaulo());

        join.Changes.Should().BeEmpty();
        join.Ambiguous.Should().Be(1);
    }

    [Fact]
    public void Release_uses_the_origin_homonym_not_the_same_name_elsewhere()
    {
        var players = new[]
        {
            Player(4, "Luan", "Santos", club: 337),
            Player(5, "Luan", "Santos", club: 335),
            Player(6, "Luan Vinicius", "Santos", club: 80)
        };

        var join = DatabaseMapJoiner.Join(
            players,
            [Move("Luan Santos", "São Paulo", "No team", new DateOnly(2026, 9, 11))],
            [
                Club(337, "São Paulo FC", "São Paulo", 7500),
                Club(335, "Santos FC", "Santos"),
                Club(80, "Portimonense", "Portimonense")
            ]);

        join.Ambiguous.Should().Be(0);
        join.Changes.Should().ContainSingle();
        join.Changes[0].ReleaseContract.Should().BeTrue();
        join.Changes[0].Player.ShortId.Should().Be(4);
        join.Changes[0].FromClub.ShortId.Should().Be(337);
    }

    [Fact]
    public void Unknown_destination_is_not_a_contract_release()
    {
        var join = DatabaseMapJoiner.Join(
            [Player(4, "Luan", "Santos", club: 337)],
            [Move("Luan Santos", "São Paulo", "Unknown", new DateOnly(2026, 9, 11))],
            [Club(337, "São Paulo FC", "São Paulo", 7500)]);

        join.Changes.Should().BeEmpty();
        join.ClubsUnresolved.Should().Be(1);
    }

    [Fact]
    public void Translated_and_suffixed_club_names_resolve()
    {
        var index = LiveClubIndex.Create(
        [
            new FmMappedClub(100, "Getafe CF", "Getafe CF", 6400),
            new FmMappedClub(200, "Columbus Crew SC", "Columbus Crew SC", 6200),
            new FmMappedClub(868, "FC Copenhagen", "Copenhagen", 6800),
            new FmMappedClub(300, "Wolverhampton Wanderers", "Wolves", 7000),
            new FmMappedClub(337, "São Paulo FC", "São Paulo", 7500)
        ]);

        index.Resolve("Getafe")!.Id.ShortId.Should().Be(100);
        index.Resolve("Columbus Crew")!.Id.ShortId.Should().Be(200);
        index.Resolve("FC København")!.Id.ShortId.Should().Be(868);
        index.Resolve("Wolverhampton")!.Id.ShortId.Should().Be(300);
        index.Resolve("São Paulo U20")!.Id.ShortId.Should().Be(337);
    }

    private static FmMappedClub[] WolvesAndSaoPaulo() =>
    [
        Club(300, "Wolverhampton Wanderers", "Wolves", 7000),
        Club(337, "São Paulo FC", "São Paulo", 7500)
    ];

    private static FmMappedPlayer Player(long uid, string first, string last, string common = "", long club = 0) =>
        new(uid, first, last, ".?AVACTUAL_PLAYER@db@@", common, club);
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
            new MemoryDatabases(MemoryDatabases.Snapshot()),
            search,
            new EditorXmlExporter(),
            new UnusedReviews());

        var result = await service.MapAsync(FootballSources.Bzzoiro, 1, CancellationToken.None);

        result.Transfers.Should().Be(100);
        result.Rows.Should().HaveCount(100);
        result.Exported.Should().Be(1);
        result.Rows.Should().Contain(row => row.Player == "Ada Lovelace" && row.Outcome == "exportado" && row.FmUid == 42);
        provider.LastTransferMode.Should().BeNull();
        result.Xml.Should().NotContain("1348691320");
    }

    [Fact]
    public async Task Map_DoesNotCallThePlayerApiForContractTerms()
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
            new MemoryDatabases(MemoryDatabases.Snapshot()),
            search,
            new EditorXmlExporter(),
            new UnusedReviews());

        var result = await service.MapAsync(FootballSources.Bzzoiro, 1, CancellationToken.None);

        result.Exported.Should().Be(1);
        result.Xml.Should().NotContain("1348691320");
        result.Xml.Should().NotContain("1348695911");
    }

    private sealed class UnusedReviews : IReviewArchive
    {
        public Task<ReviewPreview> PreviewAsync(string? team, string? league, string? player, int xmlPage, int incompletePage, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<SavedReview>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<SavedReview> SaveAsync(string? team, string? league, string? player, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<ReviewXml> XmlAsync(long id, long? databaseId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<ExternalTransfer>> TransfersAsync(long id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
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

    private sealed class MemoryDatabases : ISavedDatabaseArchive
    {
        private readonly SavedDatabaseSnapshot _saved;

        public MemoryDatabases(FmLiveDatabaseSnapshot snapshot)
        {
            var header = new SavedDatabase(
                1,
                "salva",
                snapshot.FileVersion,
                snapshot.ProductVersion,
                snapshot.Sha256,
                snapshot.PersonCount,
                snapshot.Players.Count,
                snapshot.Clubs.Count,
                DateTimeOffset.UnixEpoch);
            _saved = new SavedDatabaseSnapshot(header, snapshot);
        }

        public static FmLiveDatabaseSnapshot Snapshot() =>
            new(
                "6000",
                "fm26",
                "abc",
                1,
                [new FmMappedPlayer(42, "Ada", "Lovelace", ".?AVACTUAL_PLAYER@db@@")],
                [
                    new FmMappedClub(10, "Futbol Club Barcelona", "Barcelona"),
                    new FmMappedClub(11, "Paris Saint-Germain FC", "Paris Saint-Germain")
                ]);

        public Task<IReadOnlyList<SavedDatabase>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SavedDatabase>>([_saved.Database]);

        public Task<SavedDatabase> ExtractAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SavedDatabaseSnapshot> OpenAsync(long? databaseId, CancellationToken cancellationToken) =>
            databaseId == _saved.Database.Id
                ? Task.FromResult(_saved)
                : throw new InvalidOperationException("Database salva não encontrada.");

        public Task<DatabaseBrowsePage> BrowseAsync(long id, string kind, string? query, int page, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
