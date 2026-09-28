using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed record ReviewLine(
    string Player,
    string PlayerId,
    DateOnly? Date,
    string? From,
    string? To,
    string? League,
    string? Type,
    string? Reason = null);

public static class ReviewReasons
{
    public const string NoPlayer = "sem-jogador";
    public const string NoOrigin = "sem-origem";
    public const string NoDestination = "sem-destino";
    public const string NoClubs = "sem-clubes";
}

public sealed record ReviewPreview(
    DateOnly? DateFrom,
    DateOnly? DateTo,
    int XmlCount,
    int IncompleteCount,
    int PageSize,
    int XmlPage,
    int XmlPageCount,
    int IncompletePage,
    int IncompletePageCount,
    IReadOnlyList<ReviewLine> XmlItems,
    IReadOnlyList<ReviewLine> IncompleteItems,
    IReadOnlyDictionary<string, int>? Reasons = null);

public sealed record SavedReview(
    long Id,
    string Label,
    DateOnly DateFrom,
    DateOnly DateTo,
    string? Team,
    string? League,
    string? Player,
    int XmlCount,
    int IncompleteCount,
    DateTimeOffset CreatedAt);

public sealed record ReviewXml(
    long Id,
    int XmlLane,
    int Incomplete,
    int Exported,
    string? Xml,
    string? Error,
    long SavedDatabaseId = 0,
    string? SavedDatabaseLabel = null);

