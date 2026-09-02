namespace FmMarketUpdater.Core.Domain;

public sealed record NamedFmEntity(string Name, FmId Id, string? GenderTag);

public sealed record ExternalPlayer(
    int ApiFootballId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    int? TeamId,
    string? TeamName);

public sealed record ExternalClub(int ApiFootballId, string Name);

public sealed record ExternalTransfer(
    int PlayerApiId,
    string PlayerName,
    DateOnly? Date,
    string? Type,
    ExternalClub? From,
    ExternalClub? To);

public sealed record PlayerIdentity(
    int ApiFootballPlayerId,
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
    int ApiFootballPlayerId,
    string ApiPlayerName,
    long? FmPlayerShortId,
    int Score,
    MatchStatus Status,
    IReadOnlyList<MatchFactor> Factors);
