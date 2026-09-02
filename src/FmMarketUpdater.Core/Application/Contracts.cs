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
    string Source { get; }
    string DisplayName { get; }
    bool OfficialApi { get; }
    bool IsConfigured { get; }
    string FreeTierNote { get; }
    IReadOnlyList<string> Endpoints { get; }
    string MissingConfigMessage { get; }

    Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken);
}

public interface IFootballDataRouter
{
    string DefaultSource { get; }
    IReadOnlyList<FootballProviderInfo> Describe();
    IFootballDataProvider Resolve(string? source);
}

public interface IPlayerIdentityStore
{
    Task<PlayerIdentity?> GetAsync(string source, string externalPlayerId, CancellationToken cancellationToken);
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
    Task<TransferExportResult> BuildFromTeamTransfersAsync(string? source, string teamId, CancellationToken cancellationToken);
    Task<TransferExportResult> BuildFromPlayerTransfersAsync(string? source, string playerId, CancellationToken cancellationToken);
    string BuildXml(IReadOnlyList<ClubChange> changes);
}
