using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Tests;

public sealed class ReviewArchiveTests : IDisposable
{
    private readonly string _path;
    private readonly AppDbContext _db;
    private readonly ReviewArchive _reviews;

    public ReviewArchiveTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fm-review-{Guid.NewGuid():N}.db");
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
        AppSchema.Ensure(_db);
        _reviews = new ReviewArchive(
            new SqlitePublishedWindowStore(_db),
            new SqliteReviewStore(_db),
            new SavedDatabaseArchive(new SqliteSavedDatabaseStore(_db), new ClosedGame()),
            new EditorXmlExporter());
    }

    [Fact]
    public void A_move_without_a_destination_club_stays_out_of_the_xml()
    {
        ReviewArchive.GoesToXml(Move("10", "Pedro", "Wolves", "São Paulo")).Should().BeTrue();
        ReviewArchive.GoesToXml(Move("11", "Livre", "Wolves", "No team")).Should().BeTrue();
        ReviewArchive.GoesToXml(Move("12", "Sem destino", "Wolves", "")).Should().BeFalse();
        ReviewArchive.GoesToXml(Move("13", "Sem origem", "", "Benfica")).Should().BeFalse();
    }

    [Fact]
    public void An_incomplete_move_says_which_club_is_missing()
    {
        ReviewArchive.MissingReason(Move("10", "Pedro", "Wolves", "São Paulo")).Should().BeNull();
        ReviewArchive.MissingReason(Move("11", "Livre", "Wolves", "No team")).Should().BeNull();
        ReviewArchive.MissingReason(Move("12", "Sem destino", "Wolves", "")).Should().Be(ReviewReasons.NoDestination);
        ReviewArchive.MissingReason(Move("13", "Sem origem", "", "Benfica")).Should().Be(ReviewReasons.NoOrigin);
        ReviewArchive.MissingReason(Move("14", "Nenhum", "", "")).Should().Be(ReviewReasons.NoClubs);
        ReviewArchive.MissingReason(Move("15", "Aposentado", "Wolves", "Retired")).Should().Be(ReviewReasons.NoDestination);
        ReviewArchive.MissingReason(Move("16", "", "Wolves", "Benfica")).Should().Be(ReviewReasons.NoPlayer);
    }

    [Fact]
    public async Task Preview_marks_each_incomplete_line_with_its_reason()
    {
        await Publish(
            Move("10", "Pedro Lima", "Wolves", "São Paulo"),
            Move("11", "Sem Destino", "Wolves", ""));

        var preview = await _reviews.PreviewAsync(null, null, null, 1, 1, CancellationToken.None);

        preview.XmlItems.Should().ContainSingle().Which.Reason.Should().BeNull();
        preview.IncompleteItems.Should().ContainSingle().Which.Reason.Should().Be(ReviewReasons.NoDestination);
        preview.Reasons.Should().ContainKey(ReviewReasons.NoDestination).WhoseValue.Should().Be(1);
    }

    [Fact]
    public async Task Preview_splits_the_saved_market_and_save_keeps_only_the_filter()
    {
        await Publish(
            Move("10", "Pedro Lima", "Wolves", "São Paulo", "Brasileirão"),
            Move("11", "Sem Destino", "Wolves", "", "Brasileirão"),
            Move("12", "Outro", "Benfica", "Porto", "Liga Portugal"));

        var preview = await _reviews.PreviewAsync("São Paulo", null, null, 1, 1, CancellationToken.None);

        preview.XmlCount.Should().Be(1);
        preview.IncompleteCount.Should().Be(0);
        preview.XmlItems.Should().ContainSingle(item => item.Player == "Pedro Lima");

        var saved = await _reviews.SaveAsync("São Paulo", null, null, CancellationToken.None);
        var stored = await _reviews.TransfersAsync(saved.Id, CancellationToken.None);

        saved.XmlCount.Should().Be(1);
        saved.IncompleteCount.Should().Be(0);
        stored.Should().ContainSingle(item => item.PlayerName == "Pedro Lima");
    }

    [Fact]
    public async Task The_sixth_review_is_refused_until_one_is_deleted()
    {
        await Publish(Move("10", "Pedro Lima", "Wolves", "São Paulo"));
        for (var index = 0; index < ReviewArchive.MaxSaved; index++)
            await _reviews.SaveAsync(null, null, null, CancellationToken.None);

        var act = () => _reviews.SaveAsync(null, null, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*5*");
        var saved = await _reviews.ListAsync(CancellationToken.None);
        await _reviews.DeleteAsync(saved[0].Id, CancellationToken.None);
        var again = await _reviews.SaveAsync(null, null, null, CancellationToken.None);
        again.XmlCount.Should().Be(1);
        (await _reviews.ListAsync(CancellationToken.None)).Should().HaveCount(5);
    }

    [Fact]
    public async Task Xml_without_the_game_keeps_the_saved_lane_and_does_not_invent_a_file()
    {
        await Publish(Move("10", "Pedro Lima", "Wolves", "São Paulo"));
        var saved = await _reviews.SaveAsync(null, null, null, CancellationToken.None);

        var xml = await _reviews.XmlAsync(saved.Id, null, CancellationToken.None);

        xml.XmlLane.Should().Be(1);
        xml.Xml.Should().BeNull();
        xml.Error.Should().Contain("fm.exe");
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

    private async Task Publish(params ExternalTransfer[] rows)
    {
        await new SqlitePublishedWindowStore(_db).SavePublishedAsync(
            new DateOnly(2026, 8, 1),
            new DateOnly(2026, 9, 11),
            rows,
            CancellationToken.None);
    }

    private static ExternalTransfer Move(string id, string name, string from, string to, string? league = null) =>
        new(
            FootballSources.Bzzoiro,
            id,
            name,
            new DateOnly(2026, 9, 1),
            "Venda",
            from.Length == 0 ? null : new ExternalClub(FootballSources.Bzzoiro, from, from),
            to.Length == 0 ? null : new ExternalClub(FootballSources.Bzzoiro, to, to),
            LeagueName: league);

    private sealed class ClosedGame : IFmLiveDatabase
    {
        public Task<FmLiveDatabaseSnapshot> ReadAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("fm.exe não está em execução. Abre o Football Manager com a database carregada.");
    }
}
