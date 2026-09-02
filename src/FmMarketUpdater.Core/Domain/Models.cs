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

public sealed record ClubChange(
    FmId Player,
    FmId FromClub,
    FmId ToClub);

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
