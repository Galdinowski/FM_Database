using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace FmMarketUpdater.Core.Tests;

public class MatchScorerTests
{
    private readonly MatchScorer _scorer = new();

    [Fact]
    public void ScorePlayer_BirthNameNationClub_GoesToReviewNeverConfirmed()
    {
        var api = new ExternalPlayer("api-football", "1", "João Silva", new DateOnly(1999, 3, 4), "Brazil", "50", "Manchester City");
        var fm = new FmPlayer(48043873, "João Silva", new DateOnly(1999, 3, 4), "Brazil", 679, "ST");

        var scored = _scorer.ScorePlayer(api, fm, sameClub: true);

        scored.Status.Should().Be(MatchStatus.ReviewRequired);
        scored.Score.Should().BeGreaterThanOrEqualTo(_scorer.MinReviewScore);
        scored.Factors.Select(f => f.Name).Should().Contain(["birth", "name_exact", "nationality", "club"]);
    }

    [Fact]
    public void Select_BelowMinimum_IsNoMatch()
    {
        var api = new ExternalPlayer("api-football", "1", "Alex", null, null, null, null);
        var fm = new FmPlayer(1, "Alex Other", null, "France", 10, null);

        var picked = _scorer.Select(api, [_scorer.ScorePlayer(api, fm, sameClub: false)]);

        picked.Status.Should().Be(MatchStatus.NoMatch);
        picked.FmPlayerShortId.Should().BeNull();
    }

    [Fact]
    public void Select_EmptyBlock_ExplainsMissingCandidates()
    {
        var api = new ExternalPlayer("api-football", "1", "Ghost", null, null, null, null);
        var picked = _scorer.Select(api, []);
        picked.Status.Should().Be(MatchStatus.NoMatch);
        picked.Factors.Should().ContainSingle(f => f.Name == "block" && f.Detail.Contains("Sem candidatos"));
    }

    [Fact]
    public void Select_CloseCandidates_StayInReviewWithTieFactor()
    {
        var api = new ExternalPlayer("api-football", "9", "John Smith", new DateOnly(2000, 1, 1), "England", "1", "Arsenal");
        var a = _scorer.ScorePlayer(api, new FmPlayer(10, "John Smith", new DateOnly(2000, 1, 1), "England", 1, null), true);
        var b = _scorer.ScorePlayer(api, new FmPlayer(11, "John Smith", new DateOnly(2000, 1, 1), "England", 1, null), true);

        var picked = _scorer.Select(api, [a, b]);
        var close = _scorer.CloseCandidates([a, b]);

        picked.Status.Should().Be(MatchStatus.ReviewRequired);
        picked.Factors.Should().Contain(f => f.Name == "tie");
        close.Should().HaveCount(2);
    }

    [Fact]
    public void KnownIdentity_IsReviewRequired()
    {
        var api = new ExternalPlayer("api-football", "276", "Neymar", null, null, null, null);
        var identity = new PlayerIdentity("api-football", "276", 48043873, "Neymar");

        var result = _scorer.ScoreKnownIdentity(api, identity);

        result.Status.Should().Be(MatchStatus.ReviewRequired);
        result.FmPlayerShortId.Should().Be(48043873);
        result.Score.Should().Be(_scorer.ExternalIdWeight);
    }

    [Fact]
    public void FromOptions_AppliesConfiguredWeights()
    {
        var scorer = MatchScorer.FromOptions(new MatchingOptions { MinReviewScore = 90, BirthDateWeight = 5 });
        scorer.MinReviewScore.Should().Be(90);
        scorer.BirthDateWeight.Should().Be(5);
    }
}

