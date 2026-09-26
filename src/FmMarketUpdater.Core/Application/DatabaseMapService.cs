using System.Collections.Concurrent;
using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Logging;

namespace FmMarketUpdater.Core.Application;

public static class DatabaseMapJoiner
{
    public static DatabaseMapJoin Join(
        IReadOnlyList<FmMappedPlayer> players,
        IReadOnlyList<ExternalTransfer> transfers,
        IReadOnlyList<FmMappedClub> clubs)
    {
        var clubIndex = LiveClubIndex.Create(clubs);
        var byName = new Dictionary<string, List<FmMappedPlayer>>(StringComparer.Ordinal);
        var named = 0;
        foreach (var player in players)
        {
            if (!IsNamedActual(player))
                continue;
            var key = NameNormalizer.Normalize(DisplayName(player));
            if (key.Length == 0)
                continue;
            named++;
            if (!byName.TryGetValue(key, out var list))
            {
                list = [];
                byName[key] = list;
            }

            list.Add(player);
        }

        var changes = new List<ClubChange>();
        var exportedPlayerIds = new List<string>();
        var rows = new List<DatabaseMapRow>();
        var seen = new HashSet<long>();
        var clubsByName = new Dictionary<string, NamedFmEntity?>(StringComparer.Ordinal);
        NamedFmEntity? ResolveClub(string? name)
        {
            var key = name ?? "";
            if (clubsByName.TryGetValue(key, out var found))
                return found;
            found = clubIndex.Resolve(name);
            clubsByName[key] = found;
            return found;
        }
        var ambiguous = 0;
        var unmatched = 0;
        var unresolved = 0;
        foreach (var transfer in transfers.OrderByDescending(transfer => transfer.Date ?? DateOnly.MinValue))
        {
            var key = NameNormalizer.Normalize(transfer.PlayerName);
            if (key.Length == 0 || !byName.TryGetValue(key, out var hits))
            {
                unmatched++;
                rows.Add(Row(transfer, transfer.PlayerName, null, transfer.From?.Name, transfer.To?.Name, "sem jogador na database"));
                continue;
            }

            if (hits.Count != 1)
            {
                ambiguous++;
                rows.Add(Row(transfer, transfer.PlayerName, null, transfer.From?.Name, transfer.To?.Name, "nome ambíguo na database"));
                continue;
            }

            var player = hits[0];
            if (!seen.Add(player.Uid))
            {
                rows.Add(Row(transfer, DisplayName(player), player.Uid, transfer.From?.Name, transfer.To?.Name, "já coberto por transferência mais recente"));
                continue;
            }

            var from = ResolveClub(transfer.From?.Name);
            var to = ResolveClub(transfer.To?.Name);
            if (from is null || to is null || from.Id.ShortId == to.Id.ShortId)
            {
                unresolved++;
                rows.Add(Row(
                    transfer,
                    DisplayName(player),
                    player.Uid,
                    transfer.From?.Name,
                    transfer.To?.Name,
                    "clube FM não resolvido"));
                continue;
            }

            changes.Add(new ClubChange(FmId.FromShort(player.Uid), from.Id, to.Id));
            exportedPlayerIds.Add(transfer.PlayerExternalId);
            rows.Add(Row(transfer, DisplayName(player), player.Uid, from.Name, to.Name, "exportado"));
        }

        static DatabaseMapRow Row(ExternalTransfer transfer, string player, long? uid, string? fromClub, string? toClub, string outcome) =>
            new(player, uid, fromClub, toClub, outcome, transfer.Date, transfer.LeagueName);

        return new DatabaseMapJoin(named, changes, exportedPlayerIds, ambiguous, unmatched, unresolved, rows);
    }

    public static bool IsNamedActual(FmMappedPlayer player)
    {
        if (player.Uid <= 0)
            return false;
        if (!player.Type.Contains("ACTUAL_PLAYER", StringComparison.Ordinal))
            return false;
        return DisplayName(player).Any(char.IsLetter);
    }

