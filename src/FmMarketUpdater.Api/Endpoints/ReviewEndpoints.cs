using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class ReviewEndpoints
{
    public static IEndpointRouteBuilder MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/reviews").WithTags("Reviews");
        group.MapGet("/preview", async (
            string? team,
            string? league,
            string? player,
            int? xmlPage,
            int? incompletePage,
            IReviewArchive reviews,
            CancellationToken ct) =>
            Results.Ok(await reviews.PreviewAsync(team, league, player, xmlPage ?? 1, incompletePage ?? 1, ct)));
        group.MapGet(string.Empty, async (IReviewArchive reviews, CancellationToken ct) =>
            Results.Ok(await reviews.ListAsync(ct)));
        group.MapPost(string.Empty, async (ReviewFilter request, IReviewArchive reviews, CancellationToken ct) =>
            Results.Ok(await reviews.SaveAsync(request.Team, request.League, request.Player, ct)));
        group.MapDelete("/{id:long}", async (long id, IReviewArchive reviews, CancellationToken ct) =>
        {
            await reviews.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:long}/xml", async (long id, XmlSource? request, IReviewArchive reviews, CancellationToken ct) =>
            Results.Ok(await reviews.XmlAsync(id, request?.DatabaseId, ct)));
        return app;
    }

    private sealed record ReviewFilter(string? Team, string? League, string? Player);

    private sealed record XmlSource(long? DatabaseId);
}
