using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.ISports;

public sealed class ISportsOptions
{
    public const string SectionName = "ISports";
    public string BaseUrl { get; set; } = "https://api.isportsapi.com/";
    public string ApiKey { get; set; } = string.Empty;
    public int TransferLookbackDays { get; set; } = 30;
    public int TransferCacheMinutes { get; set; } = 6;
}

public sealed class ISportsProvider : IFootballDataProvider
{
    private readonly IOptions<ISportsOptions> _options;
    private readonly ResilientHttp _http;
    private readonly object _cacheLock = new();
    private IReadOnlyList<ExternalTransfer>? _transferCache;
    private DateTimeOffset _transferCacheExpiresAt;

    public ISportsProvider(
        HttpClient http,
        IOptions<ISportsOptions> options,
        ILogger<ISportsProvider> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _options = options;
        _http = new ResilientHttp(http, logger, DisplayName, 1, cache, cacheContext, policy, metrics);
    }

    public string Source => FootballSources.ISports;
    public string DisplayName => "iSports";
    public bool OfficialApi => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Value.ApiKey);
    public string FreeTierNote =>
        "Não há plano gratuito permanente. Só o trial de 15 dias (Live Data). /transfer: 1 chamada / 300s — a app cacheia o dump.";
    public IReadOnlyList<string> Endpoints { get; } =
    [
        "GET /sport/football/team/search?name=",
        "GET /sport/football/player/search?name=",
        "GET /sport/football/player?teamId=",
        "GET /sport/football/player?playerId=",
        "GET /sport/football/transfer?day="
    ];

    public string MissingConfigMessage =>
        "iSports key missing. Set ISports:ApiKey or environment variable ISports__ApiKey (BYOK, trial 15 dias).";

    public async Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken)
    {
        using var document = await GetEnvelopeAsync(
            $"sport/football/team/search?name={Uri.EscapeDataString(name)}",
            cancellationToken);
        return ParseTeams(document.RootElement);
    }

    public async Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken)
    {
        using var document = await GetEnvelopeAsync(
            $"sport/football/player?teamId={Uri.EscapeDataString(teamId)}",
            cancellationToken);
        return ParsePlayers(document.RootElement);
    }

    public async Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken)
    {
        using var document = await GetEnvelopeAsync(
            $"sport/football/player/search?name={Uri.EscapeDataString(name)}",
            cancellationToken);
        return ParsePlayers(document.RootElement);
    }

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken)
    {
        var dump = await GetTransferDumpAsync(cancellationToken);
        return dump.Where(x => SameId(x.From?.ExternalId, teamId) || SameId(x.To?.ExternalId, teamId)).ToList();
    }

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        var dump = await GetTransferDumpAsync(cancellationToken);
        return dump.Where(x => SameId(x.PlayerExternalId, playerId)).ToList();
    }

    private async Task<IReadOnlyList<ExternalTransfer>> GetTransferDumpAsync(CancellationToken cancellationToken)
    {
        lock (_cacheLock)
        {
            if (_transferCache is not null && DateTimeOffset.UtcNow < _transferCacheExpiresAt)
                return _transferCache;
        }

        var days = Math.Clamp(_options.Value.TransferLookbackDays, 1, 730);
        using var document = await GetEnvelopeAsync($"sport/football/transfer?day={days}", cancellationToken);
        var parsed = ParseTransfers(document.RootElement);
        var ttl = TimeSpan.FromMinutes(Math.Clamp(_options.Value.TransferCacheMinutes, 5, 60));
        lock (_cacheLock)
        {
            _transferCache = parsed;
            _transferCacheExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
        }

        return parsed;
    }

    private async Task<JsonDocument> GetEnvelopeAsync(string relative, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var separator = relative.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var path = $"{relative}{separator}api_key={Uri.EscapeDataString(_options.Value.ApiKey)}";
        var document = await _http.GetJsonAsync(path, cancellationToken);
        try
        {
            ThrowIfEnvelopeError(document.RootElement, path);
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException(MissingConfigMessage);
    }

    private static void ThrowIfEnvelopeError(JsonElement root, string path)
    {
        var code = FootballJson.GetString(root, "code");
        if (code is null or "0")
            return;
        var message = FootballJson.GetString(root, "message") ?? root.GetRawText();
        throw new InvalidOperationException($"iSports rejected {FootballJson.PathWithoutQuery(path)} (code {code}): {message}");
    }

    internal IReadOnlyList<ExternalClub> ParseTeams(JsonElement root)
    {
        var list = new List<ExternalClub>();
        foreach (var row in FootballJson.EnumerateArray(root, "data"))
        {
            var id = FootballJson.GetId(row, "teamId", "team_id");
            var name = FootballJson.GetString(row, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalClub(Source, id, name));
        }

        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParsePlayers(JsonElement root)
    {
        var list = new List<ExternalPlayer>();
        foreach (var row in FootballJson.EnumerateArray(root, "data"))
        {
            if (row.ValueKind != JsonValueKind.Object)
                continue;
            var id = FootballJson.GetId(row, "playerId", "player_id");
            var name = FootballJson.GetString(row, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalPlayer(
                Source,
                id,
                name,
                FootballJson.GetDate(row, "birthday"),
                FootballJson.GetString(row, "country"),
                FootballJson.GetId(row, "teamId", "team_id"),
                FootballJson.GetString(row, "teamName", "team")));
        }

        return list;
    }

    internal IReadOnlyList<ExternalTransfer> ParseTransfers(JsonElement root)
    {
        var list = new List<ExternalTransfer>();
        foreach (var row in FootballJson.EnumerateArray(root, "data"))
        {
            var playerId = FootballJson.GetId(row, "playerId", "player_id");
            if (playerId is null)
                continue;
            var playerName = FootballJson.GetString(row, "playerName", "name") ?? playerId;
            var fromId = FootballJson.GetId(row, "fromTeamId", "from_team_id");
            var toId = FootballJson.GetId(row, "toTeamId", "to_team_id");
            var fromName = FootballJson.GetString(row, "fromTeam", "from_team") ?? fromId;
            var toName = FootballJson.GetString(row, "toTeam", "to_team") ?? toId;
            list.Add(new ExternalTransfer(
                Source,
                playerId,
                playerName,
                FootballJson.FromUnixSeconds(row, "transferTime") ?? FootballJson.GetDate(row, "transferTime"),
                FootballJson.GetString(row, "type"),
                fromId is null ? null : new ExternalClub(Source, fromId, fromName ?? fromId),
                toId is null ? null : new ExternalClub(Source, toId, toName ?? toId)));
        }

        return list;
    }

    private static bool SameId(string? left, string right) =>
        !string.IsNullOrWhiteSpace(left) &&
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
}
