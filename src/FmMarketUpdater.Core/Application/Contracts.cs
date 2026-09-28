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

public interface IPlayerProfileSource
{
    Task<ExternalPlayer?> TryGetPlayerAsync(string playerId, CancellationToken cancellationToken);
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

    bool SupportsLatestTransfers { get; }
    bool SupportsLeagueFilter => false;
    bool SupportsTransferWindow => false;
    int TransferLookbackDays => TransferDateWindow.DefaultLookbackDays;

    Task<ProviderLiveStatus> ProbeAsync(CancellationToken cancellationToken) =>
        Task.FromResult(IsConfigured
            ? ProviderLiveStatus.Working("Responde.")
            : ProviderLiveStatus.MissingKey(MissingConfigMessage));

    Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalLeague>> SearchLeaguesAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalLeague>>([]);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(
        DateOnly dateFrom,
        DateOnly dateTo,
        CancellationToken cancellationToken) =>
        GetLatestTransfersAsync(cancellationToken);
    Task<IReadOnlyList<ExternalTransfer>> SearchTransfersAsync(TransferFeedFilter filter, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(filter.PlayerId) &&
            string.IsNullOrWhiteSpace(filter.TeamId) &&
            string.IsNullOrWhiteSpace(filter.LeagueId))
            return GetTransfersByPlayerAsync(filter.PlayerId, cancellationToken);

        if (!string.IsNullOrWhiteSpace(filter.TeamId) && string.IsNullOrWhiteSpace(filter.LeagueId))
            return GetTransfersByTeamAsync(filter.TeamId, cancellationToken);

        return GetLatestTransfersAsync(cancellationToken);
    }
}

public interface IFootballDataRouter
{
    string DefaultSource { get; }
    string DefaultLatestSource { get; }
    IReadOnlyList<FootballProviderInfo> Describe();
    Task<IReadOnlyList<FootballIntegrationStatus>> ProbeAsync(CancellationToken cancellationToken);
    IFootballDataProvider Resolve(string? source);
}

public interface ITransferSnapshotStore
{
    Task<TransferSnapshotPage?> QueryPageAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<TransferSnapshotPage?> QueryAllAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken);
    Task SaveAsync(TransferSnapshot snapshot, CancellationToken cancellationToken);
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
    Task<IReadOnlyList<PlayerMatch>> SyncLatestAsync(string? source, bool force, CancellationToken cancellationToken);
    Task<PlayerMatch> ConfirmAsync(string matchKey, CancellationToken cancellationToken);
    Task<PlayerMatch> RejectAsync(string matchKey, CancellationToken cancellationToken);
    Task<PlayerMatch> AssignUidAsync(string matchKey, long fmPlayerShortId, string? displayName, CancellationToken cancellationToken);
    Task<PlayerMatch> AssignClubsAsync(string matchKey, long? fromClubId, long? toClubId, CancellationToken cancellationToken);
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
    Task<TransferExportResult> BuildFromLatestTransfersAsync(string? source, CancellationToken cancellationToken);
    Task<TransferExportResult> ExportConfirmedAsync(string? source, string? scopeKind, string? scopeId, CancellationToken cancellationToken);
    string BuildXml(IReadOnlyList<ClubChange> changes);
}

public interface ITransferSearchService
{
    Task<TransferSearchPage> SearchAsync(TransferSearchQuery query, CancellationToken cancellationToken);
    Task<TransferSearchPage> ListAllAsync(TransferSearchQuery query, CancellationToken cancellationToken);
}

public sealed record FmMappedPlayer(
    long Uid,
    string FirstName,
    string LastName,
    string Type,
    string CommonName = "",
    long ClubUid = 0);

public sealed record FmMappedClub(long Uid, string FullName, string ShortName, int Reputation = 0, bool Women = false);

public sealed record FmLiveDatabaseSnapshot(
    string FileVersion,
    string ProductVersion,
    string Sha256,
    int PersonCount,
    IReadOnlyList<FmMappedPlayer> Players,
    IReadOnlyList<FmMappedClub> Clubs);

public interface IFmLiveDatabase
{
    Task<FmLiveDatabaseSnapshot> ReadAsync(CancellationToken cancellationToken);
}

public sealed record DatabaseMapRow(
    string Player,
    long? FmUid,
    string? FromClub,
    string? ToClub,
    string Outcome,
    DateOnly? Date = null,
    string? League = null);

