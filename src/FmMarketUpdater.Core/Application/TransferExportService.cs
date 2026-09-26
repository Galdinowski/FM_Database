using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Logging;

namespace FmMarketUpdater.Core.Application;

public sealed class TransferExportService : ITransferExportService
{
    private readonly IPlayerMatchService _matches;
    private readonly IPlayerMatchStore _store;
    private readonly IChangeSetValidator _validator;
    private readonly IEditorXmlExporter _exporter;
    private readonly IAppMetrics _metrics;
    private readonly ILogger<TransferExportService> _logger;

    public TransferExportService(
        IPlayerMatchService matches,
        IPlayerMatchStore store,
        IChangeSetValidator validator,
        IEditorXmlExporter exporter,
        IAppMetrics metrics,
        ILogger<TransferExportService> logger)
    {
        _matches = matches;
        _store = store;
        _validator = validator;
        _exporter = exporter;
        _metrics = metrics;
        _logger = logger;
    }

    public async Task<TransferExportResult> BuildFromTeamTransfersAsync(
        string? source,
        string teamId,
        CancellationToken cancellationToken)
    {
        var synced = await _matches.SyncTeamAsync(source, teamId, force: false, cancellationToken);
        return Export(synced);
    }

    public async Task<TransferExportResult> BuildFromPlayerTransfersAsync(
        string? source,
        string playerId,
        CancellationToken cancellationToken)
    {
        var synced = await _matches.SyncPlayerAsync(source, playerId, force: false, cancellationToken);
        return Export(synced);
    }

    public async Task<TransferExportResult> BuildFromLatestTransfersAsync(
        string? source,
        CancellationToken cancellationToken)
    {
        var synced = await _matches.SyncLatestAsync(source, force: false, cancellationToken);
        return Export(synced);
    }

    public async Task<TransferExportResult> ExportConfirmedAsync(
        string? source,
        string? scopeKind,
        string? scopeId,
        CancellationToken cancellationToken)
    {
        var matches = await _store.QueryAsync(source, MatchStatus.Confirmed, scopeKind, scopeId, cancellationToken);
        return Export(matches);
    }

    public string BuildXml(IReadOnlyList<ClubChange> changes) =>
        _exporter.ExportClubChanges(changes, DateTimeOffset.Now);

    private TransferExportResult Export(IReadOnlyList<PlayerMatch> matches)
    {
        var validation = _validator.Validate(matches);
        var exportable = validation.Changes
            .Select(change => (change.Player.ShortId, change.FromClub.ShortId, change.ToClub.ShortId))
            .ToHashSet();

        string? xml = null;
        if (validation.Changes.Count > 0)
        {
            xml = _exporter.ExportClubChanges(validation.Changes, DateTimeOffset.Now);
            _metrics.IncrementExport();
            _logger.LogInformation("{Event} count={Count}", AppLog.ExportCompleted, validation.Changes.Count);
        }

        var items = matches.Select(match =>
        {
            var willExport = match.FmPlayerShortId is { } id &&
                match.FromFmShortId is { } from &&
                match.ToFmShortId is { } to &&
                exportable.Contains((id, from, to));
            return MapItem(match, willExport);
        }).ToList();
        return new TransferExportResult(xml, items, validation.Issues);
    }

    private static TransferExportItem MapItem(PlayerMatch match, bool willExport)
    {
        var transfer = new ExternalTransfer(
            match.Source,
            match.ExternalPlayerId,
            match.PlayerName,
            match.TransferDate,
            match.TransferType,
            match.FromApiId is null ? null : new ExternalClub(match.Source, match.FromApiId, match.FromApiName ?? match.FromApiId),
            match.ToApiId is null ? null : new ExternalClub(match.Source, match.ToApiId, match.ToApiName ?? match.ToApiId));
        var fromClub = match.FromFmShortId is { } fromId
            ? new NamedFmEntity(match.FromFmName ?? fromId.ToString(), FmId.FromShort(fromId), null)
            : null;
        var toClub = match.ToFmShortId is { } toId
            ? new NamedFmEntity(match.ToFmName ?? toId.ToString(), FmId.FromShort(toId), null)
            : null;
        var identity = match.FmPlayerShortId is { } fmId
            ? new PlayerIdentity(match.Source, match.ExternalPlayerId, fmId, match.FmPlayerName)
            : null;
        var result = new PlayerMatchResult(
            match.Source,
            match.ExternalPlayerId,
            match.PlayerName,
            match.FmPlayerShortId,
            match.Score,
            match.Status,
            match.Factors);
        ClubChange? change = null;
        if (willExport && identity is not null && fromClub is not null && toClub is not null)
            change = new ClubChange(FmId.FromShort(identity.FmPlayerShortId), fromClub.Id, toClub.Id);
        return new TransferExportItem(transfer, fromClub, toClub, identity, result, change, match.MatchKey);
    }
}
