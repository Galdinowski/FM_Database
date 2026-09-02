using FmMarketUpdater.Core;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy
        .AllowAnyHeader()
        .AllowAnyMethod()
        .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173"));
});
builder.Services.AddFmMarketUpdater(builder.Configuration);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (InvalidOperationException ex)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});

app.MapGet("/health", (IClubCatalog clubs, INationCatalog nations) => Results.Ok(new
{
    status = "ok",
    clubs = clubs.All.Count,
    nations = nations.All.Count
}));

app.MapGet("/clubs", (string? q, IClubCatalog clubs) =>
{
    if (string.IsNullOrWhiteSpace(q))
        return Results.Ok(clubs.All.Take(50).Select(MapClub));
    var hit = clubs.Resolve(q);
    if (hit is not null)
        return Results.Ok(new[] { MapClub(hit) });
    var normalized = NameNormalizer.Normalize(q);
    return Results.Ok(clubs.All
        .Where(c => NameNormalizer.Normalize(c.Name).Contains(normalized, StringComparison.Ordinal))
        .Take(50)
        .Select(MapClub));
});

app.MapGet("/nations", (string? q, INationCatalog nations) =>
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
});

app.MapGet("/players", async (int? teamId, int? season, string? search, IFootballDataProvider provider, CancellationToken ct) =>
{
    if (!string.IsNullOrWhiteSpace(search))
        return Results.Ok(await provider.SearchPlayersAsync(search, ct));
    if (teamId is null)
        return Results.BadRequest("Provide teamId or search.");
    return Results.Ok(await provider.GetPlayersByTeamAsync(teamId.Value, season ?? DateTime.UtcNow.Year, ct));
});

app.MapGet("/transfers", async (int? teamId, int? playerId, IFootballDataProvider provider, CancellationToken ct) =>
{
    if (playerId is int pid)
        return Results.Ok(await provider.GetTransfersByPlayerAsync(pid, ct));
    if (teamId is int tid)
        return Results.Ok(await provider.GetTransfersByTeamAsync(tid, ct));
    return Results.BadRequest("Provide teamId or playerId.");
});

app.MapGet("/identities", async (IPlayerIdentityStore store, CancellationToken ct) =>
    Results.Ok(await store.GetAllAsync(ct)));

app.MapPost("/identities", async (PlayerIdentity identity, IPlayerIdentityStore store, CancellationToken ct) =>
{
    await store.UpsertAsync(identity, ct);
    return Results.Ok(identity);
});

app.MapPost("/export/xml", (ExportXmlRequest request, IEditorXmlExporter exporter) =>
{
    var changes = request.Changes.Select(row => new ClubChange(
        FmId.FromRaw(row.FmPlayerId),
        FmId.FromRaw(row.FromClubId),
        FmId.FromRaw(row.ToClubId))).ToList();
    var xml = exporter.ExportClubChanges(changes, DateTimeOffset.Now);
    return Results.Text(xml, "application/xml");
});

app.MapPost("/export/from-transfers", async (ExportFromTransfersRequest request, ITransferExportService exporter, CancellationToken ct) =>
{
    TransferExportResult result;
    if (request.PlayerId is int playerId)
        result = await exporter.BuildFromPlayerTransfersAsync(playerId, ct);
    else if (request.TeamId is int teamId)
        result = await exporter.BuildFromTeamTransfersAsync(teamId, ct);
    else
        return Results.BadRequest("Provide teamId or playerId.");

    return Results.Ok(new
    {
        xml = result.Xml,
        exported = result.Items.Count(x => x.Change is not null),
        skipped = result.Items.Count(x => x.Change is null),
        items = result.Items.Select(x => new
        {
            player = x.Transfer.PlayerName,
            playerApiId = x.Transfer.PlayerApiId,
            date = x.Transfer.Date,
            type = x.Transfer.Type,
            fromApi = x.Transfer.From?.Name,
            toApi = x.Transfer.To?.Name,
            fromFm = x.FromClub?.Name,
            toFm = x.ToClub?.Name,
            fromFmId = x.FromClub?.Id.ShortId,
            toFmId = x.ToClub?.Id.ShortId,
            fmPlayerId = x.Identity?.FmPlayerShortId,
            matchStatus = x.Match.Status.ToString(),
            matchScore = x.Match.Score,
            factors = x.Match.Factors,
            willExport = x.Change is not null
        })
    });
});

app.Run();

static object MapClub(NamedFmEntity club) => new
{
    club.Name,
    club.GenderTag,
    club.Id.ShortId,
    club.Id.LongId
};

public sealed record ExportXmlChange(long FmPlayerId, long FromClubId, long ToClubId);

public sealed record ExportXmlRequest(List<ExportXmlChange> Changes);

public sealed record ExportFromTransfersRequest(int? TeamId, int? PlayerId);
