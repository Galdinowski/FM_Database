using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.FootballManager;

public sealed class FootballManagerBlogClient
{
    private readonly FootballManagerBlogOptions _options;
    private readonly ResilientHttp _http;

    public FootballManagerBlogClient(
        HttpClient http,
        IOptions<FootballManagerBlogOptions> options,
        ILogger<FootballManagerBlogClient> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _options = options.Value;
        _http = new ResilientHttp(
            http,
            logger,
            "FootballManagerBlog",
            Math.Max(1, _options.MaxConcurrency),
            cache,
            cacheContext,
            policy,
            metrics);
    }

    public bool IsEnabled => _options.Enabled;

    public async Task<IReadOnlyList<IncomingFmRecord>> SearchAsync(
        FmEntityType entityType,
        string query,
        CancellationToken cancellationToken)
    {
        var type = entityType == FmEntityType.Club ? "club" : "player";
        using var document = await _http.GetJsonAsync(
            $"api/entity-search?type={type}&q={Uri.EscapeDataString(query)}",
            cancellationToken);
        return Parse(document.RootElement, entityType);
    }

    internal static IReadOnlyList<IncomingFmRecord> Parse(JsonElement root, FmEntityType entityType)
    {
        var records = new List<IncomingFmRecord>();
        foreach (var item in FootballJson.EnumerateArray(root, "results"))
        {
            var uid = FootballJson.GetInt64(item, "fm_uid", "fmUid", "uid");
            var name = FootballJson.GetString(item, "name");
            if (uid is null or <= 0 || string.IsNullOrWhiteSpace(name))
                continue;
            if (!FmId.TryFromRaw(uid.Value, out var id))
                continue;

            if (entityType == FmEntityType.Club)
            {
                records.Add(new IncomingFmRecord(
                    FmEntityType.Club,
                    id.ShortId,
                    name,
                    CompetitionName: FootballJson.GetString(item, "competition_name", "competitionName"),
                    CompetitionFmUid: FootballJson.GetInt64(item, "competition_uid", "competitionUid"),
                    SourceUrl: $"https://database.footballmanagerblog.org/fm26/clubs/{id.ShortId}"));
                continue;
            }

            records.Add(new IncomingFmRecord(
                FmEntityType.Player,
                id.ShortId,
                name,
                Nationality: FootballJson.GetString(item, "nation", "nationality"),
                Position: FootballJson.GetString(item, "position_summary", "position"),
                ClubName: FootballJson.GetString(item, "club_name", "club"),
                SourceUrl: $"https://database.footballmanagerblog.org/fm26/players/{id.ShortId}"));
        }

        return records;
    }
}

public sealed class FootballManagerBlogImporter : IFootballManagerDataImporter
{
    private readonly FootballManagerBlogClient _client;
    private readonly FootballManagerImportOptions _importOptions;

    public FootballManagerBlogImporter(
        FootballManagerBlogClient client,
        IOptions<FootballManagerImportOptions> importOptions)
    {
        _client = client;
        _importOptions = importOptions.Value;
    }

    public string Source => FootballSources.FootballManagerBlog;

    public bool Supports(ImportRequest request) =>
        request.File is null &&
        (string.IsNullOrWhiteSpace(request.Source) ||
         request.Source.Equals(Source, StringComparison.OrdinalIgnoreCase)) &&
        (request.EntityType == FmEntityType.Player || !string.IsNullOrWhiteSpace(request.Query));

    public Task<IReadOnlyList<IncomingFmRecord>> ReadAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        if (!_client.IsEnabled)
            throw new InvalidOperationException("Football Manager Blog está desativado em FootballManagerBlog:Enabled.");
        var query = request.Query?.Trim();
        if (string.IsNullOrWhiteSpace(query) || query.Length < _importOptions.MinSearchQueryLength)
        {
            throw new InvalidOperationException(
                "A busca web do FM Blog exige q com nome ou FM UID. Não existe dump em massa permitido; use um ficheiro Genie Scout ou o catálogo FMME de clubes.");
        }

        return _client.SearchAsync(request.EntityType, query, cancellationToken);
    }
}

public sealed class FmmeClubImporter : IFootballManagerDataImporter
{
    private readonly IClubCatalog _clubs;

    public FmmeClubImporter(IClubCatalog clubs)
    {
        _clubs = clubs;
    }

    public string Source => FootballSources.Fmme;

    public bool Supports(ImportRequest request) =>
        request.File is null &&
        request.EntityType == FmEntityType.Club &&
        string.IsNullOrWhiteSpace(request.Query) &&
        (string.IsNullOrWhiteSpace(request.Source) ||
         request.Source.Equals(Source, StringComparison.OrdinalIgnoreCase) ||
         request.Source.Equals(FootballSources.FootballManagerBlog, StringComparison.OrdinalIgnoreCase));

    public Task<IReadOnlyList<IncomingFmRecord>> ReadAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Query))
            return Task.FromResult<IReadOnlyList<IncomingFmRecord>>([]);

        var records = _clubs.All.Select(club => new IncomingFmRecord(
            FmEntityType.Club,
            club.Id.ShortId,
            club.Name)).ToList();
        return Task.FromResult<IReadOnlyList<IncomingFmRecord>>(records);
    }
}
