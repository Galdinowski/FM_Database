using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/identities").WithTags("Identities");

        group.MapGet(string.Empty, async (IPlayerIdentityStore store, CancellationToken ct) =>
            Results.Ok(await store.GetAllAsync(ct)));
        group.MapPost(string.Empty, UpsertIdentity);
        group.MapDelete("/{source}/{externalPlayerId}", async (
            string source,
            string externalPlayerId,
            IPlayerIdentityStore store,
            CancellationToken ct) =>
            await store.DeleteAsync(source, externalPlayerId, ct) ? Results.NoContent() : Results.NotFound());
        return app;
    }

    private static async Task<IResult> UpsertIdentity(
        UpsertIdentityRequest request,
        IPlayerIdentityStore store,
        CancellationToken ct)
    {
        var identity = PlayerIdentityBinder.Bind(
            request.Source,
            request.ExternalPlayerId,
            request.ApiFootballPlayerId,
            request.FmPlayerShortId,
            request.DisplayName);
        await store.UpsertAsync(identity, ct);
        return Results.Ok(identity);
    }
}
