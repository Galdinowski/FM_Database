using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Api.Endpoints;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty).WithTags("System");

        group.MapGet("/health", GetHealth);
        group.MapGet("/providers", GetProviders);
        group.MapGet("/integrations", GetIntegrations);
        group.MapGet("/paths", (IEditorPathLocator paths) => Results.Ok(paths.Locate()));
        group.MapGet("/metrics", GetMetrics);
        return app;
    }

    private static async Task<IResult> GetHealth(
        IClubCatalog clubs,
        INationCatalog nations,
        IFootballDataRouter router,
        IFmPlayerCatalog players,
        IPlayerMatchStore matches,
        IEditorPathLocator paths,
        CancellationToken ct)
    {
        var review = await matches.QueryAsync(null, MatchStatus.ReviewRequired, null, null, ct);
        var confirmed = await matches.QueryAsync(null, MatchStatus.Confirmed, null, null, ct);
        return Results.Ok(new
        {
            status = "ok",
            clubs = clubs.All.Count,
            nations = nations.All.Count,
            fmPlayers = await players.CountAsync(ct),
            matchesReview = review.Count,
            matchesConfirmed = confirmed.Count,
            editorData = paths.Locate(),
            defaultSource = SafeDefault(router),
            defaultLatestSource = SafeDefaultLatest(router),
            providers = router.Describe()
        });
    }

    private static IResult GetProviders(IFootballDataRouter router) => Results.Ok(new
    {
        defaultSource = SafeDefault(router),
        defaultLatestSource = SafeDefaultLatest(router),
        providers = router.Describe()
    });

    private static async Task<IResult> GetIntegrations(IFootballDataRouter router, CancellationToken ct)
    {
        var items = await router.ProbeAsync(ct);
        return Results.Ok(new
        {
            providers = items.Select(item => new
            {
                item.Provider.Source,
                item.Provider.DisplayName,
                item.Provider.OfficialApi,
                item.Provider.Configured,
                item.Provider.FreeTierNote,
                item.Provider.SupportsLatestTransfers,
                item.Status,
                item.Detail
            })
        });
    }

    private static async Task<IResult> GetMetrics(
        IAppMetrics metrics,
        IPlayerMatchStore matches,
        IFmPlayerCatalog players,
        CancellationToken ct)
    {
        var review = await matches.QueryAsync(null, MatchStatus.ReviewRequired, null, null, ct);
        var confirmed = await matches.QueryAsync(null, MatchStatus.Confirmed, null, null, ct);
        return Results.Ok(metrics.Snapshot(review.Count, confirmed.Count, await players.CountAsync(ct)));
    }

    private static string? SafeDefault(IFootballDataRouter router)
    {
        try
        {
            return router.DefaultSource;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string? SafeDefaultLatest(IFootballDataRouter router)
    {
        try
        {
            return router.DefaultLatestSource;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
