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
