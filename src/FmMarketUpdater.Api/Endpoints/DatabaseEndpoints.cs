using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class DatabaseEndpoints
{
    public static IEndpointRouteBuilder MapDatabaseEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/database").WithTags("Database")
            .MapPost("/map", async (DatabaseMapRequest? request, IDatabaseMapService maps, CancellationToken ct) =>
                Results.Ok(ResponseMapper.DatabaseMap(await maps.MapAsync(request?.Source, ct))));
        return app;
    }
}
