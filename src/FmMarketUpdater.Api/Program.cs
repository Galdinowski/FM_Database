using System.Text.Json;
using FmMarketUpdater.Core;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Persistence;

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
    AppSchema.Ensure(db);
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
    catch (ArgumentException ex)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});

app.MapGet("/health", async (
    IClubCatalog clubs,
    INationCatalog nations,
    IFootballDataRouter router,
    IFmPlayerCatalog players,
    IPlayerMatchStore matches,
    IEditorPathLocator paths,
    CancellationToken ct) =>
{
    var review = await matches.QueryAsync(null, MatchStatus.ReviewRequired, null, null, ct);
    var confirmed = await matches.QueryAsync(null, MatchStatus.Confirmed, null, null, ct);
    return Results.Ok(new
    {
        status = "ok",
        clubs = clubs.All.Count,
        nations = nations.All.Count,
        fmPlayers = await players.CountAsync(ct),
        matchesReview = review.Count,
        matchesConfirmed = confirmed.Count,
        editorData = paths.Locate(),
        defaultSource = SafeDefault(router),
        providers = router.Describe()
    });
});

app.MapGet("/providers", (IFootballDataRouter router) => Results.Ok(new
{
    defaultSource = SafeDefault(router),
    providers = router.Describe()
}));

app.MapGet("/paths", (IEditorPathLocator paths) => Results.Ok(paths.Locate()));

app.MapGet("/metrics", async (
    IAppMetrics metrics,
    IPlayerMatchStore matches,
    IFmPlayerCatalog players,
    CancellationToken ct) =>
{
    var review = await matches.QueryAsync(null, MatchStatus.ReviewRequired, null, null, ct);
    var confirmed = await matches.QueryAsync(null, MatchStatus.Confirmed, null, null, ct);
    return Results.Ok(metrics.Snapshot(review.Count, confirmed.Count, await players.CountAsync(ct)));
});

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

app.MapGet("/teams", async (string? source, string? q, IFootballDataRouter router, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q))
        return Results.BadRequest("Provide q.");
    var provider = router.Resolve(source);
    return Results.Ok(await provider.SearchTeamsAsync(q, ct));
});

app.MapGet("/players", async (string? source, string? teamId, int? season, string? search, IFootballDataRouter router, CancellationToken ct) =>
{
    var provider = router.Resolve(source);
    if (!string.IsNullOrWhiteSpace(search))
        return Results.Ok(await provider.SearchPlayersAsync(search, ct));
    if (string.IsNullOrWhiteSpace(teamId))
        return Results.BadRequest("Provide teamId or search.");
    return Results.Ok(await provider.GetPlayersByTeamAsync(teamId, season, ct));
});

app.MapGet("/transfers", async (string? source, string? teamId, string? playerId, IFootballDataRouter router, CancellationToken ct) =>
{
    var provider = router.Resolve(source);
    if (!string.IsNullOrWhiteSpace(playerId))
        return Results.Ok(await provider.GetTransfersByPlayerAsync(playerId, ct));
    if (!string.IsNullOrWhiteSpace(teamId))
        return Results.Ok(await provider.GetTransfersByTeamAsync(teamId, ct));
    return Results.BadRequest("Provide teamId or playerId.");
});

app.MapGet("/catalog/players", async (string? q, IFmPlayerCatalog catalog, CancellationToken ct) =>
    Results.Ok(await catalog.SearchAsync(q, 40, ct)));

app.MapPost("/catalog/players", async (CatalogPlayersRequest request, IFmPlayerCatalog catalog, CancellationToken ct) =>
{
    var players = (request.Players ?? [])
        .Where(p => p.ShortId > 0 && !string.IsNullOrWhiteSpace(p.Name))
        .Select(p => new FmPlayer(p.ShortId, p.Name.Trim(), p.BirthDate, p.Nationality, p.ClubShortId, p.Position))
        .ToList();
    if (players.Count == 0)
        return Results.BadRequest("Provide at least one player with shortId and name.");
    await catalog.UpsertManyAsync(players, ct);
    return Results.Ok(new { upserted = players.Count });
});

