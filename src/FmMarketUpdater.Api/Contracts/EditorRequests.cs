using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Contracts;

public sealed class EditorPlayerWriteRequest
{
    public int? CurrentAbility { get; init; }
    public int? PotentialAbility { get; init; }
    public uint? WeeklyWage { get; init; }
    public DateOnly? ContractEnd { get; init; }
    public Dictionary<string, int>? Fields { get; init; }
    public uint? ClubUid { get; init; }
    public uint? TeamUid { get; init; }
    public int? PreferredFoot { get; init; }
    public int? PlayingTime { get; init; }
    public int? SquadNumber { get; init; }
    public int? ContractType { get; init; }
    public bool ClearInjuries { get; init; }
    public List<string>? TraitIds { get; init; }
    public string? Deal { get; init; }
    public DateOnly? LoanEnd { get; init; }
    public uint? LoanWeeklyWage { get; init; }
    public int? LoanPlayingTime { get; init; }
}

public sealed class EditorClubWriteRequest
{
    public int? Reputation { get; init; }
    public Dictionary<string, int>? Fields { get; init; }
}

public static class EditorWrites
{
    public static FmPlayerWrite ToWrite(this EditorPlayerWriteRequest? request) => new(
        request?.CurrentAbility,
        request?.PotentialAbility,
        request?.WeeklyWage,
        request?.ContractEnd,
        request?.Fields,
        request?.ClubUid,
        request?.TeamUid,
        request?.PreferredFoot,
        request?.PlayingTime,
        request?.SquadNumber,
        request?.ContractType,
        request?.ClearInjuries ?? false,
        request?.TraitIds,
        request?.Deal,
        request?.LoanEnd,
        request?.LoanWeeklyWage,
        request?.LoanPlayingTime);

    public static FmClubWrite ToClub(this EditorClubWriteRequest? request) =>
        new(request?.Reputation, request?.Fields);
}
