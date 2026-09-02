using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public interface INameMapCatalog
{
    string Kind { get; }
    IReadOnlyCollection<NamedFmEntity> All { get; }
    NamedFmEntity? Resolve(string? name);
    NamedFmEntity? ResolveByShortId(long shortId);
}

public interface IClubCatalog : INameMapCatalog
{
}

public interface INationCatalog : INameMapCatalog
{
}

public interface ICompetitionCatalog : INameMapCatalog
{
}

public interface IEditorXmlExporter
{
    string ExportClubChanges(IReadOnlyList<ClubChange> changes, DateTimeOffset generatedAt);
}

public interface IFootballDataProvider
{
    Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(int teamId, int season, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(int teamId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(int playerId, CancellationToken cancellationToken);
}

public interface IPlayerIdentityStore
{
    Task<PlayerIdentity?> GetByApiIdAsync(int apiFootballPlayerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlayerIdentity>> GetAllAsync(CancellationToken cancellationToken);
    Task UpsertAsync(PlayerIdentity identity, CancellationToken cancellationToken);
}

public sealed record TransferExportItem(
    ExternalTransfer Transfer,
    NamedFmEntity? FromClub,
    NamedFmEntity? ToClub,
    PlayerIdentity? Identity,
    PlayerMatchResult Match,
    ClubChange? Change);

public sealed record TransferExportResult(
    string? Xml,
    IReadOnlyList<TransferExportItem> Items);

public interface ITransferExportService
{
    Task<TransferExportResult> BuildFromTeamTransfersAsync(int apiFootballTeamId, CancellationToken cancellationToken);
    Task<TransferExportResult> BuildFromPlayerTransfersAsync(int apiFootballPlayerId, CancellationToken cancellationToken);
    string BuildXml(IReadOnlyList<ClubChange> changes);
}
