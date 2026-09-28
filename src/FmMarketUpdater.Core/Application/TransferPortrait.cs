using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public static class PortraitStatus
{
    public const string InXml = "entra no XML";
    public const string Review = "em revisão";
    public const string Rejected = "rejeitada";
    public const string NoUid = "sem UID";
    public const string Clubs = "clubes não resolvidos";
    public const string SameClub = "mesmo clube";
    public const string Omitted = "omitida";
    public const string Older = "movimento mais antigo";
    public const string NoMatch = "sem match";
}

public sealed record PortraitLine(
    string Key,
    ExternalTransfer Transfer,
    PlayerMatch? Match,
    string Status,
    bool InXml);

public sealed record TransferPortraitResult(
    IReadOnlyList<PortraitLine> Lines,
    IReadOnlyList<ClubChange> Changes);

public static class TransferPortrait
{
    public static void EnsurePeriod(DateOnly from, DateOnly to)
    {
        if (from > to)
            throw new InvalidOperationException("A data inicial não pode ser depois da data final.");
        if (to.DayNumber - from.DayNumber > TransferDateWindow.MaxSpanDays)
            throw new InvalidOperationException($"O intervalo não pode exceder {TransferDateWindow.MaxSpanDays} dias.");
    }

    public static TransferPortraitResult Build(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ExternalTransfer> fetched,
        IReadOnlyList<PlayerMatch> matches)
    {
        var byKey = new Dictionary<string, Working>(StringComparer.Ordinal);
        foreach (var transfer in fetched)
        {
            if (!Inside(transfer.Date, from, to))
                continue;
            var key = KeyFor(transfer);
            byKey.TryAdd(key, new Working(key, transfer, null));
        }

        foreach (var match in matches)
        {
            if (!string.Equals(match.Source, FootballSources.Bzzoiro, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!Inside(match.TransferDate, from, to))
                continue;
            if (byKey.TryGetValue(match.MatchKey, out var existing))
                byKey[match.MatchKey] = existing with { Match = match };
            else
                byKey[match.MatchKey] = new Working(match.MatchKey, FromMatch(match), match);
        }

        var rows = byKey.Values.ToList();
        var blocking = rows.Where(IsBlocking).ToList();
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!CanExport(row))
                continue;
            if (blocking.Any(block => Related(block, row) && MoreRecent(block, row)))
                blocked.Add(row.Key);
        }

        var winners = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in rows.Where(row => CanExport(row) && !blocked.Contains(row.Key)).GroupBy(row => row.Match!.FmPlayerShortId!.Value))
        {
            var winner = group
                .OrderByDescending(row => row.Transfer.Date)
                .ThenBy(row => row.Key, StringComparer.Ordinal)
                .First();
            winners.Add(winner.Key);
        }

        var lines = new List<PortraitLine>(rows.Count);
        var changes = new List<ClubChange>();
        foreach (var row in rows.OrderByDescending(row => row.Transfer.Date).ThenBy(row => row.Key, StringComparer.Ordinal))
        {
            var status = StatusFor(row, blocked, winners);
            var inXml = status == PortraitStatus.InXml;
            lines.Add(new PortraitLine(row.Key, row.Transfer, row.Match, status, inXml));
            if (!inXml)
                continue;
            changes.Add(new ClubChange(
                FmId.FromShort(row.Match!.FmPlayerShortId!.Value),
                FmId.FromShort(row.Match.FromFmShortId!.Value),
                FmId.FromShort(row.Match.ToFmShortId!.Value)));
        }

        return new TransferPortraitResult(lines, changes);
    }

    private static string StatusFor(Working row, HashSet<string> blocked, HashSet<string> winners)
    {
        if (blocked.Contains(row.Key))
            return PortraitStatus.Omitted;
        if (row.Match is null || row.Match.Status == MatchStatus.ReviewRequired)
            return PortraitStatus.Review;
        if (row.Match.Status == MatchStatus.NoMatch)
            return PortraitStatus.NoMatch;
        if (row.Match.Status == MatchStatus.Rejected)
            return PortraitStatus.Rejected;
        if (row.Match.FmPlayerShortId is null or <= 0)
            return PortraitStatus.NoUid;
        if (row.Match.FromFmShortId is null || row.Match.ToFmShortId is null)
            return PortraitStatus.Clubs;
        if (row.Match.FromFmShortId == row.Match.ToFmShortId)
            return PortraitStatus.SameClub;
        if (!winners.Contains(row.Key))
            return PortraitStatus.Older;
        return PortraitStatus.InXml;
    }

    private static bool CanExport(Working row) =>
        row.Match is { Status: MatchStatus.Confirmed, FmPlayerShortId: > 0, FromFmShortId: { } from, ToFmShortId: { } to } &&
        from != to;

    private static bool IsBlocking(Working row) =>
        row.Match is null ||
        row.Match.Status is MatchStatus.ReviewRequired or MatchStatus.NoMatch;

    private static bool MoreRecent(Working block, Working row)
    {
        if (block.Transfer.Date is not { } blockDate || row.Transfer.Date is not { } rowDate)
            return false;
        if (blockDate > rowDate)
            return true;
        return blockDate == rowDate && !string.Equals(block.Key, row.Key, StringComparison.Ordinal);
    }

    private static bool Related(Working left, Working right)
    {
        if (string.Equals(left.Transfer.PlayerExternalId, right.Transfer.PlayerExternalId, StringComparison.OrdinalIgnoreCase))
            return true;
        var leftId = left.Match?.FmPlayerShortId;
        var rightId = right.Match?.FmPlayerShortId;
        return leftId is > 0 && leftId == rightId;
    }

    private static bool Inside(DateOnly? date, DateOnly from, DateOnly to) =>
        date is { } day && day >= from && day <= to;

    private static string KeyFor(ExternalTransfer transfer) =>
        PlayerMatchKey.Create(
            string.IsNullOrWhiteSpace(transfer.Source) ? FootballSources.Bzzoiro : transfer.Source,
            transfer.PlayerExternalId,
            transfer.Date,
            transfer.From?.ExternalId,
            transfer.To?.ExternalId);

    private static ExternalTransfer FromMatch(PlayerMatch match) =>
        new(
            match.Source,
            match.ExternalPlayerId,
            match.PlayerName,
            match.TransferDate,
            match.TransferType,
            Club(match.Source, match.FromApiId, match.FromApiName),
            Club(match.Source, match.ToApiId, match.ToApiName));

    private static ExternalClub? Club(string source, string? id, string? name)
    {
        if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(name))
            return null;
        return new ExternalClub(source, id ?? name!, name ?? id!);
    }

    private sealed record Working(string Key, ExternalTransfer Transfer, PlayerMatch? Match);
}
