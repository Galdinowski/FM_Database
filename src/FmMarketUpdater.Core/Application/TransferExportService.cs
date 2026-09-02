using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class TransferExportService : ITransferExportService
{
    private readonly IFootballDataRouter _router;
    private readonly IClubCatalog _clubs;
    private readonly IPlayerIdentityStore _identities;
    private readonly IEditorXmlExporter _exporter;
    private readonly MatchScorer _scorer;

    public TransferExportService(
        IFootballDataRouter router,
        IClubCatalog clubs,
        IPlayerIdentityStore identities,
        IEditorXmlExporter exporter,
        MatchScorer scorer)
    {
        _router = router;
        _clubs = clubs;
        _identities = identities;
        _exporter = exporter;
        _scorer = scorer;
    }

    public Task<TransferExportResult> BuildFromTeamTransfersAsync(
        string? source,
        string teamId,
        CancellationToken cancellationToken) =>
        BuildAsync(source, provider => provider.GetTransfersByTeamAsync(teamId, cancellationToken), cancellationToken);

    public Task<TransferExportResult> BuildFromPlayerTransfersAsync(
        string? source,
        string playerId,
        CancellationToken cancellationToken) =>
        BuildAsync(source, provider => provider.GetTransfersByPlayerAsync(playerId, cancellationToken), cancellationToken);

    public string BuildXml(IReadOnlyList<ClubChange> changes) =>
        _exporter.ExportClubChanges(changes, DateTimeOffset.Now);

    private async Task<TransferExportResult> BuildAsync(
        string? source,
        Func<IFootballDataProvider, Task<IReadOnlyList<ExternalTransfer>>> load,
        CancellationToken cancellationToken)
    {
        var provider = _router.Resolve(source);
        var transfers = await load(provider);
        var items = new List<TransferExportItem>(transfers.Count);
        var changes = new List<ClubChange>();

        foreach (var transfer in transfers)
        {
            var fromClub = _clubs.Resolve(transfer.From?.Name);
            var toClub = _clubs.Resolve(transfer.To?.Name);
            var identity = await _identities.GetAsync(transfer.Source, transfer.PlayerExternalId, cancellationToken);
            var apiPlayer = new ExternalPlayer(
                transfer.Source,
                transfer.PlayerExternalId,
                transfer.PlayerName,
                null,
                null,
                transfer.To?.ExternalId,
                transfer.To?.Name);
            var match = identity is null
                ? new PlayerMatchResult(
                    transfer.Source,
                    transfer.PlayerExternalId,
                    transfer.PlayerName,
                    null,
                    0,
                    MatchStatus.NoMatch,
                    [new MatchFactor("identity", 0, $"Sem Unique ID do FM para {transfer.Source}. POST /identities primeiro.")])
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
