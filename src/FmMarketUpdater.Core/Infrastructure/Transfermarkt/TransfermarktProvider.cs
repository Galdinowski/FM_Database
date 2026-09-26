using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.Transfermarkt;

public sealed class TransfermarktOptions
{
    public const string SectionName = "Transfermarkt";
    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "https://transfermarkt-api.fly.dev";
    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>
/// Cliente do contrato REST público do transfermarkt-api (felipeall), plano gratuito / self-host.
/// Não raspa transfermarkt.com. Sem este wrapper a fonte pode ser desligada.
/// </summary>
public sealed class TransfermarktProvider : IFootballDataProvider
{
    private readonly IOptions<TransfermarktOptions> _options;
    private readonly ResilientHttp _http;

    public TransfermarktProvider(
        HttpClient http,
        IOptions<TransfermarktOptions> options,
        ILogger<TransfermarktProvider> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _options = options;
        _http = new ResilientHttp(http, logger, DisplayName, 1, cache, cacheContext, policy, metrics);
    }

    public string Source => FootballSources.Transfermarkt;
    public string DisplayName => "Transfermarkt";
    public bool OfficialApi => false;
    public bool IsConfigured =>
        _options.Value.Enabled && !string.IsNullOrWhiteSpace(_options.Value.BaseUrl);
    public bool SupportsLatestTransfers => false;
    public string FreeTierNote =>
        "Não existe API oficial. Usa o REST gratuito do transfermarkt-api (self-host ou demo). Sem feed global; só teamId/playerId. Desliga com Transfermarkt:Enabled=false.";
    public IReadOnlyList<string> Endpoints { get; } =
    [
        "GET /clubs/search/{name}",
        "GET /clubs/{id}/players",
        "GET /clubs/{id}/profile",
        "GET /players/search/{name}",
        "GET /players/{id}/transfers"
    ];

    public string MissingConfigMessage =>
        "Transfermarkt está desligado. Não há API oficial. Para o wrapper gratuito, define Transfermarkt:Enabled=true e Transfermarkt:BaseUrl (self-host ou https://transfermarkt-api.fly.dev).";

    public async Task<ProviderLiveStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return ProviderLiveStatus.MissingKey(
                "Desligada. Não usa chave: liga com Transfermarkt__Enabled=true. A instância pública é grátis e só de teste. Quando a coleta falha, o wrapper responde 500 porque transfermarkt.com bloqueia o scraping.");
        }

        try
        {
            using var document = await _http.GetJsonAsync("clubs/search/Arsenal", cancellationToken);
            return ProviderLiveStatus.Working("A coleta respondeu. Sem plano pago: a instância pública é grátis e limitada.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex.Message.Contains("500", StringComparison.Ordinal))
        {
            return ProviderLiveStatus.Failed(
                "Respondeu 500. O serviço está no ar, mas a coleta falhou: este wrapper raspa transfermarkt.com e o site bloqueia o pedido. Não é chave nem cota de um plano pago.");
        }
        catch (Exception ex)
        {
            var message = ex.Message.ReplaceLineEndings(" ").Trim();
            if (message.Length > 280)
                message = message[..280];
            return ProviderLiveStatus.Failed(message);
        }
    }

    public async Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var document = await _http.GetJsonAsync(
            $"clubs/search/{Uri.EscapeDataString(name)}",
            cancellationToken);
        return ParseClubs(document.RootElement);
    }

