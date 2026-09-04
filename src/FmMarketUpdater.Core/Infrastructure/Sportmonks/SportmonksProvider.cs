using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.Sportmonks;

public sealed class SportmonksOptions
{
    public const string SectionName = "Sportmonks";
    public string BaseUrl { get; set; } = "https://api.sportmonks.com/v3/";
    public string ApiToken { get; set; } = string.Empty;
    public int MaxTransferPages { get; set; } = 4;
}

public sealed class SportmonksProvider : IFootballDataProvider
{
    private readonly IOptions<SportmonksOptions> _options;
    private readonly ResilientHttp _http;

    public SportmonksProvider(
        HttpClient http,
        IOptions<SportmonksOptions> options,
        ILogger<SportmonksProvider> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _options = options;
        _http = new ResilientHttp(http, logger, DisplayName, 2, cache, cacheContext, policy, metrics);
    }

    public string Source => FootballSources.Sportmonks;
    public string DisplayName => "Sportmonks";
    public bool OfficialApi => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Value.ApiToken);
    public string FreeTierNote =>
        "Plano Free forever: só Superliga Dinamarquesa e Scottish Premiership. Sem rumores, odds ou histórico extra.";
    public IReadOnlyList<string> Endpoints { get; } =
    [
        "GET /football/teams/search/{name}",
        "GET /football/players/search/{name}",
        "GET /football/teams/{id}?include=players.player.nationality",
        "GET /football/transfers?include=player;fromTeam;toTeam",
        "GET /football/players/{id}?include=transfers.fromTeam;transfers.toTeam"
    ];

    public string MissingConfigMessage =>
        "Sportmonks token missing. Set Sportmonks:ApiToken or environment variable Sportmonks__ApiToken (BYOK, plano Free).";

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        GetListAsync($"football/teams/search/{Uri.EscapeDataString(name)}", ParseTeams, cancellationToken);

    public async Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var path = WithToken($"football/teams/{Uri.EscapeDataString(teamId)}?include=players.player.nationality");
        using var document = await _http.GetJsonAsync(path, cancellationToken);
        ThrowIfApiError(document.RootElement, path);
        return ParseTeamPlayers(document.RootElement);
    }

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        GetListAsync($"football/players/search/{Uri.EscapeDataString(name)}", ParsePlayers, cancellationToken);

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var wanted = teamId.Trim();
        var all = new List<ExternalTransfer>();
        var page = 1;
        var maxPages = Math.Clamp(_options.Value.MaxTransferPages, 1, 8);
        while (page <= maxPages)
        {
            var path = WithToken(
                $"football/transfers?include=player;fromTeam;toTeam&order=desc&per_page=50&page={page}");
            using var document = await _http.GetJsonAsync(path, cancellationToken);
            ThrowIfApiError(document.RootElement, path);
            var batch = ParseTransfers(document.RootElement, playerNameFallback: null);
            foreach (var transfer in batch)
            {
                if (SameId(transfer.From?.ExternalId, wanted) || SameId(transfer.To?.ExternalId, wanted))
                    all.Add(transfer);
            }

            if (!HasMore(document.RootElement))
                break;
            page++;
        }

        return all;
    }

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var path = WithToken(
            $"football/players/{Uri.EscapeDataString(playerId)}?include=transfers.fromTeam;transfers.toTeam");
        using var document = await _http.GetJsonAsync(path, cancellationToken);
        ThrowIfApiError(document.RootElement, path);
        if (!FootballJson.TryGet(document.RootElement, "data", out var data))
            return [];
        var playerName = FootballJson.GetString(data, "display_name", "name", "common_name") ?? "";
        var playerExternalId = FootballJson.GetId(data, "id") ?? playerId;
        if (!FootballJson.TryGet(data, out var transfers, "transfers"))
            return [];
        return ParseTransferArray(transfers, playerExternalId, playerName);
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(
        string relativeWithoutToken,
        Func<JsonElement, IReadOnlyList<T>> parse,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var path = WithToken(relativeWithoutToken);
        using var document = await _http.GetJsonAsync(path, cancellationToken);
        ThrowIfApiError(document.RootElement, path);
        if (!FootballJson.TryGet(document.RootElement, "data", out var data))
            return [];
        return parse(data);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException(MissingConfigMessage);
    }

    private string WithToken(string relative)
    {
        var separator = relative.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{relative}{separator}api_token={Uri.EscapeDataString(_options.Value.ApiToken)}";
    }

    private static void ThrowIfApiError(JsonElement root, string path)
    {
        var message = FootballJson.GetString(root, "message");
        if (string.IsNullOrWhiteSpace(message))
            return;
        if (message.Equals("success", StringComparison.OrdinalIgnoreCase) ||
            message.Equals("OK", StringComparison.OrdinalIgnoreCase))
            return;
        if (FootballJson.TryGet(root, "data", out _))
            return;
        throw new InvalidOperationException($"Sportmonks rejected {FootballJson.PathWithoutQuery(path)}: {message}");
    }

    private static bool HasMore(JsonElement root)
    {
        if (!FootballJson.TryGet(root, out var pagination, "pagination"))
            return false;
        if (FootballJson.TryGet(pagination, "has_more", out var hasMore) ||
            FootballJson.TryGet(pagination, "hasMore", out hasMore))
        {
            return hasMore.ValueKind == JsonValueKind.True ||
                   string.Equals(hasMore.GetRawText(), "true", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    internal IReadOnlyList<ExternalClub> ParseTeams(JsonElement data)
    {
        var list = new List<ExternalClub>();
        foreach (var row in EnumerateRows(data))
        {
            var id = FootballJson.GetId(row, "id");
            var name = FootballJson.GetString(row, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalClub(Source, id, name));
        }

        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParsePlayers(JsonElement data)
    {
        var list = new List<ExternalPlayer>();
        foreach (var row in EnumerateRows(data))
            list.Add(ReadPlayer(row, null, null));
        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParseTeamPlayers(JsonElement root)
    {
        if (!FootballJson.TryGet(root, "data", out var team))
            return [];
        var teamId = FootballJson.GetId(team, "id");
        var teamName = FootballJson.GetString(team, "name");
        var list = new List<ExternalPlayer>();
        foreach (var row in FootballJson.EnumerateArray(team, "players"))
        {
            var playerEl = FootballJson.TryGet(row, "player", out var nested) ? nested : row;
            list.Add(ReadPlayer(playerEl, teamId, teamName));
        }

        return list;
    }

    internal IReadOnlyList<ExternalTransfer> ParseTransfers(JsonElement root, string? playerNameFallback)
    {
        if (!FootballJson.TryGet(root, "data", out var data))
            return [];
        return ParseTransferArray(data, null, playerNameFallback);
    }

    internal IReadOnlyList<ExternalTransfer> ParseTransferArray(
        JsonElement data,
        string? playerIdFallback,
        string? playerNameFallback)
    {
        var list = new List<ExternalTransfer>();
        foreach (var row in EnumerateRows(data))
        {
            if (FootballJson.TryGet(row, "completed", out var completed) &&
                completed.ValueKind == JsonValueKind.False)
                continue;

            string? playerId = playerIdFallback;
            string? playerName = playerNameFallback;
            if (FootballJson.TryGet(row, out var player, "player"))
            {
                playerId = FootballJson.GetId(player, "id") ?? playerId;
                playerName = FootballJson.GetString(player, "display_name", "name", "common_name") ?? playerName;
            }

            playerId ??= FootballJson.GetId(row, "player_id");
            playerName ??= "";
            if (playerId is null)
                continue;

            var date = FootballJson.GetDate(row, "date", "completed_at");
            var type = FootballJson.GetString(row, "type_id", "type");
            var from = ReadRelatedTeam(row, "fromTeam", "fromteam", "from_team", "from_team_id");
            var to = ReadRelatedTeam(row, "toTeam", "toteam", "to_team", "to_team_id");
            list.Add(new ExternalTransfer(Source, playerId, playerName, date, type, from, to));
        }

        return list;
    }

    private ExternalPlayer ReadPlayer(JsonElement player, string? teamId, string? teamName)
    {
        var id = FootballJson.GetId(player, "id") ?? "";
        var name = FootballJson.GetString(player, "display_name", "name", "common_name") ?? "";
        var birth = FootballJson.GetDate(player, "date_of_birth");
        string? nationality = null;
        if (FootballJson.TryGet(player, out var nation, "nationality"))
            nationality = FootballJson.GetString(nation, "name");
        return new ExternalPlayer(Source, id, name, birth, nationality, teamId, teamName);
    }

    private ExternalClub? ReadRelatedTeam(JsonElement row, string includeName, string includeAlt, string includeSnake, string idField)
    {
        if (FootballJson.TryGet(row, out var team, includeName, includeAlt, includeSnake))
        {
            var id = FootballJson.GetId(team, "id");
            var name = FootballJson.GetString(team, "name");
            if (id is not null && name is not null)
                return new ExternalClub(Source, id, name);
        }

        var fallbackId = FootballJson.GetId(row, idField);
        return fallbackId is null ? null : new ExternalClub(Source, fallbackId, fallbackId);
    }

    private static IEnumerable<JsonElement> EnumerateRows(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in data.EnumerateArray())
                yield return row;
            yield break;
        }

        if (data.ValueKind == JsonValueKind.Object)
            yield return data;
    }

    private static bool SameId(string? left, string right) =>
        !string.IsNullOrWhiteSpace(left) &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
