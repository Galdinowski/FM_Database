using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using static FmMarketUpdater.Api.Contracts.RequestValues;

namespace FmMarketUpdater.Api.Endpoints;

public static class TransferEndpoints
{
    public static IEndpointRouteBuilder MapTransferEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/transfers").WithTags("Transfers");

        group.MapGet(string.Empty, SearchTransfers);
        group.MapGet("/windows", GetWindows);
        return app;
    }

    private static IResult GetWindows() => Results.Ok(new
    {
        windows = TransferWindowPresets.All.Select(window => new
        {
            id = window.Id,
            region = window.Region,
            label = window.Label,
            dateFrom = window.From,
            dateTo = window.To,
            note = window.Note
        })
    });

    private static async Task<IResult> SearchTransfers(
        string? source,
        string? team,
        string? league,
        string? player,
        string? teamId,
        string? playerId,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int? page,
        bool? refresh,
        ITransferSearchService search,
        CancellationToken ct)
    {
        var result = await search.SearchAsync(
            new TransferSearchQuery(
                source,
                Team: FirstText(team, teamId),
                League: league,
                Player: FirstText(player, playerId),
                Page: page ?? 1,
                PageSize: TransferSearchService.PageSize,
                DateFrom: dateFrom,
                DateTo: dateTo,
                Refresh: refresh == true),
            ct);
        return Results.Ok(new
        {
            result.PageSize,
            result.Total,
            result.PageCount,
            dateFrom = result.DateFrom,
            dateTo = result.DateTo,
            fetchedAt = result.FetchedAt,
            stored = result.Stored,
            warning = result.Warning,
            items = result.Items.Select(ResponseMapper.Transfer)
        });
    }
}