app.MapGet("/identities", async (IPlayerIdentityStore store, CancellationToken ct) =>
    Results.Ok(await store.GetAllAsync(ct)));

app.MapPost("/identities", async (UpsertIdentityRequest request, IPlayerIdentityStore store, CancellationToken ct) =>
{
    var identity = PlayerIdentityBinder.Bind(
        request.Source,
        request.ExternalPlayerId,
        request.ApiFootballPlayerId,
        request.FmPlayerShortId,
        request.DisplayName);
    await store.UpsertAsync(identity, ct);
    return Results.Ok(identity);
});

app.MapDelete("/identities/{source}/{externalPlayerId}", async (string source, string externalPlayerId, IPlayerIdentityStore store, CancellationToken ct) =>
    await store.DeleteAsync(source, externalPlayerId, ct) ? Results.NoContent() : Results.NotFound());

app.MapGet("/matches", async (string? source, string? status, string? scopeKind, string? scopeId, IPlayerMatchStore store, CancellationToken ct) =>
{
    MatchStatus? parsed = null;
    if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<MatchStatus>(status, true, out var value))
        parsed = value;
    var matches = await store.QueryAsync(source, parsed, scopeKind, scopeId, ct);
    return Results.Ok(matches.Select(MapMatch));
});

app.MapPost("/sync/transfers", async (SyncTransfersRequest request, IPlayerMatchService matches, CancellationToken ct) =>
{
    var playerId = ReadId(request.PlayerId);
    var teamId = ReadId(request.TeamId);
    IReadOnlyList<PlayerMatch> synced;
    if (!string.IsNullOrWhiteSpace(playerId))
        synced = await matches.SyncPlayerAsync(request.Source, playerId, request.Force, ct);
    else if (!string.IsNullOrWhiteSpace(teamId))
        synced = await matches.SyncTeamAsync(request.Source, teamId, request.Force, ct);
    else
        return Results.BadRequest("Provide teamId or playerId.");
    return Results.Ok(new { count = synced.Count, items = synced.Select(MapMatch) });
});

app.MapPost("/matches/confirm", async (MatchKeyRequest request, IPlayerMatchService matches, CancellationToken ct) =>
    Results.Ok(MapMatch(await matches.ConfirmAsync(request.MatchKey, ct))));

app.MapPost("/matches/reject", async (MatchKeyRequest request, IPlayerMatchService matches, CancellationToken ct) =>
    Results.Ok(MapMatch(await matches.RejectAsync(request.MatchKey, ct))));

app.MapPost("/matches/bind", async (BindMatchRequest request, IPlayerMatchService matches, CancellationToken ct) =>
    Results.Ok(MapMatch(await matches.AssignUidAsync(request.MatchKey, request.FmPlayerShortId, request.DisplayName, ct))));

app.MapPost("/export/xml", (ExportXmlRequest request, IEditorXmlExporter exporter) =>
{
    var changes = request.Changes.Select(row => new ClubChange(
        FmId.FromRaw(row.FmPlayerId),
        FmId.FromRaw(row.FromClubId),
        FmId.FromRaw(row.ToClubId))).ToList();
    var xml = exporter.ExportClubChanges(changes, DateTimeOffset.Now);
    return Results.Text(xml, "application/xml");
});

app.MapPost("/export/confirmed", async (ExportConfirmedRequest request, ITransferExportService exporter, CancellationToken ct) =>
{
    var result = await exporter.ExportConfirmedAsync(request.Source, request.ScopeKind, request.ScopeId, ct);
    return Results.Ok(MapExport(result, request.Source));
});

