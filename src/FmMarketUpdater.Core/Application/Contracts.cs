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
    Task<bool> DeleteAsync(string source, string externalPlayerId, CancellationToken cancellationToken);
}

public interface IFmPlayerCatalog
{
    Task<int> CountAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<FmPlayer>> GetAllAsync(CancellationToken cancellationToken);
    Task<FmPlayer?> GetByShortIdAsync(long shortId, CancellationToken cancellationToken);
    Task<IReadOnlyList<FmPlayer>> SearchAsync(string? query, int take, CancellationToken cancellationToken);
    Task UpsertManyAsync(IReadOnlyList<FmPlayer> players, CancellationToken cancellationToken);
}

public interface IPlayerMatchStore
{
    Task<PlayerMatch?> GetAsync(string matchKey, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlayerMatch>> QueryAsync(
        string? source,
        MatchStatus? status,
        string? scopeKind,
        string? scopeId,
        CancellationToken cancellationToken);
    Task UpsertAsync(PlayerMatch match, CancellationToken cancellationToken);
    Task UpsertManyAsync(IReadOnlyList<PlayerMatch> matches, CancellationToken cancellationToken);
}

public interface IHttpResponseCache
{
    Task<string?> GetAsync(string provider, string cacheKey, CancellationToken cancellationToken);
    Task SetAsync(string provider, string cacheKey, string body, TimeSpan ttl, CancellationToken cancellationToken);
}

public interface IHttpCacheContext
{
    bool Bypass { get; set; }
}

public interface ISyncCursorStore
{
    Task<DateTimeOffset?> GetAsync(string source, string scopeKind, string scopeId, CancellationToken cancellationToken);
    Task SetAsync(string source, string scopeKind, string scopeId, DateTimeOffset lastSyncAt, CancellationToken cancellationToken);
}

public interface IAppMetrics
{
    void IncrementProviderRequest();
    void IncrementRateLimit();
    void IncrementExport();
    AppMetricSnapshot Snapshot(int matchesReview, int matchesConfirmed, int fmPlayers);
}

public interface IChangeSetValidator
{
    ChangeSetValidation Validate(IReadOnlyList<PlayerMatch> matches);
}

public interface IEditorPathLocator
{
    EditorPathInfo Locate();
}

public interface IPlayerMatchService
{
    Task<IReadOnlyList<PlayerMatch>> SyncTeamAsync(string? source, string teamId, bool force, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlayerMatch>> SyncPlayerAsync(string? source, string playerId, bool force, CancellationToken cancellationToken);
    Task<PlayerMatch> ConfirmAsync(string matchKey, CancellationToken cancellationToken);
    Task<PlayerMatch> RejectAsync(string matchKey, CancellationToken cancellationToken);
    Task<PlayerMatch> AssignUidAsync(string matchKey, long fmPlayerShortId, string? displayName, CancellationToken cancellationToken);
}

public sealed record TransferExportItem(
    ExternalTransfer Transfer,
    NamedFmEntity? FromClub,
    NamedFmEntity? ToClub,
    PlayerIdentity? Identity,
    PlayerMatchResult Match,
    ClubChange? Change,
    string? MatchKey = null);

public sealed record TransferExportResult(
    string? Xml,
    IReadOnlyList<TransferExportItem> Items,
    IReadOnlyList<ChangeSetIssue>? Issues = null);

public interface ITransferExportService
{
    Task<TransferExportResult> BuildFromTeamTransfersAsync(string? source, string teamId, CancellationToken cancellationToken);
    Task<TransferExportResult> BuildFromPlayerTransfersAsync(string? source, string playerId, CancellationToken cancellationToken);
    Task<TransferExportResult> ExportConfirmedAsync(string? source, string? scopeKind, string? scopeId, CancellationToken cancellationToken);
    string BuildXml(IReadOnlyList<ClubChange> changes);
}
