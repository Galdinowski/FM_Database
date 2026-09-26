using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Api.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty).WithTags("Catalog");

        group.MapGet("/clubs", SearchClubs);
        group.MapGet("/nations", SearchNations);
        group.MapGet("/catalog/players", async (string? q, IFmPlayerCatalog catalog, CancellationToken ct) =>
            Results.Ok(await catalog.SearchAsync(q, 40, ct)));
        group.MapPost("/catalog/players", UpsertPlayers);
        return app;
    }

    private static IResult SearchClubs(string? q, IClubCatalog clubs)
    {
        if (string.IsNullOrWhiteSpace(q))
            return Results.Ok(clubs.All.Take(50).Select(ResponseMapper.Club));
        var hit = clubs.Resolve(q);
        if (hit is not null)
            return Results.Ok(new[] { ResponseMapper.Club(hit) });
        var normalized = NameNormalizer.Normalize(q);
        return Results.Ok(clubs.All
            .Where(c => NameNormalizer.Normalize(c.Name).Contains(normalized, StringComparison.Ordinal))
            .Take(50)
            .Select(ResponseMapper.Club));
    }

    private static IResult SearchNations(string? q, INationCatalog nations)
    {
        IEnumerable<NamedFmEntity> source = nations.All;
        if (!string.IsNullOrWhiteSpace(q))
        {
            var hit = nations.Resolve(q);
            source = hit is null
                ? nations.All.Where(n => NameNormalizer.Normalize(n.Name)
                    .Contains(NameNormalizer.Normalize(q), StringComparison.Ordinal))
                : [hit];
        }

        return Results.Ok(source.Take(80).Select(n => new { n.Name, n.Id.ShortId, n.Id.LongId }));
    }

    private static async Task<IResult> UpsertPlayers(
        CatalogPlayersRequest request,
        IFmPlayerCatalog catalog,
        CancellationToken ct)
    {
        var players = (request.Players ?? [])
            .Where(p => p.ShortId > 0 && !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => new FmPlayer(p.ShortId, p.Name.Trim(), p.BirthDate, p.Nationality, p.ClubShortId, p.Position))
            .ToList();
        if (players.Count == 0)
            return Results.BadRequest("Provide at least one player with shortId and name.");
        await catalog.UpsertManyAsync(players, ct);
        return Results.Ok(new { upserted = players.Count });
    }
}