public class ChangeSetValidatorTests
{
    [Fact]
    public void Validate_KeepsNewestConfirmedAndSkipsDuplicates()
    {
        var newer = Confirmed("a", 10, new DateOnly(2026, 8, 1), 679, 868);
        var older = Confirmed("b", 10, new DateOnly(2025, 1, 1), 1, 2);
        var sameClub = Confirmed("c", 11, new DateOnly(2026, 1, 1), 679, 679);
        var review = newer with { MatchKey = "d", Status = MatchStatus.ReviewRequired, FmPlayerShortId = 12 };

        var result = new ChangeSetValidator().Validate([older, newer, sameClub, review]);

        result.Changes.Should().ContainSingle();
        result.Changes[0].Player.ShortId.Should().Be(10);
        result.Changes[0].FromClub.ShortId.Should().Be(679);
        result.Issues.Select(i => i.MatchKey).Should().Contain(["b", "c", "d"]);
    }

    [Fact]
    public void Validate_MissingClubs_IsIssue()
    {
        var match = Confirmed("x", 10, new DateOnly(2026, 1, 1), 679, 868) with { FromFmShortId = null };
        var result = new ChangeSetValidator().Validate([match]);
        result.Changes.Should().BeEmpty();
        result.Issues.Should().ContainSingle(i => i.Reason.Contains("Clubes"));
    }

    private static PlayerMatch Confirmed(string key, long fmId, DateOnly date, long from, long to) =>
        new(key, "api-football", "1", "P", date, "Transfer", "1", "A", "2", "B",
            from, "From", to, "To", fmId, "P", 100, MatchStatus.Confirmed, [], [], null, null, "team", "50", DateTimeOffset.UtcNow);
}

public class EditorXmlExporterDeterminismTests
{
    [Fact]
    public void Export_SameInputs_SameRandomId()
    {
        var exporter = new EditorXmlExporter();
        var change = new ClubChange(FmId.FromShort(48043873), FmId.FromShort(868), FmId.FromShort(679));
        var at = new DateTimeOffset(2026, 9, 1, 21, 30, 0, TimeSpan.FromHours(-3));

        var first = exporter.ExportClubChanges([change], at);
        var second = exporter.ExportClubChanges([change], at);

        first.Should().Be(second);
        first.Should().Contain($"value=\"{EditorXmlExporter.DeterministicRandomId(change, at.ToLocalTime())}\"");
    }
}

public class FootballJsonCacheKeyTests
{
    [Fact]
    public void CacheKey_StripsSecretsAndKeepsPath()
    {
        var key = FootballJson.CacheKey("sport/football/transfer?day=30&api_key=SECRET&api_token=TOK");
        key.Should().Be("sport/football/transfer?day=30");
        key.Should().NotContain("SECRET");
    }

    [Fact]
    public void CacheKey_WithoutQuery_IsUnchanged()
    {
        FootballJson.CacheKey("transfers").Should().Be("transfers");
    }

    [Fact]
    public void PathWithoutQuery_DropsQuerystring()
    {
        FootballJson.PathWithoutQuery("teams?search=city").Should().Be("teams");
    }
}

public class HttpCachePolicyTests
{
    private readonly HttpCachePolicy _policy = new(new HttpCacheOptions
    {
        TransferTtlHours = 12,
        PlayerTtlHours = 48,
        TeamTtlHours = 72
    });

    [Theory]
    [InlineData("transfers?team=50", 12)]
    [InlineData("players?team=50", 48)]
    [InlineData("teams?search=city", 72)]
    [InlineData("clubs/search/city", 72)]
    [InlineData("other", 12)]
    public void ForRelative_UsesPathTtl(string path, int hours)
    {
        _policy.ForRelative(path).Should().Be(TimeSpan.FromHours(hours));
    }

    [Fact]
    public void TransferTtl_FloorsAtOneHour()
    {
        new HttpCachePolicy(new HttpCacheOptions { TransferTtlHours = 0 }).TransferTtl.Should().Be(TimeSpan.FromHours(1));
    }
}

public class PlayerMatchKeyTests
{
    [Fact]
    public void Create_JoinsStableParts()
    {
        PlayerMatchKey.Create(" api-football ", " 276 ", new DateOnly(2017, 8, 3), "541", "85")
            .Should().Be("api-football|276|2017-08-03|541|85");
    }

