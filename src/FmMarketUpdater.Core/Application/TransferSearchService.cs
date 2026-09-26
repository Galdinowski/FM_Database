using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class TransferSearchService : ITransferSearchService
{
    public const int PageSize = 20;

    private readonly IFootballDataRouter _router;
    private readonly ITransferSnapshotStore _snapshots;
    private readonly ITransferFetchNotice _notice;

    public TransferSearchService(IFootballDataRouter router, ITransferSnapshotStore snapshots, ITransferFetchNotice notice)
    {
        _router = router;
        _snapshots = snapshots;
        _notice = notice;
    }

    public async Task<TransferSearchPage> SearchAsync(TransferSearchQuery query, CancellationToken cancellationToken)
    {
        var provider = _router.Resolve(string.IsNullOrWhiteSpace(query.Source) ? _router.DefaultLatestSource : query.Source);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (from, to) = TransferDateWindow.Resolve(
            query.DateFrom, query.DateTo, provider.TransferLookbackDays, today);

        if (provider.Source == FootballSources.Bzzoiro && !query.Refresh)
            return await ReadStoredPageAsync(provider.Source, query, from, to, cancellationToken);

        var transfers = await LoadTransfersAsync(provider, query, from, to, cancellationToken);
        if (provider.Source == FootballSources.Bzzoiro)
        {
            var fetchedAt = DateTimeOffset.UtcNow;
            await _snapshots.SaveAsync(new TransferSnapshot(provider.Source, from, to, fetchedAt, transfers), cancellationToken);
            var saved = await ReadStoredPageAsync(provider.Source, query, from, to, cancellationToken);
            return saved with { Warning = _notice.Warning };
        }
        var filtered = Filter(transfers, query, from, to, provider.SupportsTransferWindow);
        return Page(filtered, query.Page, PageSize, from, to);
    }

    public async Task<TransferSearchPage> ListAllAsync(TransferSearchQuery query, CancellationToken cancellationToken)
    {
        var provider = _router.Resolve(string.IsNullOrWhiteSpace(query.Source) ? _router.DefaultLatestSource : query.Source);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (from, to) = TransferDateWindow.Resolve(
            query.DateFrom, query.DateTo, provider.TransferLookbackDays, today);

        if (provider.Source == FootballSources.Bzzoiro && !query.Refresh)
            return await ReadStoredAllAsync(provider.Source, query, from, to, cancellationToken);

        var transfers = await LoadTransfersAsync(provider, query, from, to, cancellationToken);
        if (provider.Source == FootballSources.Bzzoiro)
        {
            var fetchedAt = DateTimeOffset.UtcNow;
            await _snapshots.SaveAsync(new TransferSnapshot(provider.Source, from, to, fetchedAt, transfers), cancellationToken);
            var saved = await ReadStoredAllAsync(provider.Source, query, from, to, cancellationToken);
            return saved with { Warning = _notice.Warning };
        }

        var filtered = Filter(transfers, query, from, to, provider.SupportsTransferWindow);
        return Page(filtered, 1, Math.Max(1, filtered.Count), from, to);
    }

    private async Task<TransferSearchPage> ReadStoredPageAsync(
        string source,
        TransferSearchQuery query,
        DateOnly fallbackFrom,
        DateOnly fallbackTo,
        CancellationToken cancellationToken)
    {
        var stored = await _snapshots.QueryPageAsync(
            source,
            query.Team,
            query.League,
            query.Player,
            query.DateFrom,
            query.DateTo,
            query.Page,
            PageSize,
            cancellationToken);
        if (stored is null)
            return new TransferSearchPage(1, PageSize, 0, 0, [], fallbackFrom, fallbackTo);
        var pageCount = stored.Total == 0 ? 0 : (int)Math.Ceiling(stored.Total / (double)PageSize);
        var page = Math.Clamp(query.Page, 1, Math.Max(1, pageCount));
        return new TransferSearchPage(page, PageSize, stored.Total, pageCount, stored.Items, stored.DateFrom, stored.DateTo, stored.FetchedAt, true);
    }

    private async Task<TransferSearchPage> ReadStoredAllAsync(
        string source,
        TransferSearchQuery query,
        DateOnly fallbackFrom,
        DateOnly fallbackTo,
        CancellationToken cancellationToken)
    {
        var stored = await _snapshots.QueryAllAsync(
            source,
            query.Team,
            query.League,
            query.Player,
            query.DateFrom,
            query.DateTo,
            cancellationToken);
        if (stored is null)
            return new TransferSearchPage(1, PageSize, 0, 0, [], fallbackFrom, fallbackTo);
        return new TransferSearchPage(1, Math.Max(1, stored.Items.Count), stored.Total, stored.Total == 0 ? 0 : 1, stored.Items, stored.DateFrom, stored.DateTo, stored.FetchedAt, true);
    }

    private static List<ExternalTransfer> Filter(
        IReadOnlyList<ExternalTransfer> transfers,
        TransferSearchQuery query,
        DateOnly from,
        DateOnly to,
        bool supportsWindow)
    {
        var clipDates = query.DateFrom is not null || query.DateTo is not null || supportsWindow;
        return transfers.Where(transfer =>
            MatchesTeam(transfer, query.Team) &&
            MatchesPlayer(transfer, query.Player) &&
            MatchesLeague(transfer, query.League) &&
            (!clipDates || MatchesDate(transfer, from, to))).ToList();
    }

    private static TransferSearchPage Page(
        IReadOnlyList<ExternalTransfer> filtered,
        int requestedPage,
        int pageSize,
        DateOnly from,
        DateOnly to)
    {
        var size = Math.Max(1, pageSize);
        var pageCount = filtered.Count == 0 ? 0 : (int)Math.Ceiling(filtered.Count / (double)size);
        var page = Math.Clamp(requestedPage, 1, Math.Max(1, pageCount));
        var slice = filtered.Skip((page - 1) * size).Take(size).ToList();
        return new TransferSearchPage(page, size, filtered.Count, pageCount, slice, from, to);
    }

    private static Task<IReadOnlyList<ExternalTransfer>> LoadTransfersAsync(
        IFootballDataProvider provider,
        TransferSearchQuery query,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        if (provider.SupportsLatestTransfers)
            return provider.GetLatestTransfersAsync(from, to, cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.Player) && LooksLikeId(query.Player))
            return provider.GetTransfersByPlayerAsync(query.Player.Trim(), cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.Team) && LooksLikeId(query.Team))
            return provider.GetTransfersByTeamAsync(query.Team.Trim(), cancellationToken);

        throw new InvalidOperationException(
            $"{provider.DisplayName} não tem feed global de transferências atuais. Indica teamId ou playerId, ou usa a fonte Bzzoiro.");
    }

    private static bool MatchesTeam(ExternalTransfer transfer, string? team)
    {
        if (string.IsNullOrWhiteSpace(team))
            return true;
        if (LooksLikeId(team))
            return SameId(transfer.From?.ExternalId, team) || SameId(transfer.To?.ExternalId, team);
        return Contains(transfer.From?.Name, team) || Contains(transfer.To?.Name, team);
    }

    private static bool MatchesPlayer(ExternalTransfer transfer, string? player)
    {
        if (string.IsNullOrWhiteSpace(player))
            return true;
        if (LooksLikeId(player) && SameId(transfer.PlayerExternalId, player))
            return true;
        return Contains(transfer.PlayerName, player);
    }

    private static bool MatchesLeague(ExternalTransfer transfer, string? league)
    {
        if (string.IsNullOrWhiteSpace(league))
            return true;
        if (LooksLikeId(league) && SameId(transfer.LeagueId, league))
            return true;
        return Contains(transfer.LeagueName, league);
    }

    private static bool MatchesDate(ExternalTransfer transfer, DateOnly from, DateOnly to)
    {
        if (transfer.Date is not { } date)
            return true;
        return date >= from && date <= to;
    }

    private static bool Contains(string? haystack, string needle)
    {
        var left = NameNormalizer.Normalize(haystack);
        var right = NameNormalizer.Normalize(needle);
        return right.Length > 0 && left.Contains(right, StringComparison.Ordinal);
    }

    private static bool SameId(string? left, string right) =>
        !string.IsNullOrWhiteSpace(left) &&
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeId(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
            return false;
        foreach (var ch in trimmed)
        {
            if (!char.IsAsciiDigit(ch))
                return false;
        }

        return true;
    }
}
