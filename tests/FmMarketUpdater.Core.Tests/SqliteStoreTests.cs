using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Tests;

public sealed class SqliteStoreTests : IDisposable
{
    private readonly string _path;
    private readonly AppDbContext _db;

    public SqliteStoreTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fm-store-{Guid.NewGuid():N}.db");
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
        AppSchema.Ensure(_db);
    }

    [Fact]
    public async Task Identities_UpsertGetDelete()
    {
        var store = new SqlitePlayerIdentityStore(_db);
        var identity = new PlayerIdentity(FootballSources.ApiFootball, "276", 48043873, "Neymar");

        await store.UpsertAsync(identity, CancellationToken.None);
        await store.UpsertAsync(identity with { DisplayName = "Neymar Jr" }, CancellationToken.None);

        var loaded = await store.GetAsync(FootballSources.ApiFootball, "276", CancellationToken.None);
        loaded.Should().NotBeNull();
        loaded!.FmPlayerShortId.Should().Be(48043873);
        loaded.DisplayName.Should().Be("Neymar Jr");
        (await store.GetAllAsync(CancellationToken.None)).Should().ContainSingle();

        (await store.DeleteAsync(FootballSources.ApiFootball, "276", CancellationToken.None)).Should().BeTrue();
        (await store.GetAsync(FootballSources.ApiFootball, "276", CancellationToken.None)).Should().BeNull();
        (await store.DeleteAsync(FootballSources.ApiFootball, "276", CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task FmPlayers_UpsertAndSearchByNameOrId()
    {
        var catalog = new SqliteFmPlayerCatalog(_db);
        await catalog.UpsertManyAsync(
            [new FmPlayer(48043873, "Neymar Jr", new DateOnly(1992, 2, 5), "Brazil", 868, "AM")],
            CancellationToken.None);
        await catalog.UpsertManyAsync(
            [new FmPlayer(48043873, "Neymar", new DateOnly(1992, 2, 5), "Brazil", 868, "LW")],
            CancellationToken.None);

        (await catalog.CountAsync(CancellationToken.None)).Should().Be(1);
        var byId = await catalog.GetByShortIdAsync(48043873, CancellationToken.None);
        byId.Should().NotBeNull();
        byId!.Name.Should().Be("Neymar");
        byId.Position.Should().Be("LW");
        byId.BirthDate.Should().Be(new DateOnly(1992, 2, 5));

        (await catalog.SearchAsync("neymar", 10, CancellationToken.None)).Should().ContainSingle();
        (await catalog.SearchAsync("48043873", 10, CancellationToken.None)).Should().ContainSingle();
        (await catalog.SearchAsync("messi", 10, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Matches_RoundTripAndQueryByStatus()
    {
        var store = new SqlitePlayerMatchStore(_db);
        var review = SampleMatch("k1", MatchStatus.ReviewRequired);
        var confirmed = SampleMatch("k2", MatchStatus.Confirmed);

        await store.UpsertManyAsync([review, confirmed], CancellationToken.None);
        var updated = review with { Score = 80, Status = MatchStatus.ReviewRequired };
        await store.UpsertAsync(updated, CancellationToken.None);

        (await store.GetAsync("k1", CancellationToken.None))!.Score.Should().Be(80);
        (await store.QueryAsync("api-football", MatchStatus.Confirmed, "team", "85", CancellationToken.None))
            .Should().ContainSingle(m => m.MatchKey == "k2");
        (await store.QueryAsync("api-football", MatchStatus.ReviewRequired, null, null, CancellationToken.None))
            .Should().ContainSingle(m => m.MatchKey == "k1");
    }

    [Fact]
    public async Task HttpCache_ExpiresAndReplaces()
    {
        var cache = new SqliteHttpCache(new FileDbFactory(_path));
        await cache.SetAsync("API-Football", "transfers?team=50", "{\"ok\":true}", TimeSpan.FromMilliseconds(1), CancellationToken.None);
        await Task.Delay(20);
        (await cache.GetAsync("API-Football", "transfers?team=50", CancellationToken.None)).Should().BeNull();

        await cache.SetAsync("API-Football", "transfers?team=50", "{\"ok\":1}", TimeSpan.FromMinutes(5), CancellationToken.None);
        await cache.SetAsync("API-Football", "transfers?team=50", "{\"ok\":2}", TimeSpan.FromMinutes(5), CancellationToken.None);
        (await cache.GetAsync("API-Football", "transfers?team=50", CancellationToken.None)).Should().Be("{\"ok\":2}");
    }

    [Fact]
    public async Task SyncCursor_StoresLastSync()
    {
        var cursors = new SqliteSyncCursorStore(_db);
        (await cursors.GetAsync("api-football", "team", "50", CancellationToken.None)).Should().BeNull();

        var stamp = DateTimeOffset.Parse("2026-09-03T12:00:00Z");
        await cursors.SetAsync("api-football", "team", "50", stamp, CancellationToken.None);
        await cursors.SetAsync("api-football", "team", "50", stamp.AddHours(1), CancellationToken.None);

        (await cursors.GetAsync("api-football", "team", "50", CancellationToken.None))
            .Should().Be(stamp.AddHours(1));
    }

    [Fact]
    public void Schema_Ensure_IsIdempotent()
    {
        var act = () => AppSchema.Ensure(_db);
        act.Should().NotThrow();
        act.Should().NotThrow();
    }

    [Fact]
    public async Task Schema_Ensure_MigratesLegacyFmPlayersWithoutNormalizedName()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fm-store-legacy-{Guid.NewGuid():N}.db");
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options);
        try
        {
            db.Database.OpenConnection();
            using (var command = db.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText =
                    """
                    CREATE TABLE fm_players (
                        ShortId INTEGER NOT NULL PRIMARY KEY,
                        Name TEXT NOT NULL,
                        BirthDate TEXT,
                        Nationality TEXT,
                        ClubShortId INTEGER,
                        Position TEXT
                    );
                    INSERT INTO fm_players (ShortId, Name, Nationality, ClubShortId, Position)
                    VALUES (48043873, 'Neymar', 'Brazil', 868, 'AM');
                    """;
                command.ExecuteNonQuery();
            }

            var act = () => AppSchema.Ensure(db);
            act.Should().NotThrow();
            act.Should().NotThrow();

            var catalog = new SqliteFmPlayerCatalog(db);
            var loaded = await catalog.GetByShortIdAsync(48043873, CancellationToken.None);
            loaded.Should().NotBeNull();
            loaded!.Name.Should().Be("Neymar");

            await catalog.UpsertManyAsync(
                [new FmPlayer(48043873, "Neymar Jr", new DateOnly(1992, 2, 5), "Brazil", 868, "LW")],
                CancellationToken.None);
            (await catalog.SearchAsync("neymar", 10, CancellationToken.None))
                .Should().ContainSingle(player => player.Name == "Neymar Jr");
        }
        finally
        {
            db.Dispose();
            foreach (var leftover in new[] { path, path + "-wal", path + "-shm" })
            {
                try { File.Delete(leftover); } catch (IOException) { }
            }
        }
    }

    public void Dispose()
    {
        _db.Dispose();
        foreach (var leftover in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { File.Delete(leftover); } catch (IOException) { }
        }
    }

    private static PlayerMatch SampleMatch(string key, MatchStatus status) =>
        new(key, "api-football", "276", "Neymar", new DateOnly(2017, 8, 3), "Transfer",
            "541", "Barcelona", "85", "Paris Saint Germain",
            131, "Barcelona", 868, "Paris Saint Germain",
            48043873, "Neymar", 100, status,
            [new MatchFactor("external_id", 100, "known")],
            [new MatchCandidate(48043873, "Neymar", 100, [])],
            new DateOnly(1992, 2, 5), "Brazil", "team", "85", DateTimeOffset.UtcNow);
}

file sealed class FileDbFactory(string path) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options);
}