    [Fact]
    public void Create_AllowsMissingDateAndClubs()
    {
        PlayerMatchKey.Create("api-football", "1", null, null, null)
            .Should().Be("api-football|1|||");
    }
}

public class PlayerMatchServiceTests
{
    [Fact]
    public async Task Sync_UsesCatalogCandidate_ButDoesNotConfirm()
    {
        var fm = new FmPlayer(48043873, "Neymar", new DateOnly(1992, 2, 5), "Brazil", 868, "AM");
        var service = CreateService([NeymarMove()], [fm], [], out var store, out _);

        var matches = await service.SyncTeamAsync("api-football", "85", false, CancellationToken.None);

        matches.Should().ContainSingle();
        matches[0].Status.Should().Be(MatchStatus.ReviewRequired);
        matches[0].FmPlayerShortId.Should().Be(48043873);
        (await store.QueryAsync(null, MatchStatus.Confirmed, null, null, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Confirm_ThenExport_OnlyConfirmedGoesToXml()
    {
        var fm = new FmPlayer(48043873, "Neymar", new DateOnly(1992, 2, 5), "Brazil", 868, "AM");
        var service = CreateService([NeymarMove()], [fm], [], out var store, out var export);

        var synced = await service.SyncTeamAsync("api-football", "85", false, CancellationToken.None);
        await service.ConfirmAsync(synced[0].MatchKey, CancellationToken.None);

        var result = await export.ExportConfirmedAsync("api-football", "team", "85", CancellationToken.None);

        result.Xml.Should().NotBeNullOrWhiteSpace();
        result.Items.Count(x => x.Change is not null).Should().Be(1);
        (await store.GetAsync(synced[0].MatchKey, CancellationToken.None))!.Status.Should().Be(MatchStatus.Confirmed);
    }

    [Fact]
    public async Task Confirm_WithoutUid_Throws()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "9", "Unknown", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Barcelona"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Paris Saint Germain"));
        var service = CreateService([transfer], [], [], out _, out _);
        var synced = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);

        var act = () => service.ConfirmAsync(synced[0].MatchKey, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Unique ID*");
    }

