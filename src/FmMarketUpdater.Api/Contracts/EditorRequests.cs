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
        request?.TeamUid);
}