    public async Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var path = $"clubs/{Uri.EscapeDataString(teamId)}/players";
        if (season is int year)
            path += $"?season_id={year}";
        using var document = await _http.GetJsonAsync(path, cancellationToken);
        return ParseClubPlayers(document.RootElement, teamId);
    }

    public async Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var document = await _http.GetJsonAsync(
            $"players/search/{Uri.EscapeDataString(name)}",
            cancellationToken);
        return ParsePlayers(document.RootElement);
    }

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var document = await _http.GetJsonAsync(
            $"clubs/{Uri.EscapeDataString(teamId)}/profile",
            cancellationToken);
        return ParseClubMoves(document.RootElement, teamId);
    }

    public async Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var document = await _http.GetJsonAsync(
            $"players/{Uri.EscapeDataString(playerId)}/transfers",
            cancellationToken);
        var playerName = FootballJson.GetString(document.RootElement, "name") ?? playerId;
        return ParsePlayerTransfers(document.RootElement, playerId, playerName);
    }

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();
        throw new InvalidOperationException(
            "O wrapper Transfermarkt não tem feed global de transferências atuais. Indica teamId ou playerId, ou usa a fonte Bzzoiro.");
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException(MissingConfigMessage);
    }

    internal IReadOnlyList<ExternalClub> ParseClubs(JsonElement root)
    {
        var list = new List<ExternalClub>();
        foreach (var row in Results(root))
        {
            var id = FootballJson.GetId(row, "id");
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
        foreach (var row in Results(root))
            list.Add(ReadPlayer(row, null, null));
        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParseClubPlayers(JsonElement root, string teamId)
    {
        var teamName = FootballJson.GetString(root, "name");
        var list = new List<ExternalPlayer>();
        foreach (var row in FootballJson.EnumerateArray(root, "players"))
            list.Add(ReadPlayer(row, teamId, teamName));
        return list;
    }

    internal IReadOnlyList<ExternalTransfer> ParsePlayerTransfers(JsonElement root, string playerId, string playerName)
    {
        var name = FootballJson.GetString(root, "name") ?? playerName;
        var list = new List<ExternalTransfer>();
        foreach (var row in FootballJson.EnumerateArray(root, "transfers"))
        {
            if (FootballJson.TryGet(row, "upcoming", out var upcoming) && upcoming.ValueKind == JsonValueKind.True)
                continue;
            var from = ReadClubRef(row, "clubFrom", "from");
            var to = ReadClubRef(row, "clubTo", "to");
            list.Add(new ExternalTransfer(
                Source,
                FootballJson.GetId(root, "id") ?? playerId,
                name,
                FootballJson.GetDate(row, "date"),
                FootballJson.GetString(row, "fee", "type"),
                from,
                to));
        }

        return list;
    }

    internal IReadOnlyList<ExternalTransfer> ParseClubMoves(JsonElement root, string teamId)
    {
        var list = new List<ExternalTransfer>();
        var teamName = FootballJson.GetString(root, "name") ?? teamId;
        var here = new ExternalClub(Source, teamId, teamName);
        foreach (var row in FootballJson.EnumerateArray(root, "transfers", "arrivals", "incoming", "in"))
        {
            var player = ReadMovePlayer(row);
            if (player is null)
                continue;
            list.Add(new ExternalTransfer(
                Source,
                player.Value.Id,
                player.Value.Name,
                FootballJson.GetDate(row, "date"),
                FootballJson.GetString(row, "fee", "type"),
                ReadClubRef(row, "clubFrom", "from", "left"),
                here));
        }

        foreach (var row in FootballJson.EnumerateArray(root, "departures", "outgoing", "out"))
        {
            var player = ReadMovePlayer(row);
            if (player is null)
                continue;
            list.Add(new ExternalTransfer(
                Source,
                player.Value.Id,
                player.Value.Name,
                FootballJson.GetDate(row, "date"),
                FootballJson.GetString(row, "fee", "type"),
                here,
                ReadClubRef(row, "clubTo", "to", "joined")));
        }

        return list;
    }

    private ExternalPlayer ReadPlayer(JsonElement row, string? teamId, string? teamName)
    {
        var id = FootballJson.GetId(row, "id") ?? "";
        var name = FootballJson.GetString(row, "name") ?? "";
        string? clubId = teamId;
        string? clubName = teamName;
        if (FootballJson.TryGet(row, out var club, "club"))
        {
            clubId ??= FootballJson.GetId(club, "id");
            clubName ??= FootballJson.GetString(club, "name");
        }

        string? nationality = FootballJson.GetString(row, "nationality");
        if (nationality is null && FootballJson.TryGet(row, "nationality", out var natEl) &&
            natEl.ValueKind == JsonValueKind.Array && natEl.GetArrayLength() > 0)
        {
            nationality = natEl[0].ValueKind == JsonValueKind.String
                ? natEl[0].GetString()
                : FootballJson.GetString(natEl[0], "name");
        }

        return new ExternalPlayer(
            Source,
            id,
            name,
            FootballJson.GetDate(row, "dateOfBirth", "date_of_birth"),
            nationality,
            clubId,
            clubName);
    }

    private ExternalClub? ReadClubRef(JsonElement row, params string[] names)
    {
        if (!FootballJson.TryGet(row, out var club, names))
            return null;
        if (club.ValueKind == JsonValueKind.String)
        {
            var name = club.GetString();
            return string.IsNullOrWhiteSpace(name) ? null : new ExternalClub(Source, name, name);
        }

        var id = FootballJson.GetId(club, "id");
        var clubName = FootballJson.GetString(club, "name");
        if (id is null || clubName is null)
            return null;
        return new ExternalClub(Source, id, clubName);
    }

    private static (string Id, string Name)? ReadMovePlayer(JsonElement row)
    {
        if (FootballJson.TryGet(row, out var player, "player"))
        {
            var id = FootballJson.GetId(player, "id");
            var name = FootballJson.GetString(player, "name");
            if (id is not null && name is not null)
                return (id, name);
        }

        var flatId = FootballJson.GetId(row, "id", "playerId");
        var flatName = FootballJson.GetString(row, "name", "playerName");
        if (flatId is null || flatName is null)
            return null;
        return (flatId, flatName);
    }

    private static IEnumerable<JsonElement> Results(JsonElement root)
    {
        foreach (var row in FootballJson.EnumerateArray(root, "results"))
            yield return row;
    }
}