    [Fact]
    public async Task AssignClubs_ResolvesDatabaseClubs_ThenConfirmExports()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "9", "Unknown", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Nowhere FC"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Elsewhere FC"));
        var service = CreateService([transfer], [], [], out _, out var export);
        var synced = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);
        synced[0].FromFmShortId.Should().BeNull();
        synced[0].ToFmShortId.Should().BeNull();

        var withOrigin = await service.AssignClubsAsync(synced[0].MatchKey, 131, null, CancellationToken.None);
        withOrigin.FromFmName.Should().Be("Barcelona");
        withOrigin.ToFmShortId.Should().BeNull();

        var withClubs = await service.AssignClubsAsync(synced[0].MatchKey, null, 868, CancellationToken.None);
        withClubs.FromFmShortId.Should().Be(131);
        withClubs.ToFmName.Should().Be("Paris Saint Germain");
        withClubs.Factors.Should().Contain(factor => factor.Name == "manual_club");

        var bound = await service.AssignUidAsync(synced[0].MatchKey, 99, "Unknown", CancellationToken.None);
        await service.ConfirmAsync(bound.MatchKey, CancellationToken.None);
        var result = await export.ExportConfirmedAsync("api-football", "team", "2", CancellationToken.None);

        result.Items.Count(item => item.Change is not null).Should().Be(1);
    }

    [Fact]
    public async Task AssignClubs_RejectsUnknownOrIdenticalClubs()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "9", "Unknown", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Nowhere FC"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Elsewhere FC"));
        var service = CreateService([transfer], [], [], out _, out _);
        var synced = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);

        var missing = () => service.AssignClubsAsync(synced[0].MatchKey, null, null, CancellationToken.None);
        await missing.Should().ThrowAsync<InvalidOperationException>().WithMessage("*origem ou*destino*");

        var unknown = () => service.AssignClubsAsync(synced[0].MatchKey, 404, null, CancellationToken.None);
        await unknown.Should().ThrowAsync<InvalidOperationException>().WithMessage("*não está na database*");

        var same = () => service.AssignClubsAsync(synced[0].MatchKey, 131, 131, CancellationToken.None);
        await same.Should().ThrowAsync<InvalidOperationException>().WithMessage("*mesmo clube*");
    }

    [Fact]
    public async Task AssignUid_KeepsReviewUntilConfirm()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "9", "Unknown", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Barcelona"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Paris Saint Germain"));
        var service = CreateService([transfer], [], [], out _, out _);
        var synced = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);

        var bound = await service.AssignUidAsync(synced[0].MatchKey, 99, "Unknown", CancellationToken.None);

        bound.Status.Should().Be(MatchStatus.ReviewRequired);
        bound.FmPlayerShortId.Should().Be(99);
        bound.Factors.Should().Contain(f => f.Name == "manual_uid");
    }

    [Fact]
    public async Task Reject_IsExcludedFromExport()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "1", "Someone", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Barcelona"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Paris Saint Germain"));
        var service = CreateService(
            [transfer],
            [],
            [new PlayerIdentity(FootballSources.ApiFootball, "1", 99, "Someone")],
            out _,
            out var export);

        var synced = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);
        await service.RejectAsync(synced[0].MatchKey, CancellationToken.None);
        var result = await export.ExportConfirmedAsync("api-football", "team", "2", CancellationToken.None);

        result.Xml.Should().BeNull();
        result.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Resync_PreservesConfirmedDecision()
    {
        var transfer = new ExternalTransfer(
            FootballSources.ApiFootball, "1", "Someone", new DateOnly(2026, 1, 1), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "1", "Barcelona"),
            new ExternalClub(FootballSources.ApiFootball, "2", "Paris Saint Germain"));
        var service = CreateService(
            [transfer],
            [],
            [new PlayerIdentity(FootballSources.ApiFootball, "1", 99, "Someone")],
            out _,
            out _);

        var first = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);
        await service.ConfirmAsync(first[0].MatchKey, CancellationToken.None);
        var second = await service.SyncTeamAsync("api-football", "2", false, CancellationToken.None);

        second[0].Status.Should().Be(MatchStatus.Confirmed);
        second[0].FmPlayerShortId.Should().Be(99);
    }

    [Fact]
    public async Task SyncLatest_UsesCurrentScope()
    {
        var fm = new FmPlayer(48043873, "Neymar", new DateOnly(1992, 2, 5), "Brazil", 868, "AM");
        var service = CreateService([NeymarMove()], [fm], [], out _, out _);

        var matches = await service.SyncLatestAsync("api-football", false, CancellationToken.None);

        matches.Should().ContainSingle();
        matches[0].ScopeKind.Should().Be("latest");
        matches[0].ScopeId.Should().Be("current");
        matches[0].PlayerName.Should().Be("Neymar");
    }

    [Fact]
    public async Task Confirm_UnknownKey_Throws()
    {
        var service = CreateService([], [], [], out _, out _);
        var act = () => service.ConfirmAsync("missing", CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*não encontrado*");
    }

    private static ExternalTransfer NeymarMove() =>
        new(FootballSources.ApiFootball, "276", "Neymar", new DateOnly(2017, 8, 3), "Transfer",
            new ExternalClub(FootballSources.ApiFootball, "541", "Barcelona"),
            new ExternalClub(FootballSources.ApiFootball, "85", "Paris Saint Germain"));

    private static IPlayerMatchService CreateService(
        IReadOnlyList<ExternalTransfer> transfers,
        IReadOnlyList<FmPlayer> players,
        IReadOnlyList<PlayerIdentity> identities,
        out MemoryMatchStore matches,
        out ITransferExportService export)
    {
        var provider = new FakeFootballProvider(transfers);
        var router = new FootballDataRouter([provider]);
        matches = new MemoryMatchStore();
        var service = new PlayerMatchService(
            router,
            new FakeClubCatalog(),
            new MemoryIdentityStore(identities),
            new MemoryPlayerCatalog(players),
            matches,
            new MemoryCursorStore(),
            new MemoryCacheContext(),
            new MatchScorer(),
            NullLogger<PlayerMatchService>.Instance);
        export = new TransferExportService(
            service, matches, new ChangeSetValidator(), new EditorXmlExporter(), new MemoryMetrics(),
            NullLogger<TransferExportService>.Instance);
        return service;
    }
}

