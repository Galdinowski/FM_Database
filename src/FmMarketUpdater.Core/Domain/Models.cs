namespace FmMarketUpdater.Core.Domain;

public static class FootballSources
{
    public const string ApiFootball = "api-football";
    public const string Sportmonks = "sportmonks";
    public const string ISports = "isports";
    public const string Transfermarkt = "transfermarkt";
}

public sealed record NamedFmEntity(string Name, FmId Id, string? GenderTag);

public sealed record ExternalPlayer(
    string Source,
    string ExternalId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    string? TeamId,
    string? TeamName);

public sealed record ExternalClub(string Source, string ExternalId, string Name);

public sealed record ExternalTransfer(
    string Source,
    string PlayerExternalId,
    string PlayerName,
    DateOnly? Date,
    string? Type,
    ExternalClub? From,
    ExternalClub? To);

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
    FmId ToClub);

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

public sealed record FootballProviderInfo(
    string Source,
    string DisplayName,
    bool OfficialApi,
    bool Configured,
    string FreeTierNote,
    IReadOnlyList<string> Endpoints);
