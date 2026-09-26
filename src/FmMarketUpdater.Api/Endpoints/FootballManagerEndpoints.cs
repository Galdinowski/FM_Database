using FmMarketUpdater.Api.Contracts;
using FmMarketUpdater.Api.Mapping;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Options;
using static FmMarketUpdater.Api.Contracts.RequestValues;

namespace FmMarketUpdater.Api.Endpoints;

public static class FootballManagerEndpoints
{
    public static IEndpointRouteBuilder MapFootballManagerEndpoints(this IEndpointRouteBuilder app)
    {
        var imports = app.MapGroup("/api/admin/football-manager/import").WithTags("Football Manager import");
        imports.MapPost("/players", ImportPlayers);
        imports.MapPost("/clubs", ImportClubs);
        imports.MapPost("/file", ImportFile).DisableAntiforgery();
        imports.MapGet("/{importId:guid}", GetImport);

        var catalog = app.MapGroup("/api/football-manager").WithTags("Football Manager catalog");
        catalog.MapGet("/players/{fmUid:long}", GetPlayer);
        catalog.MapGet("/players/search", SearchPlayers);
        catalog.MapGet("/clubs/{fmUid:long}", GetClub);
        return app;
    }

    private static async Task<IResult> ImportPlayers(
        HttpRequest http,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var query = http.Query["q"].FirstOrDefault() ?? await ReadQuery(http, ct);
        var result = await imports.ImportAsync(
            new ImportRequest(FootballSources.FootballManagerBlog, FmEntityType.Player, Query: query),
            ct);
        return Results.Ok(ResponseMapper.Import(result));
    }

    private static async Task<IResult> ImportClubs(
        HttpRequest http,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var query = http.Query["q"].FirstOrDefault() ?? await ReadQuery(http, ct);
        var source = string.IsNullOrWhiteSpace(query)
            ? FootballSources.Fmme
            : FootballSources.FootballManagerBlog;
        var result = await imports.ImportAsync(
            new ImportRequest(source, FmEntityType.Club, Query: query),
            ct);
        return Results.Ok(ResponseMapper.Import(result));
    }

    private static async Task<IResult> ImportFile(
        HttpRequest http,
        IFootballManagerImportService imports,
        IOptions<FootballManagerImportOptions> options,
        CancellationToken ct)
    {
        if (!http.HasFormContentType)
            return Results.BadRequest(new { error = "Envie multipart/form-data com o campo file." });

        var form = await http.ReadFormAsync(ct);
        var file = form.Files.GetFile("file") ?? form.Files.GetFile("File");
        if (file is null)
            return Results.BadRequest(new { error = "Campo file é obrigatório." });
        if (file.Length <= 0)
            return Results.BadRequest(new { error = "O ficheiro está vazio." });
        if (file.Length > options.Value.MaxFileBytes)
        {
            return Results.BadRequest(new
            {
                error = $"O ficheiro excede o tamanho máximo de {options.Value.MaxFileBytes} bytes."
            });
        }

        var entityType = ParseEntityType(form["entityType"].ToString());
        Guid? resume = Guid.TryParse(form["resumeImportId"].ToString(), out var resumeId) ? resumeId : null;
        await using var stream = file.OpenReadStream();
        var result = await imports.ImportAsync(
            new ImportRequest(
                FirstText(form["source"].ToString(), FootballSources.GenieScout26) ?? FootballSources.GenieScout26,
                entityType,
                File: stream,
                FileName: file.FileName,
                ContentType: file.ContentType,
                ResumeImportId: resume),
            ct);
        return Results.Ok(ResponseMapper.Import(result));
    }

    private static async Task<IResult> GetImport(
        Guid importId,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var batch = await imports.GetBatchAsync(importId, ct);
        return batch is null ? Results.NotFound() : Results.Ok(ResponseMapper.ImportBatch(batch));
    }

    private static async Task<IResult> GetPlayer(
        long fmUid,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var player = await imports.GetPlayerAsync(fmUid, ct);
        return player is null ? Results.NotFound() : Results.Ok(ResponseMapper.CatalogPlayer(player));
    }

    private static async Task<IResult> SearchPlayers(
        string? name,
        string? q,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var needle = FirstText(name, q);
        return Results.Ok((await imports.SearchPlayersAsync(needle, 40, ct)).Select(ResponseMapper.CatalogPlayer));
    }

    private static async Task<IResult> GetClub(
        long fmUid,
        IFootballManagerImportService imports,
        CancellationToken ct)
    {
        var club = await imports.GetClubAsync(fmUid, ct);
        return club is null ? Results.NotFound() : Results.Ok(ResponseMapper.CatalogClub(club));
    }

    private static async Task<string?> ReadQuery(HttpRequest http, CancellationToken cancellationToken)
    {
        if (http.ContentLength is null or 0 ||
            http.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
            return http.Query["query"].FirstOrDefault();
        var body = await http.ReadFromJsonAsync<WebImportBody>(cancellationToken);
        return FirstText(body?.Q, body?.Query);
    }

    private static FmEntityType ParseEntityType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Equals("player", StringComparison.OrdinalIgnoreCase))
            return FmEntityType.Player;
        if (raw.Equals("club", StringComparison.OrdinalIgnoreCase))
            return FmEntityType.Club;
        throw new InvalidOperationException("entityType deve ser Player ou Club.");
    }
}
