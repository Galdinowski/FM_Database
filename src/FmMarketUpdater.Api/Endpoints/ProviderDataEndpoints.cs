using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class ProviderDataEndpoints
{
    public static IEndpointRouteBuilder MapProviderDataEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty).WithTags("Provider data");

        group.MapGet("/teams", SearchTeams);
        group.MapGet("/players", GetPlayers);
        return app;
    }

    private static async Task<IResult> SearchTeams(
        string? source,
        string? q,
        IFootballDataRouter router,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q))
            return Results.BadRequest("Provide q.");
        var provider = router.Resolve(source);
        return Results.Ok(await provider.SearchTeamsAsync(q, ct));
    }

    private static async Task<IResult> GetPlayers(
        string? source,
        string? teamId,
        int? season,
        string? search,
        IFootballDataRouter router,
        CancellationToken ct)
    {
        var provider = router.Resolve(source);
        if (!string.IsNullOrWhiteSpace(search))
            return Results.Ok(await provider.SearchPlayersAsync(search, ct));
        if (string.IsNullOrWhiteSpace(teamId))
            return Results.BadRequest("Provide teamId or search.");
        return Results.Ok(await provider.GetPlayersByTeamAsync(teamId, season, ct));
    }
}