public class TransferSearchServiceTests
{
    [Fact]
    public async Task Search_ReturnsFullSnapshotWithPageSizeHint()
    {
        var transfers = Enumerable.Range(1, 25).Select(i => Move($"Jogador {i:00}", "Club A", "Club B", "Premier League")).ToList();
        var service = new TransferSearchService(new FootballDataRouter([new FakeFootballProvider(transfers)]), new MemoryTransferSnapshots(), new TransferFetchNotice());

        var snapshot = await service.SearchAsync(new TransferSearchQuery("api-football", null, null, null, 2), CancellationToken.None);

        snapshot.PageSize.Should().Be(20);
        snapshot.Total.Should().Be(25);
        snapshot.PageCount.Should().Be(2);
        snapshot.Page.Should().Be(2);
        snapshot.Items.Should().HaveCount(5);
        snapshot.Items[0].PlayerName.Should().Be("Jogador 21");

        var all = await service.ListAllAsync(new TransferSearchQuery("api-football", null, null, null), CancellationToken.None);
        all.Total.Should().Be(25);
        all.Items.Should().HaveCount(25);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        snapshot.DateTo.Should().Be(today);
        snapshot.DateFrom.Should().Be(today.AddDays(-30));
    }

    [Fact]
    public async Task Search_FiltersTeamLeagueAndPlayer()
    {
        var transfers = new List<ExternalTransfer>
        {
            Move("Neymar", "Barcelona", "Paris Saint Germain", "Ligue 1"),
            Move("Messi", "Barcelona", "Inter Miami", "MLS"),
            Move("Haaland", "Borussia Dortmund", "Manchester City", "Premier League")
        };
        var service = new TransferSearchService(new FootballDataRouter([new FakeFootballProvider(transfers)]), new MemoryTransferSnapshots(), new TransferFetchNotice());

        var byPlayer = await service.SearchAsync(new TransferSearchQuery("api-football", null, null, "messi", 1), CancellationToken.None);
        byPlayer.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Messi");

        var byTeam = await service.SearchAsync(new TransferSearchQuery("api-football", "barcelona", null, null, 1), CancellationToken.None);
        byTeam.Total.Should().Be(2);

        var byLeague = await service.SearchAsync(new TransferSearchQuery("api-football", null, "premier", null, 1), CancellationToken.None);
        byLeague.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Haaland");
    }

    [Fact]
    public async Task Search_FiltersByTransferDate()
    {
        var transfers = new List<ExternalTransfer>
        {
            Move("Early", "A", "B", "Ligue 1", new DateOnly(2026, 7, 1)),
            Move("Mid", "A", "B", "Ligue 1", new DateOnly(2026, 8, 15)),
            Move("Late", "A", "B", "Ligue 1", new DateOnly(2026, 9, 8))
        };
        var service = new TransferSearchService(new FootballDataRouter([new FakeFootballProvider(transfers)]), new MemoryTransferSnapshots(), new TransferFetchNotice());

        var August = await service.SearchAsync(
            new TransferSearchQuery("api-football", null, null, null, 1, 20, new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31)),
            CancellationToken.None);

