using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class TransferExportService : ITransferExportService
{
    private readonly IFootballDataProvider _provider;
    private readonly IClubCatalog _clubs;
    private readonly IPlayerIdentityStore _identities;
    private readonly IEditorXmlExporter _exporter;
    private readonly MatchScorer _scorer;

    public TransferExportService(
        IFootballDataProvider provider,
        IClubCatalog clubs,
        IPlayerIdentityStore identities,
        IEditorXmlExporter exporter,
        MatchScorer scorer)
    {
        _provider = provider;
        _clubs = clubs;
        _identities = identities;
        _exporter = exporter;
        _scorer = scorer;
    }

    public Task<TransferExportResult> BuildFromTeamTransfersAsync(int apiFootballTeamId, CancellationToken cancellationToken) =>
        BuildAsync(() => _provider.GetTransfersByTeamAsync(apiFootballTeamId, cancellationToken), cancellationToken);

    public Task<TransferExportResult> BuildFromPlayerTransfersAsync(int apiFootballPlayerId, CancellationToken cancellationToken) =>
        BuildAsync(() => _provider.GetTransfersByPlayerAsync(apiFootballPlayerId, cancellationToken), cancellationToken);

    public string BuildXml(IReadOnlyList<ClubChange> changes) =>
        _exporter.ExportClubChanges(changes, DateTimeOffset.Now);

    private async Task<TransferExportResult> BuildAsync(
        Func<Task<IReadOnlyList<ExternalTransfer>>> load,
        CancellationToken cancellationToken)
    {
        var transfers = await load();
        var items = new List<TransferExportItem>(transfers.Count);
        var changes = new List<ClubChange>();

        foreach (var transfer in transfers)
        {
            var fromClub = _clubs.Resolve(transfer.From?.Name);
            var toClub = _clubs.Resolve(transfer.To?.Name);
            var identity = await _identities.GetByApiIdAsync(transfer.PlayerApiId, cancellationToken);
            var apiPlayer = new ExternalPlayer(transfer.PlayerApiId, transfer.PlayerName, null, null, transfer.To?.ApiFootballId, transfer.To?.Name);
            var match = identity is null
                ? new PlayerMatchResult(
                    transfer.PlayerApiId,
                    transfer.PlayerName,
                    null,
                    0,
                    MatchStatus.NoMatch,
                    [new MatchFactor("identity", 0, "No FM unique id stored. POST /identities first.")])
                : _scorer.ScoreKnownIdentity(apiPlayer, identity);

            ClubChange? change = null;
            if (identity is not null && fromClub is not null && toClub is not null &&
                fromClub.Id.ShortId != toClub.Id.ShortId)
            {
                change = new ClubChange(FmId.FromShort(identity.FmPlayerShortId), fromClub.Id, toClub.Id);
                changes.Add(change);
            }

            items.Add(new TransferExportItem(transfer, fromClub, toClub, identity, match, change));
        }

        string? xml = changes.Count == 0 ? null : _exporter.ExportClubChanges(changes, DateTimeOffset.Now);
        return new TransferExportResult(xml, items);
    }
}