app.MapPost("/export/from-transfers", async (ExportFromTransfersRequest request, ITransferExportService exporter, CancellationToken ct) =>
{
    var playerId = ReadId(request.PlayerId);
    var teamId = ReadId(request.TeamId);
    TransferExportResult result;
    if (!string.IsNullOrWhiteSpace(playerId))
        result = await exporter.BuildFromPlayerTransfersAsync(request.Source, playerId, ct);
    else if (!string.IsNullOrWhiteSpace(teamId))
        result = await exporter.BuildFromTeamTransfersAsync(request.Source, teamId, ct);
    else
        return Results.BadRequest("Provide teamId or playerId.");

    return Results.Ok(MapExport(result, request.Source));
});

app.Run();

static string? SafeDefault(IFootballDataRouter router)
{
    try
    {
        return router.DefaultSource;
    }
    catch (InvalidOperationException)
    {
        return null;
    }
}

static object MapClub(NamedFmEntity club) => new
{
    club.Name,
    club.GenderTag,
    club.Id.ShortId,
    club.Id.LongId
};

static object MapMatch(PlayerMatch match) => new
{
    matchKey = match.MatchKey,
    source = match.Source,
    player = match.PlayerName,
    playerApiId = match.ExternalPlayerId,
    date = match.TransferDate,
    type = match.TransferType,
    fromApi = match.FromApiName,
    toApi = match.ToApiName,
    fromApiId = match.FromApiId,
    toApiId = match.ToApiId,
    fromFm = match.FromFmName,
    toFm = match.ToFmName,
    fromFmId = match.FromFmShortId,
    toFmId = match.ToFmShortId,
    fmPlayerId = match.FmPlayerShortId,
    fmPlayerName = match.FmPlayerName,
    matchStatus = match.Status.ToString(),
    matchScore = match.Score,
    factors = match.Factors,
    candidates = match.Candidates,
    birthDate = match.BirthDate,
    nationality = match.Nationality,
    scopeKind = match.ScopeKind,
    scopeId = match.ScopeId
};

static object MapExport(TransferExportResult result, string? requestedSource) => new
{
    source = result.Items.FirstOrDefault()?.Transfer.Source ?? requestedSource,
    xml = result.Xml,
    exported = result.Items.Count(x => x.Change is not null),
    skipped = result.Items.Count(x => x.Change is null),
    issues = result.Issues ?? [],
    items = result.Items.Select(x => new
    {
        matchKey = x.MatchKey,
        source = x.Transfer.Source,
        player = x.Transfer.PlayerName,
        playerApiId = x.Transfer.PlayerExternalId,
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
};

static string? ReadId(JsonElement el) => el.ValueKind switch
{
    JsonValueKind.String => string.IsNullOrWhiteSpace(el.GetString()) ? null : el.GetString(),
    JsonValueKind.Number => el.GetRawText(),
    _ => null
};

public sealed record ExportXmlChange(long FmPlayerId, long FromClubId, long ToClubId);

public sealed record ExportXmlRequest(List<ExportXmlChange> Changes);

public sealed class ExportFromTransfersRequest
{
    public string? Source { get; init; }
    public JsonElement TeamId { get; init; }
    public JsonElement PlayerId { get; init; }
}

public sealed class SyncTransfersRequest
{
    public string? Source { get; init; }
    public JsonElement TeamId { get; init; }
    public JsonElement PlayerId { get; init; }
    public bool Force { get; init; }
}

public sealed record ExportConfirmedRequest(string? Source, string? ScopeKind, string? ScopeId);

public sealed record MatchKeyRequest(string MatchKey);

public sealed record BindMatchRequest(string MatchKey, long FmPlayerShortId, string? DisplayName);

public sealed record CatalogPlayerRequest(
    long ShortId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    long? ClubShortId,
    string? Position);

public sealed record CatalogPlayersRequest(List<CatalogPlayerRequest>? Players);

public sealed record UpsertIdentityRequest(
    string? Source,
    string? ExternalPlayerId,
    int? ApiFootballPlayerId,
    long FmPlayerShortId,
    string? DisplayName);

public partial class Program;
