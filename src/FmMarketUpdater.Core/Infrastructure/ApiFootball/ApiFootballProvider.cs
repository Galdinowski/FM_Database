using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.ApiFootball;

public sealed class ApiFootballOptions
{
    public const string SectionName = "ApiFootball";
    public string BaseUrl { get; set; } = "https://v3.football.api-sports.io";
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class ApiFootballProvider : IFootballDataProvider
{
    private readonly IOptions<ApiFootballOptions> _options;
    private readonly ResilientHttp _http;

    public ApiFootballProvider(
        HttpClient http,
        IOptions<ApiFootballOptions> options,
        ILogger<ApiFootballProvider> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _options = options;
        _http = new ResilientHttp(http, logger, DisplayName, 3, cache, cacheContext, policy, metrics);
    }

    public string Source => FootballSources.ApiFootball;
    public string DisplayName => "API-Football";
    public bool OfficialApi => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Value.ApiKey);
    public bool SupportsLatestTransfers => false;
    public string FreeTierNote => "Plano gratuito: 100 pedidos/dia. Transfers só por teamId ou playerId — sem feed global atual.";
    public IReadOnlyList<string> Endpoints { get; } =
    [
        "GET /teams?search=",
        "GET /players?team=&season=&page=",
        "GET /players?search=",
        "GET /transfers?team=",
        "GET /transfers?player="
    ];

    public string MissingConfigMessage =>
        "API-Football key missing. Set ApiFootball:ApiKey or environment variable ApiFootball__ApiKey (BYOK).";

    public Task<ProviderLiveStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return Task.FromResult(ProviderLiveStatus.MissingKey("Falta a chave. O plano gratuito permite 100 pedidos por dia."));

        return ProviderLiveStatus.TryAsync(async ct =>
        {
            using var document = await _http.GetJsonAsync("status", ct);
            ThrowIfApiError(document.RootElement, "status");
        }, "A chave responde. Limite do plano gratuito: 100 pedidos por dia.", cancellationToken);
    }

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        GetAsync($"teams?search={Uri.EscapeDataString(name)}", ParseTeams, cancellationToken);

    public Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken) =>
        GetPagedPlayersAsync($"players?team={Uri.EscapeDataString(teamId)}&season={season ?? DateTime.UtcNow.Year}", cancellationToken);

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        GetAsync($"players?search={Uri.EscapeDataString(name)}", ParseSquadPlayers, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken) =>
        GetAsync($"transfers?team={Uri.EscapeDataString(teamId)}", ParseTransfers, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken) =>
        GetAsync($"transfers?player={Uri.EscapeDataString(playerId)}", ParseTransfers, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();
        throw new InvalidOperationException(
            "API-Football não tem feed global de transferências atuais. Indica teamId ou playerId, ou usa a fonte Bzzoiro.");
    }

    private async Task<IReadOnlyList<T>> GetAsync<T>(
        string relative,
        Func<JsonElement, IReadOnlyList<T>> parse,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var document = await _http.GetJsonAsync(relative, cancellationToken);
        ThrowIfApiError(document.RootElement, relative);
        if (!document.RootElement.TryGetProperty("response", out var payload))
            return [];
        return parse(payload);
    }

    private async Task<IReadOnlyList<ExternalPlayer>> GetPagedPlayersAsync(string relative, CancellationToken cancellationToken)
    {
        var all = new List<ExternalPlayer>();
        var page = 1;
        while (true)
        {
            var batch = await GetAsync($"{relative}&page={page}", ParseSquadPlayers, cancellationToken);
            all.AddRange(batch);
            if (batch.Count < 20 || page >= 20)
                break;
            page++;
        }

        return all;
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException(MissingConfigMessage);
    }

    private static void ThrowIfApiError(JsonElement root, string path)
    {
        if (!root.TryGetProperty("errors", out var errors))
            return;
        if (errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() == 0)
            return;
        if (errors.ValueKind == JsonValueKind.Object && !errors.EnumerateObject().Any())
            return;
        throw new InvalidOperationException($"API-Football rejected {FootballJson.PathWithoutQuery(path)}: {errors}");
    }

    internal IReadOnlyList<ExternalClub> ParseTeams(JsonElement response)
    {
        var list = new List<ExternalClub>();
        foreach (var row in response.EnumerateArray())
        {
            if (!FootballJson.TryGet(row, "team", out var team))
                continue;
            var id = FootballJson.GetId(team, "id");
            var name = FootballJson.GetString(team, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalClub(Source, id, name));
        }

        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParseSquadPlayers(JsonElement response)
    {
        var list = new List<ExternalPlayer>();
        foreach (var row in response.EnumerateArray())
        {
            if (!FootballJson.TryGet(row, "player", out var player))
                continue;
            list.Add(ReadPlayer(player, row));
        }

        return list;
    }

    private ExternalPlayer ReadPlayer(JsonElement player, JsonElement row)
    {
        var id = FootballJson.GetId(player, "id") ?? "";
        var name = FootballJson.GetString(player, "name") ?? "";
        DateOnly? birth = null;
        if (FootballJson.TryGet(player, "birth", out var birthEl))
            birth = FootballJson.GetDate(birthEl, "date");
        var nationality = FootballJson.GetString(player, "nationality");
        string? teamId = null;
        string? teamName = null;
        if (FootballJson.TryGet(row, "statistics", out var stats) && stats.ValueKind == JsonValueKind.Array)
        {
            foreach (var stat in stats.EnumerateArray())
            {
                if (!FootballJson.TryGet(stat, "team", out var team))
                    continue;
                teamId = FootballJson.GetId(team, "id");
                teamName = FootballJson.GetString(team, "name");
                break;
            }
        }

        return new ExternalPlayer(Source, id, name, birth, nationality, teamId, teamName);
    }

    internal IReadOnlyList<ExternalTransfer> ParseTransfers(JsonElement response)
    {
        var list = new List<ExternalTransfer>();
        foreach (var row in response.EnumerateArray())
        {
            if (!FootballJson.TryGet(row, "player", out var player))
                continue;
            var playerId = FootballJson.GetId(player, "id") ?? "";
            var playerName = FootballJson.GetString(player, "name") ?? "";
            foreach (var move in FootballJson.EnumerateArray(row, "transfers"))
            {
                var date = FootballJson.GetDate(move, "date");
                var type = FootballJson.GetString(move, "type");
                ExternalClub? from = null;
                ExternalClub? to = null;
                if (FootballJson.TryGet(move, "teams", out var teams))
                {
                    from = ReadTeam(teams, "out");
                    to = ReadTeam(teams, "in");
                }

                list.Add(new ExternalTransfer(Source, playerId, playerName, date, type, from, to));
            }
        }

        return list;
    }

    private ExternalClub? ReadTeam(JsonElement teams, string side)
    {
        if (!FootballJson.TryGet(teams, side, out var team))
            return null;
        var id = FootballJson.GetId(team, "id");
        var name = FootballJson.GetString(team, "name");
        if (id is null || name is null)
            return null;
        return new ExternalClub(Source, id, name);
    }
}