public sealed record DatabaseMapResult(
    string FileVersion,
    string ProductVersion,
    string Sha256,
    int Persons,
    int PlayersNamed,
    int Transfers,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    int Exported,
    int Ambiguous,
    int Unmatched,
    int ClubsUnresolved,
    string? TransferError,
    string? Xml,
    IReadOnlyList<DatabaseMapRow> Rows,
    long SavedDatabaseId = 0,
    string? SavedDatabaseLabel = null);

public interface IDatabaseMapService
{
    Task<DatabaseMapResult> MapAsync(string? source, long? databaseId, CancellationToken cancellationToken);
    Task<DatabaseMapResult> MapReviewAsync(long reviewId, long? databaseId, CancellationToken cancellationToken);
}

public sealed record FmEditorPlayer(
    uint Uid,
    string Name,
    int CurrentAbility,
    int PotentialAbility,
    uint ClubUid,
    uint TeamUid);

public sealed record FmEditorSquad(uint TeamUid, string Label, string Kind, int Reputation);

public sealed record FmEditorClub(
    uint Uid,
    string Name,
    string Abbreviation,
    int Reputation,
    string Stem,
    IReadOnlyList<FmEditorSquad> Squads);

public sealed record FmEditorRoster(
    string FileVersion,
    int Count,
    IReadOnlyList<FmEditorPlayer> Players,
    IReadOnlyList<FmEditorClub> Clubs);

public sealed record FmEditorField(string Id, string Label, string Group, int Value, int Min, int Max);

public sealed record FmEditorOption(int Value, string Label);

public sealed record FmEditorTrait(string Id, string Label);

public sealed record FmEditorInjury(string Label, string Started);

public sealed record FmPlayerSheet(
    uint Uid,
    string Name,
    int CurrentAbility,
    int PotentialAbility,
    uint? WeeklyWage,
    long? AnnualWage,
    DateOnly? ContractEnd,
    bool CanEditContract,
    IReadOnlyList<FmEditorField> Fields,
    uint? ClubUid,
    string ClubName,
    bool CanEditClub,
    uint? TeamUid = null,
    string SquadLabel = "",
    int? PreferredFoot = null,
    IReadOnlyList<FmEditorOption>? PreferredFeet = null,
    int? PlayingTime = null,
    IReadOnlyList<FmEditorOption>? PlayingTimes = null,
    int? SquadNumber = null,
    bool CanEditSquadNumber = false,
    int? ContractType = null,
    IReadOnlyList<FmEditorOption>? ContractTypes = null,
    IReadOnlyList<FmEditorTrait>? Traits = null,
    IReadOnlyList<FmEditorTrait>? TraitCatalog = null,
    bool CanAddTraits = false,
    IReadOnlyList<FmEditorInjury>? Injuries = null,
    bool CanClearInjuries = false,
    string ContractClubName = "",
    uint? ContractTeamUid = null,
    bool HasLoanContract = false,
    string LoanClubName = "",
    uint? LoanTeamUid = null,
    DateOnly? LoanEnd = null,
    uint? LoanWeeklyWage = null,
    int? LoanPlayingTime = null);

public sealed record FmPlayerWrite(
    int? CurrentAbility,
    int? PotentialAbility,
    uint? WeeklyWage,
    DateOnly? ContractEnd,
    IReadOnlyDictionary<string, int>? Fields,
    uint? ClubUid = null,
    uint? TeamUid = null,
    int? PreferredFoot = null,
    int? PlayingTime = null,
    int? SquadNumber = null,
    int? ContractType = null,
    bool ClearInjuries = false,
    IReadOnlyList<string>? TraitIds = null,
    string? Deal = null,
    DateOnly? LoanEnd = null,
    uint? LoanWeeklyWage = null,
    int? LoanPlayingTime = null);

public sealed record FmClubSheet(
    uint Uid,
    string Name,
    string Abbreviation,
    int Reputation,
    IReadOnlyList<FmEditorField> Fields);

public sealed record FmClubWrite(
    int? Reputation,
    IReadOnlyDictionary<string, int>? Fields);

public interface IFmLiveEditor
{
    Task<FmEditorRoster> LoadRosterAsync(bool refresh, CancellationToken cancellationToken);
    Task<FmPlayerSheet> ReadAsync(uint uid, CancellationToken cancellationToken);
    Task<FmPlayerSheet> WriteAsync(uint uid, FmPlayerWrite write, CancellationToken cancellationToken);
    Task<FmClubSheet> ReadClubAsync(uint uid, CancellationToken cancellationToken);
    Task<FmClubSheet> WriteClubAsync(uint uid, FmClubWrite write, CancellationToken cancellationToken);
}
