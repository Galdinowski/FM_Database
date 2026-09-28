namespace FmMarketUpdater.Core.Domain;

public static class FootballSources
{
    public const string ApiFootball = "api-football";
    public const string Bzzoiro = "bzzoiro";
    public const string Transfermarkt = "transfermarkt";
    public const string FootballManagerBlog = "FootballManagerBlog";
    public const string GenieScout26 = "GenieScout26";
    public const string Fmme = "Fmme";
    public const string Manual = "Manual";
}

public sealed record NamedFmEntity(string Name, FmId Id, string? GenderTag);

public sealed record ExternalPlayer(
    string Source,
    string ExternalId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    string? TeamId,
    string? TeamName,
    DateOnly? ContractUntil = null,
    long? AnnualWageEur = null);

public sealed record ExternalClub(string Source, string ExternalId, string Name);

public sealed record ExternalLeague(string Source, string ExternalId, string Name);

public sealed record TransferFeedFilter(string? TeamId, string? LeagueId, string? PlayerId);

public sealed record TransferSearchQuery(
    string? Source,
    string? Team,
    string? League,
    string? Player,
    int Page = 1,
    int PageSize = 20,
    DateOnly? DateFrom = null,
    DateOnly? DateTo = null,
    bool Refresh = false);

public sealed record TransferSearchPage(
    int Page,
    int PageSize,
    int Total,
    int PageCount,
    IReadOnlyList<ExternalTransfer> Items,
    DateOnly DateFrom,
    DateOnly DateTo,
    DateTimeOffset? FetchedAt = null,
    bool Stored = false,
    string? Warning = null);

public interface ITransferFetchNotice
{
    string? Warning { get; set; }
}

public sealed class TransferFetchNotice : ITransferFetchNotice
{
    public string? Warning { get; set; }
}

public sealed record ExternalTransfer(
    string Source,
    string PlayerExternalId,
    string PlayerName,
    DateOnly? Date,
    string? Type,
    ExternalClub? From,
    ExternalClub? To,
    string? LeagueId = null,
    string? LeagueName = null,
    long? FeeEur = null,
    string? FeeText = null);

public sealed record TransferSnapshotPage(
    DateOnly DateFrom,
    DateOnly DateTo,
    DateTimeOffset FetchedAt,
    int Total,
    IReadOnlyList<ExternalTransfer> Items);

public sealed record TransferSnapshot(
    string Source,
    DateOnly DateFrom,
    DateOnly DateTo,
    DateTimeOffset FetchedAt,
    IReadOnlyList<ExternalTransfer> Items);

public sealed class DailyQuotaException : InvalidOperationException
{
    public DailyQuotaException(string message) : base(message)
    {
    }
}

public sealed record PlayerIdentity(
    string Source,
    string ExternalPlayerId,
    long FmPlayerShortId,
    string? DisplayName);

public sealed record FmPlayer(
    long ShortId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    long? ClubShortId,
    string? Position);

public sealed record MatchCandidate(
    long FmPlayerShortId,
    string Name,
    int Score,
    IReadOnlyList<MatchFactor> Factors);

public sealed record PlayerMatch(
    string MatchKey,
    string Source,
    string ExternalPlayerId,
    string PlayerName,
    DateOnly? TransferDate,
    string? TransferType,
    string? FromApiId,
    string? FromApiName,
    string? ToApiId,
    string? ToApiName,
    long? FromFmShortId,
    string? FromFmName,
    long? ToFmShortId,
    string? ToFmName,
    long? FmPlayerShortId,
    string? FmPlayerName,
    int Score,
    MatchStatus Status,
    IReadOnlyList<MatchFactor> Factors,
    IReadOnlyList<MatchCandidate> Candidates,
    DateOnly? BirthDate,
    string? Nationality,
    string? ScopeKind,
    string? ScopeId,
    DateTimeOffset UpdatedAt);

public sealed record ClubChange(
    FmId Player,
    FmId FromClub,
    FmId ToClub,
    DateOnly? ContractExpires = null,
    long? WeeklyWage = null,
    bool ReleaseContract = false);

public sealed record ChangeSetIssue(string MatchKey, string Reason);

public sealed record ChangeSetValidation(
    IReadOnlyList<ClubChange> Changes,
    IReadOnlyList<ChangeSetIssue> Issues);

public sealed record EditorPathInfo(
    string? Suggested,
    IReadOnlyList<string> Candidates,
    bool SuggestedExists);

public sealed record AppMetricSnapshot(
    long ProviderRequests,
    long RateLimits,
    long Exports,
    int MatchesReview,
    int MatchesConfirmed,
    int FmPlayers);

public enum MatchStatus
{
    NoMatch = 0,
    ReviewRequired = 1,
    Confirmed = 2,
    Rejected = 3
}

public sealed record MatchFactor(string Name, int Points, string Detail);

public sealed record PlayerMatchResult(
    string Source,
    string ExternalPlayerId,
    string PlayerName,
    long? FmPlayerShortId,
    int Score,
    MatchStatus Status,
    IReadOnlyList<MatchFactor> Factors);

public sealed record ProviderLiveStatus(string Status, string Detail)
{
    public const string Up = "up";
    public const string Missing = "missing";
    public const string Down = "down";

    public static ProviderLiveStatus MissingKey(string detail) => new(Missing, detail);
    public static ProviderLiveStatus Working(string detail) => new(Up, detail);
    public static ProviderLiveStatus Failed(string detail) => new(Down, detail);

    public static async Task<ProviderLiveStatus> TryAsync(
        Func<CancellationToken, Task> call,
        string okDetail,
        CancellationToken cancellationToken)
    {
        try
        {
            await call(cancellationToken);
            return Working(okDetail);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var message = ex.Message.ReplaceLineEndings(" ").Trim();
            if (message.Length > 280)
                message = message[..280];
            return Failed(message);
        }
    }
}

public sealed record FootballIntegrationStatus(
    FootballProviderInfo Provider,
    string Status,
    string Detail);

public sealed record FootballProviderInfo(
    string Source,
    string DisplayName,
    bool OfficialApi,
    bool Configured,
    string FreeTierNote,
    IReadOnlyList<string> Endpoints,
    bool SupportsLatestTransfers,
    bool SupportsLeagueFilter,
    bool SupportsTransferWindow = false,
    int TransferLookbackDays = 30);
