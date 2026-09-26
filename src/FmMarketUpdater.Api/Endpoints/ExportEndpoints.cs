using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using static FmMarketUpdater.Api.Contracts.RequestValues;

namespace FmMarketUpdater.Api.Endpoints;

public static class ExportEndpoints
{
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/export").WithTags("Export");

        group.MapPost("/xml", ExportXml);
        group.MapPost("/confirmed", ExportConfirmed);
        group.MapPost("/from-transfers", ExportFromTransfers);
        return app;
    }

    private static IResult ExportXml(ExportXmlRequest request, IEditorXmlExporter exporter)
    {
        var changes = request.Changes.Select(row => new ClubChange(
            FmId.FromRaw(row.FmPlayerId),
            FmId.FromRaw(row.FromClubId),
            FmId.FromRaw(row.ToClubId))).ToList();
        var xml = exporter.ExportClubChanges(changes, DateTimeOffset.Now);
        return Results.Text(xml, "application/xml");
    }

    private static async Task<IResult> ExportConfirmed(
        ExportConfirmedRequest request,
        ITransferExportService exporter,
        CancellationToken ct)
    {
        var result = await exporter.ExportConfirmedAsync(request.Source, request.ScopeKind, request.ScopeId, ct);
        return Results.Ok(ResponseMapper.Export(result, request.Source));
    }

    private static async Task<IResult> ExportFromTransfers(
        ExportFromTransfersRequest request,
        ITransferExportService exporter,
        CancellationToken ct)
    {
        var playerId = ReadId(request.PlayerId);
        var teamId = ReadId(request.TeamId);
        TransferExportResult result;
        if (!string.IsNullOrWhiteSpace(playerId))
            result = await exporter.BuildFromPlayerTransfersAsync(request.Source, playerId, ct);
        else if (!string.IsNullOrWhiteSpace(teamId))
            result = await exporter.BuildFromTeamTransfersAsync(request.Source, teamId, ct);
        else
            result = await exporter.BuildFromLatestTransfersAsync(request.Source, ct);

        return Results.Ok(ResponseMapper.Export(result, request.Source));
    }
}