        August.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Mid");
        August.DateFrom.Should().Be(new DateOnly(2026, 8, 1));
        August.DateTo.Should().Be(new DateOnly(2026, 8, 31));
    }

    [Fact]
    public async Task Search_WithoutSource_UsesLatestCapableProvider()
    {
        var api = new FakeFootballProvider(
            [Move("Neymar", "Barcelona", "Paris Saint Germain", "Ligue 1")],
            source: FootballSources.ApiFootball,
            supportsLatestTransfers: false);
        var bzzoiro = new FakeFootballProvider(
            [Move("Yamal", "Barcelona", "Paris Saint Germain", "La Liga")],
            source: FootballSources.Bzzoiro);
        var service = new TransferSearchService(new FootballDataRouter([api, bzzoiro]), new MemoryTransferSnapshots(), new TransferFetchNotice());

        var snapshot = await service.SearchAsync(new TransferSearchQuery(null, null, null, null, Refresh: true), CancellationToken.None);

        snapshot.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Yamal");
        bzzoiro.LastTransferMode.Should().Be("latest");
        api.LastTransferMode.Should().BeNull();
    }

    [Fact]
    public async Task Search_SourceWithoutGlobalFeed_ThrowsUnlessIdIsGiven()
    {
        var api = new FakeFootballProvider(
            [Move("Neymar", "541", "85", "Ligue 1")],
            source: FootballSources.ApiFootball,
            supportsLatestTransfers: false);
        var service = new TransferSearchService(new FootballDataRouter([api]), new MemoryTransferSnapshots(), new TransferFetchNotice());

        var act = () => service.SearchAsync(new TransferSearchQuery("api-football", null, null, null), CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*feed global*");

        var byTeam = await service.SearchAsync(
            new TransferSearchQuery("api-football", "541", null, null), CancellationToken.None);
        byTeam.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Neymar");
        api.LastTransferMode.Should().Be("team");
    }

    [Fact]
    public void TransferDateWindow_RejectsInvertedAndOversizeRange()
    {
        var today = new DateOnly(2026, 9, 9);
        var actInverted = () => TransferDateWindow.Resolve(new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 1), 30, today);
        actInverted.Should().Throw<InvalidOperationException>().WithMessage("*inicial*");

        var actSpan = () => TransferDateWindow.Resolve(new DateOnly(2025, 1, 1), today, 30, today);
        actSpan.Should().Throw<InvalidOperationException>().WithMessage("*365*");
    }

    [Fact]
    public void TransferWindowPresets_CoverEuropeArabAndSouthAmerica2026()
    {
        TransferWindowPresets.All.Should().HaveCount(3);

        var europa = TransferWindowPresets.All.Should().ContainSingle(w => w.Id == "europa").Subject;
        europa.From.Should().Be(new DateOnly(2026, 6, 15));
        europa.To.Should().Be(new DateOnly(2026, 9, 15));

        var arabe = TransferWindowPresets.All.Should().ContainSingle(w => w.Id == "arabe").Subject;
        arabe.From.Should().Be(new DateOnly(2026, 7, 22));
        arabe.To.Should().Be(new DateOnly(2026, 10, 12));

        var sul = TransferWindowPresets.All.Should().ContainSingle(w => w.Id == "sul-americana").Subject;
        sul.From.Should().Be(new DateOnly(2026, 7, 9));
        sul.To.Should().Be(new DateOnly(2026, 9, 11));
    }

    [Fact]
    public void TransferDateWindow_DefaultsLookbackAndCapsFutureEnd()
    {
        var today = new DateOnly(2026, 9, 9);
        var resolved = TransferDateWindow.Resolve(null, new DateOnly(2026, 12, 1), 12, today);
        resolved.From.Should().Be(new DateOnly(2026, 8, 28));
        resolved.To.Should().Be(today);
    }

    [Fact]
    public async Task Search_BzzoiroWithoutRefresh_ReadsStoredSnapshot()
    {
        var bzzoiro = new FakeFootballProvider(
            [Move("Novo", "A", "B", "Liga")],
            source: FootballSources.Bzzoiro);
        var store = new MemoryTransferSnapshots();
        await store.SaveAsync(new TransferSnapshot(
            FootballSources.Bzzoiro,
            new DateOnly(2026, 7, 20),
            new DateOnly(2026, 9, 11),
            DateTimeOffset.Parse("2026-09-12T00:00:00Z"),
            [Move("Guardado", "Sao Paulo", "Getafe", "Brasileirao", new DateOnly(2026, 8, 6))]), CancellationToken.None);
        var service = new TransferSearchService(new FootballDataRouter([bzzoiro]), store, new TransferFetchNotice());

        var page = await service.SearchAsync(
            new TransferSearchQuery(FootballSources.Bzzoiro, "sao paulo", null, null),
            CancellationToken.None);

        page.Stored.Should().BeTrue();
        page.Items.Should().ContainSingle().Which.PlayerName.Should().Be("Guardado");
        bzzoiro.LastTransferMode.Should().BeNull();
    }

    private static ExternalTransfer Move(string player, string from, string to, string league, DateOnly? date = null) =>
        new(
            FootballSources.ApiFootball,
            player,
            player,
            date ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
            "Transfer",
            new ExternalClub(FootballSources.ApiFootball, from, from),
            new ExternalClub(FootballSources.ApiFootball, to, to),
            league,
            league);
}

