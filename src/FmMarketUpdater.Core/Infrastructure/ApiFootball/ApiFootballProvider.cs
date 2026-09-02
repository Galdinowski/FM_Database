using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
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
    private readonly HttpClient _http;
    private readonly IOptions<ApiFootballOptions> _options;
    private readonly ILogger<ApiFootballProvider> _logger;
    private readonly SemaphoreSlim _gate = new(3);

    public ApiFootballProvider(
        HttpClient http,
        IOptions<ApiFootballOptions> options,
        ILogger<ApiFootballProvider> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        GetAsync($"teams?search={Uri.EscapeDataString(name)}", ParseTeams, cancellationToken);

    public Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(int teamId, int season, CancellationToken cancellationToken) =>
        GetPagedPlayersAsync($"players?team={teamId}&season={season}", cancellationToken);

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        GetAsync($"players?search={Uri.EscapeDataString(name)}", ParseSquadPlayers, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(int teamId, CancellationToken cancellationToken) =>
        GetAsync($"transfers?team={teamId}", ParseTransfers, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(int playerId, CancellationToken cancellationToken) =>
        GetAsync($"transfers?player={playerId}", ParseTransfers, cancellationToken);

    private async Task<IReadOnlyList<T>> GetAsync<T>(
        string relative,
        Func<JsonElement, IReadOnlyList<T>> parse,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var response = await SendWithRetryAsync(relative, cancellationToken);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            ThrowIfApiError(document.RootElement, relative);
            if (!document.RootElement.TryGetProperty("response", out var payload))
                return Array.Empty<T>();
            return parse(payload);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<ExternalPlayer>> GetPagedPlayersAsync(string relative, CancellationToken cancellationToken)
    {
        var all = new List<ExternalPlayer>();
        var page = 1;
        while (true)
        {
            var path = relative.Contains('?', StringComparison.Ordinal)
                ? $"{relative}&page={page}"
                : $"{relative}?page={page}";
            var batch = await GetAsync(path, ParseSquadPlayers, cancellationToken);
            all.AddRange(batch);
            if (batch.Count < 20)
                break;
            page++;
            if (page > 20)
                break;
        }

        return all;
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(string relative, CancellationToken cancellationToken)
    {
        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            last?.Dispose();
            var request = new HttpRequestMessage(HttpMethod.Get, relative);
            if (!_http.DefaultRequestHeaders.Contains("x-apisports-key") &&
                !string.IsNullOrWhiteSpace(_options.Value.ApiKey))
            {
                request.Headers.Add("x-apisports-key", _options.Value.ApiKey);
            }

            last = await _http.SendAsync(request, cancellationToken);
            if (last.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                if (last.Headers.RetryAfter?.Delta is { } retryAfter)
                    delay = retryAfter;
                _logger.LogWarning("API-Football 429 on {Path}. Waiting {Delay}.", relative, delay);
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if ((int)last.StatusCode >= 500)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400 * (attempt + 1)), cancellationToken);
                continue;
            }

            last.EnsureSuccessStatusCode();
            return last;
        }

        last!.EnsureSuccessStatusCode();
        return last;
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.Value.ApiKey))
        {
            throw new InvalidOperationException(
                "API-Football key missing. Set ApiFootball:ApiKey or environment variable ApiFootball__ApiKey (BYOK).");
        }
    }

    private static void ThrowIfApiError(JsonElement root, string path)
    {
        if (!root.TryGetProperty("errors", out var errors))
            return;
        if (errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() == 0)
            return;
        if (errors.ValueKind == JsonValueKind.Object && !errors.EnumerateObject().Any())
            return;
        throw new InvalidOperationException($"API-Football rejected {path}: {errors}");
    }

    private static IReadOnlyList<ExternalClub> ParseTeams(JsonElement response)
    {
        var list = new List<ExternalClub>();
        foreach (var row in response.EnumerateArray())
        {
            if (!row.TryGetProperty("team", out var team))
                continue;
            var id = team.GetProperty("id").GetInt32();
            var name = team.GetProperty("name").GetString() ?? string.Empty;
            list.Add(new ExternalClub(id, name));
        }

        return list;
    }

    private static IReadOnlyList<ExternalPlayer> ParseSquadPlayers(JsonElement response)
    {
        var list = new List<ExternalPlayer>();
        foreach (var row in response.EnumerateArray())
        {
            if (!row.TryGetProperty("player", out var player))
                continue;
            list.Add(ReadPlayer(player, row));
        }

        return list;
    }

    private static ExternalPlayer ReadPlayer(JsonElement player, JsonElement row)
    {
        var id = player.GetProperty("id").GetInt32();
        var name = player.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";
        DateOnly? birth = null;
        if (player.TryGetProperty("birth", out var birthEl) &&
            birthEl.TryGetProperty("date", out var dateEl) &&
            DateOnly.TryParse(dateEl.GetString(), out var parsed))
        {
            birth = parsed;
        }

        string? nationality = player.TryGetProperty("nationality", out var nat) ? nat.GetString() : null;
        int? teamId = null;
        string? teamName = null;
        if (row.TryGetProperty("statistics", out var stats) && stats.ValueKind == JsonValueKind.Array)
        {
            foreach (var stat in stats.EnumerateArray())
            {
                if (!stat.TryGetProperty("team", out var team))
                    continue;
                teamId = team.TryGetProperty("id", out var tid) ? tid.GetInt32() : null;
                teamName = team.TryGetProperty("name", out var tn) ? tn.GetString() : null;
                break;
            }
        }

        return new ExternalPlayer(id, name, birth, nationality, teamId, teamName);
    }

    private static IReadOnlyList<ExternalTransfer> ParseTransfers(JsonElement response)
    {
        var list = new List<ExternalTransfer>();
        foreach (var row in response.EnumerateArray())
        {
            if (!row.TryGetProperty("player", out var player))
                continue;
            var playerId = player.GetProperty("id").GetInt32();
            var playerName = player.TryGetProperty("name", out var pn) ? pn.GetString() ?? "" : "";
            if (!row.TryGetProperty("transfers", out var transfers))
                continue;
            foreach (var move in transfers.EnumerateArray())
            {
                DateOnly? date = null;
                if (move.TryGetProperty("date", out var d) && DateOnly.TryParse(d.GetString(), out var parsed))
                    date = parsed;
                var type = move.TryGetProperty("type", out var t) ? t.GetString() : null;
                ExternalClub? from = null;
                ExternalClub? to = null;
                if (move.TryGetProperty("teams", out var teams))
                {
                    from = ReadTeam(teams, "out");
                    to = ReadTeam(teams, "in");
                }

                list.Add(new ExternalTransfer(playerId, playerName, date, type, from, to));
            }
        }

        return list;
    }

    private static ExternalClub? ReadTeam(JsonElement teams, string side)
    {
        if (!teams.TryGetProperty(side, out var team) || team.ValueKind != JsonValueKind.Object)
            return null;
        if (!team.TryGetProperty("id", out var idEl) || idEl.ValueKind == JsonValueKind.Null)
            return null;
        var id = idEl.GetInt32();
        var name = team.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        return new ExternalClub(id, name);
    }
}