    public static string DisplayName(FmMappedPlayer player)
    {
        return string.Join(' ', new[] { player.FirstName, player.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
    }
}

public sealed record DatabaseMapJoin(
    int PlayersNamed,
    IReadOnlyList<ClubChange> Changes,
    IReadOnlyList<string> ExportedPlayerIds,
    int Ambiguous,
    int Unmatched,
    int ClubsUnresolved,
    IReadOnlyList<DatabaseMapRow> Rows);

public sealed class LiveClubIndex
{
    private readonly Dictionary<string, List<FmMappedClub>> _byName;

    private LiveClubIndex(Dictionary<string, List<FmMappedClub>> byName)
    {
        _byName = byName;
    }

    public static LiveClubIndex Create(IReadOnlyList<FmMappedClub> clubs)
    {
        var byName = new Dictionary<string, List<FmMappedClub>>(StringComparer.Ordinal);
        foreach (var club in clubs)
        {
            if (club.Uid <= 0 || club.Women)
                continue;
            Index(byName, club, club.FullName);
            Index(byName, club, club.ShortName);
        }

        return new LiveClubIndex(byName);
    }

    public NamedFmEntity? Resolve(string? name)
    {
        var key = NameNormalizer.Normalize(name);
        if (key.Length == 0 || !_byName.TryGetValue(key, out var hits))
            return null;
        var club = Pick(hits);
        if (club is null)
            return null;
        var label = string.IsNullOrWhiteSpace(club.ShortName) ? club.FullName : club.ShortName;
        return new NamedFmEntity(label, FmId.FromShort(club.Uid), "men");
    }

    private static FmMappedClub? Pick(List<FmMappedClub> hits)
    {
        var distinct = DistinctByUid(hits);
        if (distinct.Count == 1)
            return distinct[0];

        var best = 0;
        FmMappedClub? winner = null;
        var tied = false;
        foreach (var club in distinct)
        {
            if (club.Reputation < best)
                continue;
            if (club.Reputation == best)
            {
                tied = winner is not null;
                continue;
            }

            best = club.Reputation;
            winner = club;
            tied = false;
        }

        return !tied && best > 0 ? winner : null;
    }

    private static List<FmMappedClub> DistinctByUid(List<FmMappedClub> hits)
    {
        var seen = new HashSet<long>();
        var distinct = new List<FmMappedClub>(hits.Count);
        foreach (var club in hits)
        {
            if (seen.Add(club.Uid))
                distinct.Add(club);
        }

        return distinct;
    }

    private static void Index(Dictionary<string, List<FmMappedClub>> byName, FmMappedClub club, string? name)
    {
        var key = NameNormalizer.Normalize(name);
        if (key.Length == 0)
            return;
        if (!byName.TryGetValue(key, out var list))
        {
            list = [];
            byName[key] = list;
        }

        if (list.Exists(existing => existing.Uid == club.Uid))
            return;
        list.Add(club);
    }
}

public sealed class DatabaseMapService : IDatabaseMapService
{
    private readonly IFmLiveDatabase _live;
    private readonly ITransferSearchService _search;
    private readonly IEditorXmlExporter _exporter;
    private readonly IFootballDataRouter _router;
    private readonly ILogger<DatabaseMapService> _logger;

    public DatabaseMapService(
        IFmLiveDatabase live,
        ITransferSearchService search,
        IEditorXmlExporter exporter,
        IFootballDataRouter router,
        ILogger<DatabaseMapService> logger)
    {
        _live = live;
        _search = search;
        _exporter = exporter;
        _router = router;
        _logger = logger;
    }

    public async Task<DatabaseMapResult> MapAsync(string? source, CancellationToken cancellationToken)
    {
        var snapshot = await _live.ReadAsync(cancellationToken);
        IReadOnlyList<ExternalTransfer> transfers = [];
        DateOnly? from = null;
        DateOnly? to = null;
        string? transferError = null;
        try
        {
            var page = await _search.ListAllAsync(
                new TransferSearchQuery(source, null, null, null),
                cancellationToken);
            transfers = page.Items;
            from = page.DateFrom;
            to = page.DateTo;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            transferError = ex.Message;
        }

        var join = DatabaseMapJoiner.Join(snapshot.Players, transfers, snapshot.Clubs);
        var changes = await AttachContractTermsAsync(source, join.Changes, join.ExportedPlayerIds, cancellationToken);
        string? xml = null;
        if (changes.Count > 0)
            xml = _exporter.ExportClubChanges(changes, DateTimeOffset.Now);

        return new DatabaseMapResult(
            snapshot.FileVersion,
            snapshot.ProductVersion,
            snapshot.Sha256,
            snapshot.PersonCount,
            join.PlayersNamed,
            transfers.Count,
            from,
            to,
            join.Changes.Count,
            join.Ambiguous,
            join.Unmatched,
            join.ClubsUnresolved,
            transferError,
            xml,
            join.Rows);
    }

    private async Task<IReadOnlyList<ClubChange>> AttachContractTermsAsync(
        string? source,
        IReadOnlyList<ClubChange> changes,
        IReadOnlyList<string> externalIds,
        CancellationToken cancellationToken)
    {
        if (changes.Count == 0 || externalIds.Count != changes.Count)
            return changes;

        IFootballDataProvider provider;
        try
        {
            provider = _router.Resolve(string.IsNullOrWhiteSpace(source) ? _router.DefaultLatestSource : source);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Contract terms skipped; provider was not resolved");
            return changes;
        }

        if (provider is not IPlayerProfileSource profiles)
            return changes;

        var terms = new ConcurrentDictionary<string, (DateOnly? Expires, long? Wage)>(StringComparer.Ordinal);
        var ids = externalIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        await Task.WhenAll(ids.Select(async id =>
        {
            try
            {
                var player = await profiles.TryGetPlayerAsync(id, cancellationToken);
                if (player is null)
                    return;
                var wage = ContractWage.WeeklyFromAnnual(player.AnnualWageEur);
                if (player.ContractUntil is null && wage is null)
                    return;
                terms[id] = (player.ContractUntil, wage);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Contract terms skipped for player {PlayerId}", id);
            }
        }));

        if (terms.IsEmpty)
            return changes;

        var enriched = new List<ClubChange>(changes.Count);
        for (var i = 0; i < changes.Count; i++)
        {
            var change = changes[i];
            if (terms.TryGetValue(externalIds[i], out var term))
                change = change with { ContractExpires = term.Expires, WeeklyWage = term.Wage };
            enriched.Add(change);
        }

        return enriched;
    }
}