internal sealed class MemoryTransferSnapshots : ITransferSnapshotStore
{
    public TransferSnapshot? Current { get; private set; }

    public Task<TransferSnapshotPage?> QueryPageAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (Current is null || Current.Source != source)
            return Task.FromResult<TransferSnapshotPage?>(null);
        var filtered = Filter(dateFrom ?? Current.DateFrom, dateTo ?? Current.DateTo, team, league, player);
        var size = Math.Clamp(pageSize, 1, 80);
        var slice = filtered.Skip(Math.Max(0, page - 1) * size).Take(size).ToList();
        return Task.FromResult<TransferSnapshotPage?>(new TransferSnapshotPage(Current.DateFrom, Current.DateTo, Current.FetchedAt, filtered.Count, slice));
    }

    public Task<TransferSnapshotPage?> QueryAllAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken)
    {
        if (Current is null || Current.Source != source)
            return Task.FromResult<TransferSnapshotPage?>(null);
        var from = dateFrom ?? Current.DateFrom;
        var to = dateTo ?? Current.DateTo;
        var filtered = Filter(from, to, team, league, player);
        return Task.FromResult<TransferSnapshotPage?>(new TransferSnapshotPage(Current.DateFrom, Current.DateTo, Current.FetchedAt, filtered.Count, filtered));
    }

    public Task SaveAsync(TransferSnapshot snapshot, CancellationToken cancellationToken)
    {
        Current = snapshot;
        return Task.CompletedTask;
    }

    private List<ExternalTransfer> Filter(DateOnly from, DateOnly to, string? team, string? league, string? player) =>
        Current!.Items.Where(item =>
            Contains(item.From?.Name, item.To?.Name, item.From?.ExternalId, item.To?.ExternalId, team) &&
            Contains(item.PlayerName, null, item.PlayerExternalId, null, player) &&
            Contains(item.LeagueName, null, item.LeagueId, null, league) &&
            (item.Date is null || (item.Date >= from && item.Date <= to))).ToList();

    private static bool Contains(string? leftName, string? rightName, string? leftId, string? rightId, string? needle)
    {
        if (string.IsNullOrWhiteSpace(needle))
            return true;
        var trimmed = needle.Trim();
        if (trimmed.All(char.IsAsciiDigit))
            return string.Equals(leftId, trimmed, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(rightId, trimmed, StringComparison.OrdinalIgnoreCase);
        var normal = NameNormalizer.Normalize(trimmed);
        return NameNormalizer.Normalize(leftName).Contains(normal, StringComparison.Ordinal) ||
               NameNormalizer.Normalize(rightName).Contains(normal, StringComparison.Ordinal);
    }
}
