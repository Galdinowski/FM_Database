using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Bzzoiro;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Tests;

public sealed class PublishedWindowServiceTests : IDisposable
{
    private readonly string _path;
    private readonly AppDbContext _db;
    private readonly ScriptedFeed _feed = new();
    private readonly MemorySnapshots _snapshots = new();
    private readonly PublishedWindowService _service;

    public PublishedWindowServiceTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fm-window-{Guid.NewGuid():N}.db");
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
        AppSchema.Ensure(_db);
        _service = new PublishedWindowService(
            new SqlitePublishedWindowStore(_db),
            _feed,
            _snapshots,
            Options.Create(new BzzoiroOptions { TransferLookbackDays = 30, MaxTransferPages = 5 }),
            new FixedClock(new DateOnly(2026, 9, 11)));
    }

    [Fact]
    public async Task Fetch_without_a_period_does_not_call_Bzzoiro()
    {
        var act = () => _service.FetchAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*datas*");
        _feed.Offsets.Should().BeEmpty();
    }

    [Fact]
    public async Task Paused_page_stays_in_the_resume_buffer_until_the_window_closes()
    {
        await _service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);
        var first = Transfer("10", "Pedro Lima", new DateOnly(2026, 8, 2), "a", "A", "b", "B");
        var second = Transfer("11", "Luan", new DateOnly(2026, 9, 1), "b", "B", "c", "C");
        _feed.Pages.Enqueue(new BzzoiroWindowPage([first], 100, false, "A cota acabou."));
        _feed.Pages.Enqueue(new BzzoiroWindowPage([second], 200, true, null));

        var paused = await _service.FetchAsync(CancellationToken.None);

        paused.ResumePages.Should().Be(1);
        paused.PauseReason.Should().Be("A cota acabou.");
        paused.Published.Should().BeFalse();
        _snapshots.Saves.Should().Be(0);
        (await _service.SearchAsync(null, null, null, 1, CancellationToken.None)).Published.Should().BeFalse();

        var closed = await _service.FetchAsync(CancellationToken.None);

        closed.ResumePages.Should().Be(0);
        closed.StagingReady.Should().BeTrue();
        closed.StagingCount.Should().Be(2);
        closed.Published.Should().BeFalse();
        _snapshots.Saves.Should().Be(0);
        (await _service.SearchAsync(null, null, null, 1, CancellationToken.None)).Published.Should().BeFalse();
        (await _service.SearchDraftAsync(null, null, null, 1, CancellationToken.None)).Items
            .Select(item => item.PlayerExternalId).Should().Equal("11", "10");

        var saved = await _service.SaveAsync(CancellationToken.None);

        saved.StagingReady.Should().BeFalse();
        saved.Published.Should().BeTrue();
        saved.StoredCount.Should().Be(2);
        _feed.Offsets.Should().Equal(0, 100);
        _snapshots.Saved!.Items.Select(item => item.PlayerExternalId).Should().Equal("10", "11");
        (await _service.SearchAsync(null, null, null, 1, CancellationToken.None)).Items
            .Select(item => item.PlayerExternalId).Should().Equal("11", "10");
    }

    [Fact]
    public async Task Completed_fetch_stores_every_row_whether_or_not_it_exists_in_the_game()
    {
        await _service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);
        var known = Transfer("10", "Pedro Lima", new DateOnly(2026, 9, 1), "wolves", "Wolverhampton", "sp", "São Paulo", "Empréstimo", "Brasileirão");
        var unknown = Transfer("11", "Sem Cadastro", new DateOnly(2026, 9, 2), "a", "Atlas", "b", "Benfica", "Venda", "Liga Portugal");
        _feed.Pages.Enqueue(new BzzoiroWindowPage([known, unknown], 1, true, null));

        var pulled = await _service.FetchAsync(CancellationToken.None);
        (await _service.SearchAsync(null, null, null, 1, CancellationToken.None)).Items.Should().BeEmpty();

        var stored = await _service.SaveAsync(CancellationToken.None);
        var page = await _service.SearchAsync(null, null, null, 1, CancellationToken.None);

        pulled.StagingReady.Should().BeTrue();
        pulled.Published.Should().BeFalse();
        stored.Published.Should().BeTrue();
        stored.StoredCount.Should().Be(2);
        page.Items.Select(item => item.PlayerName).Should().Equal("Sem Cadastro", "Pedro Lima");
        (await _service.SearchAsync(null, null, "Sem Cadastro", 1, CancellationToken.None)).Items.Should().ContainSingle();
        (await _service.SearchAsync("São Paulo", null, null, 1, CancellationToken.None)).Items.Should().ContainSingle();
        (await _service.SearchAsync(null, "Liga Portugal", null, 1, CancellationToken.None)).Items.Should().ContainSingle();
        (await _service.SearchAsync(null, "liga que não veio", null, 1, CancellationToken.None)).Items.Should().BeEmpty();

        await _service.SetPeriodAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), CancellationToken.None);
        _feed.Pages.Enqueue(new BzzoiroWindowPage(
            [Transfer("12", "Outro", new DateOnly(2026, 7, 2), "c", "C", "d", "D")],
            40,
            false,
            "A cota acabou."));
        var paused = await _service.FetchAsync(CancellationToken.None);

        paused.Published.Should().BeTrue();
        paused.StoredCount.Should().Be(2);
        paused.PauseReason.Should().Be("A cota acabou.");
        (await _service.SearchAsync(null, null, "Pedro", 1, CancellationToken.None)).Items.Should().ContainSingle();
        _snapshots.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Changing_the_period_discards_the_resume_buffer()
    {
        await _service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);
        _feed.Pages.Enqueue(new BzzoiroWindowPage(
            [Transfer("10", "Pedro Lima", new DateOnly(2026, 8, 2), "a", "A", "b", "B")],
            100,
            false,
            "A cota acabou."));
        await _service.FetchAsync(CancellationToken.None);

        var changed = await _service.SetPeriodAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), CancellationToken.None);

        changed.ResumePages.Should().Be(0);
        changed.PeriodFrom.Should().Be(new DateOnly(2026, 6, 1));
    }

    [Fact]
    public async Task Fetch_reads_the_remaining_pages_together_and_keeps_source_order()
    {
        var feed = new OffsetFeed();
        feed.Set(0, new BzzoiroWindowPage([Row("0"), Row("1")], 2, false, null, 6));
        feed.Set(2, new BzzoiroWindowPage([Row("2"), Row("3")], 4, false, null, 6));
        feed.Set(4, new BzzoiroWindowPage([Row("4"), Row("5")], 6, true, null, 6));
        using var scratch = new ScratchDb();
        var snapshots = new MemorySnapshots();
        var service = ServiceFor(scratch, feed, snapshots);
        await service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);

        var pulled = await service.FetchAsync(CancellationToken.None);
        var stored = await service.SaveAsync(CancellationToken.None);

        pulled.Published.Should().BeFalse();
        pulled.StagingCount.Should().Be(6);
        stored.Published.Should().BeTrue();
        stored.StoredCount.Should().Be(6);
        feed.MaxInFlight.Should().BeGreaterThan(1);
        snapshots.Saved!.Items.Select(item => item.PlayerExternalId).Should().Equal("0", "1", "2", "3", "4", "5");
    }

    [Fact]
    public async Task Fetch_keeps_the_prefix_when_a_later_page_answers_before_a_paused_one()
    {
        var feed = new OffsetFeed();
        feed.Set(0, new BzzoiroWindowPage([Row("0")], 1, false, null, 3));
        feed.Set(1, new BzzoiroWindowPage([], 1, false, "A cota acabou.", 3));
        feed.Set(2, new BzzoiroWindowPage([Row("2")], 3, true, null, 3));
        using var scratch = new ScratchDb();
        var snapshots = new MemorySnapshots();
        var service = ServiceFor(scratch, feed, snapshots);
        await service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);

        var paused = await service.FetchAsync(CancellationToken.None);

        paused.Published.Should().BeFalse();
        paused.ResumePages.Should().Be(1);
        paused.PauseReason.Should().Be("A cota acabou.");
        snapshots.Saves.Should().Be(0);
        feed.Requested.Should().BeEquivalentTo([0, 1, 2]);
    }

    [Fact]
    public async Task Fetch_does_not_ask_for_pages_beyond_the_remaining_quota()
    {
        var feed = new OffsetFeed();
        feed.Set(0, new BzzoiroWindowPage([Row("0"), Row("1")], 2, false, null, 8, 1));
        feed.Set(2, new BzzoiroWindowPage([Row("2"), Row("3")], 4, false, null, 8, 0));
        using var scratch = new ScratchDb();
        var service = ServiceFor(scratch, feed, new MemorySnapshots());
        await service.SetPeriodAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 11), CancellationToken.None);

        var paused = await service.FetchAsync(CancellationToken.None);

        paused.Published.Should().BeFalse();
        paused.PauseReason.Should().Contain("cota");
        feed.Requested.Should().Equal(0, 2);
    }

    [Fact]
    public async Task Save_without_a_pull_does_not_replace_the_user_view()
    {
        var act = () => _service.SaveAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*datas*");
        _snapshots.Saves.Should().Be(0);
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

    private PublishedWindowService ServiceFor(ScratchDb scratch, IBzzoiroWindowFeed feed, MemorySnapshots snapshots) =>
        new(
            new SqlitePublishedWindowStore(scratch.Db),
            feed,
            snapshots,
            Options.Create(new BzzoiroOptions { TransferLookbackDays = 30, MaxTransferPages = 8 }),
            new FixedClock(new DateOnly(2026, 9, 11)));

    private static ExternalTransfer Row(string playerId) =>
        Transfer(playerId, "P" + playerId, new DateOnly(2026, 9, 1), "a", "A", "b", "B");

    private static ExternalTransfer Transfer(
        string playerId,
        string name,
        DateOnly date,
        string fromId,
        string fromName,
        string toId,
        string toName,
        string? type = "Venda",
        string? league = null) =>
        new(
            FootballSources.Bzzoiro,
            playerId,
            name,
            date,
            type,
            new ExternalClub(FootballSources.Bzzoiro, fromId, fromName),
            new ExternalClub(FootballSources.Bzzoiro, toId, toName),
            LeagueName: league);

    private sealed class FixedClock : IWindowClock
    {
        public FixedClock(DateOnly today) => Today = today;
        public DateOnly Today { get; }
    }

    private sealed class ScriptedFeed : IBzzoiroWindowFeed
    {
        public Queue<BzzoiroWindowPage> Pages { get; } = new();
        public List<int> Offsets { get; } = [];

        public Task<BzzoiroWindowPage> ReadPageAsync(DateOnly from, DateOnly to, int offset, CancellationToken cancellationToken)
        {
            Offsets.Add(offset);
            return Task.FromResult(Pages.Dequeue());
        }
    }

    private sealed class MemorySnapshots : ITransferSnapshotStore
    {
        public int Saves { get; private set; }
        public TransferSnapshot? Saved { get; private set; }

        public Task SaveAsync(TransferSnapshot snapshot, CancellationToken cancellationToken)
        {
            Saves++;
            Saved = snapshot;
            return Task.CompletedTask;
        }

        public Task<TransferSnapshotPage?> QueryPageAsync(
            string source,
            string? team,
            string? league,
            string? player,
            DateOnly? dateFrom,
            DateOnly? dateTo,
            int page,
            int pageSize,
            CancellationToken cancellationToken) =>
            Task.FromResult<TransferSnapshotPage?>(null);

        public Task<TransferSnapshotPage?> QueryAllAsync(
            string source,
            string? team,
            string? league,
            string? player,
            DateOnly? dateFrom,
            DateOnly? dateTo,
            CancellationToken cancellationToken) =>
            Task.FromResult<TransferSnapshotPage?>(null);
    }

    private sealed class ScratchDb : IDisposable
    {
        private readonly string _path;

        public ScratchDb()
        {
            _path = Path.Combine(Path.GetTempPath(), $"fm-window-{Guid.NewGuid():N}.db");
            Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
            AppSchema.Ensure(Db);
        }

        public AppDbContext Db { get; }

        public void Dispose()
        {
            Db.Dispose();
            foreach (var leftover in new[] { _path, _path + "-wal", _path + "-shm" })
            {
                try { if (File.Exists(leftover)) File.Delete(leftover); } catch (IOException) { }
            }
        }
    }

    private sealed class OffsetFeed : IBzzoiroWindowFeed
    {
        private readonly Dictionary<int, BzzoiroWindowPage> _pages = [];
        private readonly object _gate = new();
        private int _inFlight;
        private int _max;

        public List<int> Requested { get; } = [];
        public int MaxInFlight => _max;

        public void Set(int offset, BzzoiroWindowPage page) => _pages[offset] = page;

        public async Task<BzzoiroWindowPage> ReadPageAsync(DateOnly from, DateOnly to, int offset, CancellationToken cancellationToken)
        {
            lock (_gate)
                Requested.Add(offset);
            var now = Interlocked.Increment(ref _inFlight);
            int seen;
            do
            {
                seen = _max;
                if (now <= seen)
                    break;
            }
            while (Interlocked.CompareExchange(ref _max, now, seen) != seen);

            try
            {
                await Task.Delay(40, cancellationToken);
                if (!_pages.TryGetValue(offset, out var page))
                    throw new InvalidOperationException($"Página {offset} não foi preparada.");
                return page;
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }
}
