using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class DatabaseEndpoints
{
    public static IEndpointRouteBuilder MapDatabaseEndpoints(this IEndpointRouteBuilder app)
    {
        var databases = app.MapGroup("/databases").WithTags("Database");
        databases.MapGet(string.Empty, async (ISavedDatabaseArchive archive, CancellationToken ct) =>
            Results.Ok(await archive.ListAsync(ct)));
        databases.MapGet("/{id:long}/browse", async (
            long id,
            string? kind,
            string? q,
            int? page,
            ISavedDatabaseArchive archive,
            CancellationToken ct) =>
            Results.Ok(await archive.BrowseAsync(id, kind ?? "players", q, page ?? 1, ct)));
        databases.MapPost("/extract", async (ISavedDatabaseArchive archive, CancellationToken ct) =>
            Results.Ok(await archive.ExtractAsync(ct)));
        databases.MapDelete("/{id:long}", async (long id, ISavedDatabaseArchive archive, CancellationToken ct) =>
        {
            await archive.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        app.MapGroup("/database").WithTags("Database")
            .MapPost("/map", async (DatabaseMapRequest? request, IDatabaseMapService maps, CancellationToken ct) =>
            {
                var databaseId = request?.DatabaseId;
                var result = request?.ReviewId is long reviewId
                    ? await maps.MapReviewAsync(reviewId, databaseId, ct)
                    : await maps.MapAsync(request?.Source, databaseId, ct);
                return Results.Ok(ResponseMapper.DatabaseMap(result));
            });
        return app;
    }
}
