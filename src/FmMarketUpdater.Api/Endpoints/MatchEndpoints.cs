using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using static FmMarketUpdater.Api.Contracts.RequestValues;

namespace FmMarketUpdater.Api.Endpoints;

public static class MatchEndpoints
{
    public static IEndpointRouteBuilder MapMatchEndpoints(this IEndpointRouteBuilder app)
    {
        var matches = app.MapGroup("/matches").WithTags("Matches");
        matches.MapGet(string.Empty, QueryMatches);
        matches.MapPost("/confirm", async (MatchKeyRequest request, IPlayerMatchService service, CancellationToken ct) =>
            Results.Ok(ResponseMapper.Match(await service.ConfirmAsync(request.MatchKey, ct))));
        matches.MapPost("/reject", async (MatchKeyRequest request, IPlayerMatchService service, CancellationToken ct) =>
            Results.Ok(ResponseMapper.Match(await service.RejectAsync(request.MatchKey, ct))));
        matches.MapPost("/bind", async (BindMatchRequest request, IPlayerMatchService service, CancellationToken ct) =>
            Results.Ok(ResponseMapper.Match(
                await service.AssignUidAsync(request.MatchKey, request.FmPlayerShortId, request.DisplayName, ct))));
        matches.MapPost("/clubs", async (AssignClubsRequest request, IPlayerMatchService service, CancellationToken ct) =>
            Results.Ok(ResponseMapper.Match(
                await service.AssignClubsAsync(request.MatchKey, request.FromClubId, request.ToClubId, ct))));

        app.MapGroup("/sync").WithTags("Matches").MapPost("/transfers", SyncTransfers);
        return app;
    }

    private static async Task<IResult> QueryMatches(
        string? source,
        string? status,
        string? scopeKind,
        string? scopeId,
        IPlayerMatchStore store,
        CancellationToken ct)
    {
        MatchStatus? parsed = null;
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<MatchStatus>(status, true, out var value))
            parsed = value;
        var matches = await store.QueryAsync(source, parsed, scopeKind, scopeId, ct);
        return Results.Ok(matches.Select(ResponseMapper.Match));
    }

    private static async Task<IResult> SyncTransfers(
        SyncTransfersRequest request,
        IPlayerMatchService matches,
        CancellationToken ct)
    {
        var playerId = ReadId(request.PlayerId);
        var teamId = ReadId(request.TeamId);
        IReadOnlyList<PlayerMatch> synced;
        if (!string.IsNullOrWhiteSpace(playerId))
            synced = await matches.SyncPlayerAsync(request.Source, playerId, request.Force, ct);
        else if (!string.IsNullOrWhiteSpace(teamId))
            synced = await matches.SyncTeamAsync(request.Source, teamId, request.Force, ct);
        else
            synced = await matches.SyncLatestAsync(request.Source, request.Force, ct);
        return Results.Ok(new { count = synced.Count, items = synced.Select(ResponseMapper.Match) });
    }
}
