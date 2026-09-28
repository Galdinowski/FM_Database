using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Api.Endpoints;

public static class PublishedWindowEndpoints
{
    public static IEndpointRouteBuilder MapPublishedWindowEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/window").WithTags("Published window");
        group.MapGet("/state", async (IPublishedWindowService window, CancellationToken ct) =>
            Results.Ok(await window.GetAsync(ct)));
        group.MapPut("/period", async (PeriodRequest request, IPublishedWindowService window, CancellationToken ct) =>
            Results.Ok(await window.SetPeriodAsync(request.DateFrom, request.DateTo, ct)));
        group.MapPost("/fetch", async (IPublishedWindowService window, CancellationToken ct) =>
            Results.Ok(await window.FetchAsync(ct)));
        group.MapPost("/save", async (IPublishedWindowService window, CancellationToken ct) =>
            Results.Ok(await window.SaveAsync(ct)));
        group.MapGet("/draft", async (
            string? team,
            string? league,
            string? player,
            int? page,
            IPublishedWindowService window,
            CancellationToken ct) =>
            Results.Ok(Payload(await window.SearchDraftAsync(team, league, player, page ?? 1, ct))));
        group.MapGet(string.Empty, async (
            string? team,
            string? league,
            string? player,
            int? page,
            IPublishedWindowService window,
            CancellationToken ct) =>
            Results.Ok(Payload(await window.SearchAsync(team, league, player, page ?? 1, ct))));
        return app;
    }

    private static object Payload(PublishedWindowPage result) => new
    {
        result.Page,
        result.PageSize,
        result.Total,
        result.PageCount,
        dateFrom = result.DateFrom,
        dateTo = result.DateTo,
        result.Published,
        items = result.Items.Select(item => new
        {
            source = item.Source,
            player = item.PlayerName,
            playerId = item.PlayerExternalId,
            date = item.Date,
            type = item.Type,
            from = item.From?.Name,
            fromId = item.From?.ExternalId,
            to = item.To?.Name,
            toId = item.To?.ExternalId,
            league = item.LeagueName,
            leagueId = item.LeagueId,
            feeEur = item.FeeEur,
            fee = item.FeeText
        })
    };

    private sealed record PeriodRequest(DateOnly DateFrom, DateOnly DateTo);
}