public interface IReviewStore
{
    Task<int> CountAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SavedReview>> ListAsync(CancellationToken cancellationToken);
    Task<SavedReview?> FindAsync(long id, CancellationToken cancellationToken);
    Task<SavedReview> InsertAsync(
        SavedReview review,
        IReadOnlyList<ExternalTransfer> xml,
        IReadOnlyList<ExternalTransfer> incomplete,
        CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> ReadAsync(long id, bool? xmlLane, CancellationToken cancellationToken);
}

public interface IReviewArchive
{
    Task<ReviewPreview> PreviewAsync(
        string? team,
        string? league,
        string? player,
        int xmlPage,
        int incompletePage,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SavedReview>> ListAsync(CancellationToken cancellationToken);
    Task<SavedReview> SaveAsync(string? team, string? league, string? player, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
    Task<ReviewXml> XmlAsync(long id, long? databaseId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> TransfersAsync(long id, CancellationToken cancellationToken);
}

public sealed class ReviewArchive : IReviewArchive
{
    public const int PageSize = 20;
    public const int MaxSaved = 5;

    private readonly IPublishedWindowStore _window;
    private readonly IReviewStore _reviews;
    private readonly ISavedDatabaseArchive _databases;
    private readonly IEditorXmlExporter _exporter;

    public ReviewArchive(
        IPublishedWindowStore window,
        IReviewStore reviews,
        ISavedDatabaseArchive databases,
        IEditorXmlExporter exporter)
    {
        _window = window;
        _reviews = reviews;
        _databases = databases;
        _exporter = exporter;
    }

    public async Task<ReviewPreview> PreviewAsync(
        string? team,
        string? league,
        string? player,
        int xmlPage,
        int incompletePage,
        CancellationToken cancellationToken)
    {
        var (from, to, xml, incomplete) = await SplitAsync(team, league, player, cancellationToken);
        return Page(from, to, xml, incomplete, xmlPage, incompletePage);
    }

    public Task<IReadOnlyList<SavedReview>> ListAsync(CancellationToken cancellationToken) =>
        _reviews.ListAsync(cancellationToken);

    public async Task<SavedReview> SaveAsync(
        string? team,
        string? league,
        string? player,
        CancellationToken cancellationToken)
    {
        if (await _reviews.CountAsync(cancellationToken) >= MaxSaved)
            throw new InvalidOperationException("Já há 5 revisões salvas. Apague uma para guardar outra.");

        var (from, to, xml, incomplete) = await SplitAsync(team, league, player, cancellationToken);
        if (from is null || to is null)
            throw new InvalidOperationException("Não há resultado gravado no mercado.");
        if (xml.Count + incomplete.Count == 0)
            throw new InvalidOperationException("Nenhum movimento com esse filtro.");

        var review = new SavedReview(
            0,
            Label(from.Value, to.Value, team, league, player, xml.Count, incomplete.Count),
            from.Value,
            to.Value,
            Blank(team),
            Blank(league),
            Blank(player),
            xml.Count,
            incomplete.Count,
            DateTimeOffset.UtcNow);
        return await _reviews.InsertAsync(review, xml, incomplete, cancellationToken);
    }

    public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
        _reviews.DeleteAsync(id, cancellationToken);

    public async Task<ReviewXml> XmlAsync(long id, long? databaseId, CancellationToken cancellationToken)
    {
        var review = await _reviews.FindAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("Revisão não encontrada.");
        var lane = await _reviews.ReadAsync(id, true, cancellationToken);
        try
        {
            var saved = await _databases.OpenAsync(databaseId, cancellationToken);
            var join = DatabaseMapJoiner.Join(saved.Snapshot.Players, lane, saved.Snapshot.Clubs);
            string? xml = null;
            if (join.Changes.Count > 0)
                xml = _exporter.ExportClubChanges(join.Changes, DateTimeOffset.Now);
            var storedId = saved.Database.Id;
            return new ReviewXml(
                review.Id,
                lane.Count,
                review.IncompleteCount,
                join.Changes.Count,
                xml,
                null,
                storedId,
                storedId == 0 ? null : saved.Database.Label);
        }
        catch (InvalidOperationException ex)
        {
            return new ReviewXml(review.Id, lane.Count, review.IncompleteCount, 0, null, ex.Message);
        }
    }

    public async Task<IReadOnlyList<ExternalTransfer>> TransfersAsync(long id, CancellationToken cancellationToken)
    {
        if (await _reviews.FindAsync(id, cancellationToken) is null)
            throw new InvalidOperationException("Revisão não encontrada.");
        return await _reviews.ReadAsync(id, null, cancellationToken);
    }

    private async Task<(DateOnly? From, DateOnly? To, List<ExternalTransfer> Xml, List<ExternalTransfer> Incomplete)> SplitAsync(
        string? team,
        string? league,
        string? player,
        CancellationToken cancellationToken)
    {
        var head = await _window.QueryPublishedAsync(team, league, player, 1, 1, cancellationToken);
        if (!head.Published || head.DateFrom is null || head.DateTo is null)
            throw new InvalidOperationException("Não há resultado gravado no mercado.");

        var rows = head.Total == 0
            ? []
            : (await _window.QueryPublishedAsync(team, league, player, 1, head.Total, cancellationToken)).Items;
        var xml = new List<ExternalTransfer>();
        var incomplete = new List<ExternalTransfer>();
        foreach (var row in rows)
        {
            if (GoesToXml(row))
                xml.Add(row);
            else
                incomplete.Add(row);
        }

        return (head.DateFrom, head.DateTo, xml, incomplete);
    }

    internal static bool GoesToXml(ExternalTransfer transfer) => MissingReason(transfer) is null;

    internal static string? MissingReason(ExternalTransfer transfer)
    {
        if (string.IsNullOrWhiteSpace(transfer.PlayerName))
            return ReviewReasons.NoPlayer;
        var from = NameNormalizer.Normalize(transfer.From?.Name);
        var to = NameNormalizer.Normalize(transfer.To?.Name);
        var fromClub = from.Length > 0 && !ClubNames.IsVacant(from);
        var toClub = (to.Length > 0 && !ClubNames.IsVacant(to)) || ClubNames.IsRelease(to);
        return (fromClub, toClub) switch
        {
            (true, true) => null,
            (true, false) => ReviewReasons.NoDestination,
            (false, true) => ReviewReasons.NoOrigin,
            _ => ReviewReasons.NoClubs
        };
    }

    private static ReviewPreview Page(
        DateOnly? from,
        DateOnly? to,
        IReadOnlyList<ExternalTransfer> xml,
        IReadOnlyList<ExternalTransfer> incomplete,
        int xmlPage,
        int incompletePage)
    {
        var xmlCount = Pages(xml.Count);
        var incompleteCount = Pages(incomplete.Count);
        var xmlSafe = xmlCount == 0 ? 1 : Math.Clamp(xmlPage, 1, xmlCount);
        var incompleteSafe = incompleteCount == 0 ? 1 : Math.Clamp(incompletePage, 1, incompleteCount);
        return new ReviewPreview(
            from,
            to,
            xml.Count,
            incomplete.Count,
            PageSize,
            xmlSafe,
            xmlCount,
            incompleteSafe,
            incompleteCount,
            Slice(xml, xmlSafe),
            Slice(incomplete, incompleteSafe),
            incomplete
                .GroupBy(row => MissingReason(row) ?? ReviewReasons.NoClubs)
                .ToDictionary(group => group.Key, group => group.Count()));
    }

    private static int Pages(int count) => count == 0 ? 0 : (int)Math.Ceiling(count / (double)PageSize);

    private static IReadOnlyList<ReviewLine> Slice(IReadOnlyList<ExternalTransfer> rows, int page)
    {
        return rows.Skip((page - 1) * PageSize).Take(PageSize).Select(Line).ToList();
    }

    private static ReviewLine Line(ExternalTransfer transfer) =>
        new(
            transfer.PlayerName,
            transfer.PlayerExternalId,
            transfer.Date,
            transfer.From?.Name,
            transfer.To?.Name,
            transfer.LeagueName,
            transfer.Type,
            MissingReason(transfer));

    private static string Label(
        DateOnly from,
        DateOnly to,
        string? team,
        string? league,
        string? player,
        int xml,
        int incomplete)
    {
        var filters = new[] { Blank(team), Blank(league), Blank(player) }.Where(part => part is not null);
        var scope = string.Join(" · ", filters);
        var period = $"{from:dd/MM/yyyy} – {to:dd/MM/yyyy}";
        var counts = $"{xml} no XML · {incomplete} incompletos";
        return string.IsNullOrWhiteSpace(scope) ? $"{period} · {counts}" : $"{period} · {scope} · {counts}";
    }

    private static string? Blank(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
