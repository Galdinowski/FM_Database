using System.Globalization;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Tests;

public sealed class SavedDatabaseTests : IDisposable
{
    private readonly string _path;
    private readonly AppDbContext _db;
    private readonly CountingGame _game;
    private readonly SavedDatabaseArchive _databases;

    public SavedDatabaseTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fm-database-{Guid.NewGuid():N}.db");
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
        AppSchema.Ensure(_db);
        _game = new CountingGame();
        _databases = new SavedDatabaseArchive(new SqliteSavedDatabaseStore(_db), _game);
    }

    [Fact]
    public async Task Extract_keeps_players_and_clubs_so_mapping_does_not_open_the_game()
    {
        var saved = await _databases.ExtractAsync(CancellationToken.None);
        var stored = await new SqliteSavedDatabaseStore(_db).ReadAsync(saved.Id, CancellationToken.None);

        saved.Label.Should().Contain("6000.0.52");
        saved.Label.Should().Contain("1 jogador");
        saved.Label.Should().Contain("3 clubes");
        saved.PlayerCount.Should().Be(2);
        stored.Should().NotBeNull();
        stored!.Snapshot.Players.Should().Equal(_game.Snapshot.Players);
        stored.Snapshot.Clubs.Should().Equal(_game.Snapshot.Clubs);
        stored.Snapshot.Sha256.Should().Be(_game.Snapshot.Sha256);

        var mapped = await new DatabaseMapService(
            _databases,
            new UnusedSearch(),
            new EditorXmlExporter(),
            new OneReview([Move("Ada Lovelace", "Barcelona", "Paris Saint-Germain")]))
            .MapReviewAsync(1, saved.Id, CancellationToken.None);

        mapped.SavedDatabaseId.Should().Be(saved.Id);
        mapped.Exported.Should().Be(1);
        mapped.Rows.Should().Contain(row => row.FmUid == 42 && row.Outcome == "exportado");
        _game.Calls.Should().Be(1);
    }

    [Fact]
    public async Task The_sixth_database_is_refused_before_reading_the_game_again()
    {
        for (var index = 0; index < SavedDatabaseArchive.MaxSaved; index++)
            await _databases.ExtractAsync(CancellationToken.None);

        var act = () => _databases.ExtractAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*5*");
        _game.Calls.Should().Be(SavedDatabaseArchive.MaxSaved);
        var saved = await _databases.ListAsync(CancellationToken.None);
        await _databases.DeleteAsync(saved[0].Id, CancellationToken.None);
        var again = await _databases.ExtractAsync(CancellationToken.None);
        again.PlayerCount.Should().Be(2);
        (await _databases.ListAsync(CancellationToken.None)).Should().HaveCount(5);
        _game.Calls.Should().Be(SavedDatabaseArchive.MaxSaved + 1);
    }

    [Fact]
    public async Task Deleting_a_database_removes_its_players_and_clubs()
    {
        var saved = await _databases.ExtractAsync(CancellationToken.None);
        await _databases.DeleteAsync(saved.Id, CancellationToken.None);

        var stored = await new SqliteSavedDatabaseStore(_db).ReadAsync(saved.Id, CancellationToken.None);
        stored.Should().BeNull();
        var act = () => _databases.DeleteAsync(saved.Id, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*não encontrada*");
    }

    [Fact]
    public async Task The_first_open_game_saves_uids_and_later_xml_can_use_that_copy()
    {
        await new SqlitePublishedWindowStore(_db).SavePublishedAsync(
            new DateOnly(2026, 8, 1),
            new DateOnly(2026, 9, 11),
            [Move("Ada Lovelace", "Barcelona", "Paris Saint-Germain")],
            CancellationToken.None);
        var reviews = new ReviewArchive(
            new SqlitePublishedWindowStore(_db),
            new SqliteReviewStore(_db),
            _databases,
            new EditorXmlExporter());
        var review = await reviews.SaveAsync(null, null, null, CancellationToken.None);

        var first = await reviews.XmlAsync(review.Id, null, CancellationToken.None);

        first.Error.Should().BeNull();
        first.Exported.Should().Be(1);
        first.SavedDatabaseId.Should().BeGreaterThan(0);
        first.Xml.Should().NotBeNull();
        _game.Calls.Should().Be(1);
        (await _databases.ListAsync(CancellationToken.None)).Should().HaveCount(1);

        var again = await reviews.XmlAsync(review.Id, first.SavedDatabaseId, CancellationToken.None);

        again.Exported.Should().Be(1);
        again.SavedDatabaseId.Should().Be(first.SavedDatabaseId);
        _game.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Browse_shows_player_and_club_uids_by_name_or_long_id()
    {
        var saved = await _databases.ExtractAsync(CancellationToken.None);
        var players = await _databases.BrowseAsync(saved.Id, "players", "lovelace", 1, CancellationToken.None);
        var byLongId = await _databases.BrowseAsync(
            saved.Id,
            "players",
            FmId.FromShort(42).LongId.ToString(CultureInfo.InvariantCulture),
            1,
            CancellationToken.None);
        var clubs = await _databases.BrowseAsync(saved.Id, "clubs", "femeni", 1, CancellationToken.None);

        players.Total.Should().Be(1);
        players.Players.Should().ContainSingle(player =>
            player.Uid == 42
            && player.LongUid == FmId.FromShort(42).LongId.ToString(CultureInfo.InvariantCulture)
            && player.Club == "Futbol Club Barcelona"
            && player.ClubUid == 10);
        byLongId.Players.Should().ContainSingle(player => player.Uid == 42);
        clubs.Clubs.Should().ContainSingle(club => club.Uid == 12 && club.Women);
        var missing = () => _databases.BrowseAsync(saved.Id + 9, "players", null, 1, CancellationToken.None);
        await missing.Should().ThrowAsync<InvalidOperationException>().WithMessage("*não encontrada*");
    }

    public void Dispose()
    {
        _db.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var leftover in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { if (File.Exists(leftover)) File.Delete(leftover); } catch (IOException) { }
        }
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

    private sealed class CountingGame : IFmLiveDatabase
    {
        public int Calls { get; private set; }

        public FmLiveDatabaseSnapshot Snapshot { get; } = new(
            "6000.0.52",
            "fm26",
            "abc",
            3,
            [
                new FmMappedPlayer(42, "Ada", "Lovelace", ".?AVACTUAL_PLAYER@db@@", "Ada", 10),
                new FmMappedPlayer(7, "Virtual", "Player", ".?AVVIRTUAL_PLAYER@db@@")
            ],
            [
                new FmMappedClub(10, "Futbol Club Barcelona", "Barcelona", 8000),
                new FmMappedClub(11, "Paris Saint-Germain FC", "Paris Saint-Germain", 9000),
                new FmMappedClub(12, "Barcelona Femení", "Barcelona", 4000, Women: true)
            ]);

        public Task<FmLiveDatabaseSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Snapshot);
        }
    }

    private sealed class OneReview : IReviewArchive
    {
        private readonly IReadOnlyList<ExternalTransfer> _rows;

        public OneReview(IReadOnlyList<ExternalTransfer> rows) => _rows = rows;

        public Task<IReadOnlyList<ExternalTransfer>> TransfersAsync(long id, CancellationToken cancellationToken) =>
            Task.FromResult(_rows);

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
    }

    private sealed class UnusedSearch : ITransferSearchService
    {
        public Task<TransferSearchPage> SearchAsync(TransferSearchQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TransferSearchPage> ListAllAsync(TransferSearchQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
