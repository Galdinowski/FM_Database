using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Infrastructure.Bzzoiro;

public sealed class BzzoiroOptions
{
    public const string SectionName = "Bzzoiro";
    public string BaseUrl { get; set; } = "https://sports.bzzoiro.com/api/v2/";
    public string ApiToken { get; set; } = string.Empty;
    public int TransferLookbackDays { get; set; } = 30;
    public int MaxTransferPages { get; set; } = 600;
    public int TransferPageSize { get; set; } = 200;
    public int TransferFetchConcurrency { get; set; } = 8;
}

public static class BzzoiroQuota
{
    public static int PagesFor(int total, int listedOnPage)
    {
        if (total <= 0)
            return 1;
        if (listedOnPage <= 0)
            return 1;
        return (int)Math.Ceiling(total / (double)listedOnPage);
    }

    public static bool WouldExceed(int pagesNeeded, int remainingAfterFirstRequest) =>
        Math.Max(0, pagesNeeded - 1) > remainingAfterFirstRequest;

    public static string Describe(string? rawType, string? feeText)
    {
        if (rawType is "1")
            return "Empréstimo";
        if (rawType is "3")
        {
            if (feeText is "Free" or "free" or "0")
                return "Transferência sem custo";
            if (!string.IsNullOrWhiteSpace(feeText) && feeText is not "-" and not "Unknown")
                return "Venda";
            return "Transferência";
        }

        if ((string.IsNullOrWhiteSpace(rawType) || rawType is "free") && feeText is "0" or "Free" or "free")
            return "Transferência sem custo";
        if (string.IsNullOrWhiteSpace(rawType) || rawType is "2" or "7")
            return "Movimento não classificado";
        return rawType;
    }
}

public sealed class BzzoiroProvider : IFootballDataProvider, IPlayerProfileSource, IBzzoiroWindowFeed
{
    private readonly IOptions<BzzoiroOptions> _options;
    private readonly ResilientHttp _http;
    private readonly ITransferFetchNotice? _notice;

    public BzzoiroProvider(
        HttpClient http,
        IOptions<BzzoiroOptions> options,
        ILogger<BzzoiroProvider> logger,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null,
        ITransferFetchNotice? notice = null)
    {
        _options = options;
        _notice = notice;
        var concurrency = Math.Clamp(options.Value.TransferFetchConcurrency, 1, 16);
        _http = new ResilientHttp(http, logger, DisplayName, concurrency, cache, cacheContext, policy, metrics);
    }

    public string Source => FootballSources.Bzzoiro;
    public string DisplayName => "Bzzoiro";
    public bool OfficialApi => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Value.ApiToken);
    public bool SupportsLatestTransfers => true;
    public bool SupportsLeagueFilter => true;
    public bool SupportsTransferWindow => true;
    public int TransferLookbackDays => Math.Clamp(_options.Value.TransferLookbackDays, 1, TransferDateWindow.MaxSpanDays);
    public string FreeTierNote =>
        "Football API gratuita: 30+ ligas (Premier League, La Liga, Serie A, Bundesliga, Ligue 1, Brasileirão, MLS…). 7.500 req/dia. O add-on pago é para outros desportos, não para estas ligas.";
    public IReadOnlyList<string> Endpoints { get; } =
    [
        "GET /teams/?name=",
        "GET /players/?name=",
        "GET /players/{id}/",
        "GET /leagues/?name=",
        "GET /teams/{id}/squad/",
        "GET /transfers/?date_from=&date_to=",
        "GET /transfers/?team_id=",
        "GET /transfers/?league_id=",
        "GET /transfers/?player_id="
    ];

    public string MissingConfigMessage =>
        "Bzzoiro token missing. Set Bzzoiro:ApiToken or environment variable Bzzoiro__ApiToken (BYOK, plano gratuito).";

    public Task<ProviderLiveStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return Task.FromResult(ProviderLiveStatus.MissingKey("Falta o token. O plano gratuito cobre o futebol, até 7.500 pedidos por dia."));

        return ProviderLiveStatus.TryAsync(
            async ct => { using var document = await GetDocumentAsync("leagues/?limit=1", ct); },
            "O token responde. Limite do plano gratuito: 7.500 pedidos por dia.",
            cancellationToken);
    }

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        GetListAsync($"teams/?name={Uri.EscapeDataString(name)}&limit=50", ParseTeams, cancellationToken);

    public async Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken)
    {
        using var document = await GetDocumentAsync($"teams/{Uri.EscapeDataString(teamId)}/squad/", cancellationToken);
        var teamName = FootballJson.GetString(document.RootElement, "name");
        return ParsePlayers(document.RootElement, teamId, teamName);
    }

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        GetListAsync($"players/?name={Uri.EscapeDataString(name)}&limit=50", root => ParsePlayers(root, null, null), cancellationToken);

    public async Task<ExternalPlayer?> TryGetPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        using var document = await GetDocumentAsync($"players/{Uri.EscapeDataString(playerId)}/", cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object &&
            (root.TryGetProperty("id", out _) || root.TryGetProperty("name", out _)))
        {
            var direct = ReadPlayer(root, root, null, null);
            if (direct is not null)
                return direct;
        }

        return ParsePlayers(root, null, null).FirstOrDefault();
    }

    public Task<IReadOnlyList<ExternalLeague>> SearchLeaguesAsync(string name, CancellationToken cancellationToken) =>
        GetListAsync($"leagues/?name={Uri.EscapeDataString(name)}&limit=50", ParseLeagues, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken) =>
        GetTransferPagesAsync($"team_id={Uri.EscapeDataString(teamId)}", cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken) =>
        GetTransferPagesAsync($"player_id={Uri.EscapeDataString(playerId)}", cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken) =>
        GetTransferPagesAsync(null, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(
        DateOnly dateFrom,
        DateOnly dateTo,
        CancellationToken cancellationToken) =>
        GetTransferPagesAsync(null, cancellationToken, dateFrom, dateTo);

    public Task<IReadOnlyList<ExternalTransfer>> SearchTransfersAsync(TransferFeedFilter filter, CancellationToken cancellationToken)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(filter.TeamId))
            parts.Add($"team_id={Uri.EscapeDataString(filter.TeamId)}");
        if (!string.IsNullOrWhiteSpace(filter.LeagueId))
            parts.Add($"league_id={Uri.EscapeDataString(filter.LeagueId)}");
        if (!string.IsNullOrWhiteSpace(filter.PlayerId))
            parts.Add($"player_id={Uri.EscapeDataString(filter.PlayerId)}");
        return GetTransferPagesAsync(parts.Count == 0 ? null : string.Join('&', parts), cancellationToken);
    }

    public async Task<BzzoiroWindowPage> ReadPageAsync(DateOnly from, DateOnly to, int offset, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var pageSize = Math.Clamp(_options.Value.TransferPageSize, 1, 200);
        var path =
            $"transfers/?date_from={from:yyyy-MM-dd}&date_to={to:yyyy-MM-dd}&ordering=-date&limit={pageSize}&offset={offset}";
        try
        {
            var (document, remaining) = await _http.GetLiveJsonAsync(path, cancellationToken);
            using (document)
            {
                var total = FootballJson.GetInt(document.RootElement, "count");
                var listed = CountListed(document.RootElement);
                var items = new List<ExternalTransfer>();
                foreach (var transfer in ParseTransfers(document.RootElement))
                {
                    if (transfer.Date is { } date && (date < from || date > to))
                        continue;
                    items.Add(transfer);
                }

                var consumed = offset + listed;
                var next = FootballJson.GetString(document.RootElement, "next");
                var complete = listed == 0
                    || (total is int done && consumed >= done)
                    || string.IsNullOrWhiteSpace(next);
                return new BzzoiroWindowPage(items, consumed, complete, null, total, remaining);
            }
        }
        catch (DailyQuotaException ex)
        {
            return new BzzoiroWindowPage([], offset, false, ex.Message);
        }
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(
        string relative,
        Func<JsonElement, IReadOnlyList<T>> parse,
        CancellationToken cancellationToken)
    {
        using var document = await GetDocumentAsync(relative, cancellationToken);
        return parse(document.RootElement);
    }

    private async Task<IReadOnlyList<ExternalTransfer>> GetTransferPagesAsync(
        string? extraQuery,
        CancellationToken cancellationToken,
        DateOnly? dateFrom = null,
        DateOnly? dateTo = null)
    {
        EnsureConfigured();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (from, to) = TransferDateWindow.Resolve(
            dateFrom, dateTo, _options.Value.TransferLookbackDays, today);
        var pageSize = Math.Clamp(_options.Value.TransferPageSize, 1, 200);
        var relative =
            $"transfers/?date_from={from:yyyy-MM-dd}&date_to={to:yyyy-MM-dd}&ordering=-date";
        if (!string.IsNullOrWhiteSpace(extraQuery))
            relative += $"&{extraQuery}";

        var pageBudget = Math.Clamp(_options.Value.MaxTransferPages, 1, 600);
        TransferSlice first;
        try
        {
            first = await ReadTransferSliceAsync(relative, pageSize, 0, from, to, cancellationToken);
        }
        catch (DailyQuotaException ex)
        {
            Note(ex.Message);
            return [];
        }

        var all = new List<ExternalTransfer>(first.Items);
        var total = first.Total;
        var stoppedEarly = false;
        if (SliceEnds(first, total))
            return await FinishTransfersAsync(all, total, stoppedEarly, cancellationToken);

        if (total is int expected && first.Remaining is int left && first.Listed > 0)
        {
            var pagesNeeded = BzzoiroQuota.PagesFor(expected, first.Listed);
            if (BzzoiroQuota.WouldExceed(pagesNeeded, left))
            {
                pageBudget = Math.Min(pageBudget, 1 + Math.Max(0, left));
                stoppedEarly = true;
                Note($"A cota gratuita da Bzzoiro só chega para {pageBudget} de {pagesNeeded} páginas. A atualização parou na última página que deu certo.");
            }
        }

        if (total is int known && first.Listed > 0)
        {
            var offsets = new List<int>();
            var cursor = first.Listed;
            for (var page = 1; page < pageBudget && cursor < known; page++)
            {
                offsets.Add(cursor);
                cursor += first.Listed;
            }

            if (offsets.Count > 0)
            {
                var loaded = await Task.WhenAll(offsets.Select(pageOffset =>
                    ReadSliceOrQuotaAsync(relative, pageSize, pageOffset, from, to, cancellationToken)));
                foreach (var load in loaded)
                {
                    if (load.Error is DailyQuotaException quota)
                    {
                        stoppedEarly = true;
                        Note(quota.Message);
                        break;
                    }

                    if (load.Error is not null)
                        throw load.Error;

                    all.AddRange(load.Slice.Items);
                    if (SliceEnds(load.Slice, total))
                        break;
                }
            }
        }
        else
        {
            var offset = first.Listed;
            for (var page = 1; page < pageBudget; page++)
            {
                TransferSlice slice;
                try
                {
                    slice = await ReadTransferSliceAsync(relative, pageSize, offset, from, to, cancellationToken);
                }
                catch (DailyQuotaException ex)
                {
                    stoppedEarly = true;
                    Note(ex.Message);
                    break;
                }

                all.AddRange(slice.Items);
                if (SliceEnds(slice, slice.Total ?? total))
                    break;
                offset += slice.Listed;
            }
        }

        return await FinishTransfersAsync(all, total, stoppedEarly, cancellationToken);
    }

    private async Task<TransferSlice> ReadTransferSliceAsync(
        string relative,
        int pageSize,
        int offset,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var separator = relative.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var path = $"{relative}{separator}limit={pageSize}&offset={offset}";
        var (document, remaining) = await _http.GetLiveJsonAsync(path, cancellationToken);
        using (document)
        {
            var count = FootballJson.GetInt(document.RootElement, "count");
            var listed = CountListed(document.RootElement);
            var items = new List<ExternalTransfer>();
            foreach (var transfer in ParseTransfers(document.RootElement))
            {
                if (transfer.Date is { } date && (date < from || date > to))
                    continue;
                items.Add(transfer);
            }

            var hasNext = !string.IsNullOrWhiteSpace(FootballJson.GetString(document.RootElement, "next"));
            return new TransferSlice(offset, items, listed, count, remaining, hasNext);
        }
    }

    private async Task<(TransferSlice Slice, Exception? Error)> ReadSliceOrQuotaAsync(
        string relative,
        int pageSize,
        int offset,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        try
        {
            return (await ReadTransferSliceAsync(relative, pageSize, offset, from, to, cancellationToken), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (new TransferSlice(offset, [], 0, null, null, false), ex);
        }
    }

    private static bool SliceEnds(TransferSlice slice, int? total)
    {
        if (slice.Listed == 0)
            return true;
        if (total is int done && slice.Offset + slice.Listed >= done)
            return true;
        return !slice.HasNext;
    }

    private Task<IReadOnlyList<ExternalTransfer>> FinishTransfersAsync(
        List<ExternalTransfer> all,
        int? total,
        bool stoppedEarly,
        CancellationToken cancellationToken)
    {
        if (stoppedEarly || total is > 200)
            return Task.FromResult<IReadOnlyList<ExternalTransfer>>(all);
        return StampLeaguesAsync(all, cancellationToken);
    }

    private readonly record struct TransferSlice(
        int Offset,
        IReadOnlyList<ExternalTransfer> Items,
        int Listed,
        int? Total,
        int? Remaining,
        bool HasNext);

    private void Note(string warning)
    {
        if (_notice is not null)
            _notice.Warning = warning;
    }

    private async Task<IReadOnlyList<ExternalTransfer>> StampLeaguesAsync(
        IReadOnlyList<ExternalTransfer> transfers,
        CancellationToken cancellationToken)
    {
        if (transfers.Count == 0)
            return transfers;

        var byTeam = await BuildTeamLeagueIndexAsync(cancellationToken);
        if (byTeam.Count == 0)
            return transfers;

        return transfers.Select(transfer => StampLeague(transfer, byTeam)).ToList();
    }

    private async Task<Dictionary<string, List<ExternalLeague>>> BuildTeamLeagueIndexAsync(
        CancellationToken cancellationToken)
    {
        var pageSize = Math.Clamp(_options.Value.TransferPageSize, 1, 200);
        var leagues = new List<ExternalLeague>();
        await DrainPagesAsync("leagues/", pageSize, root =>
        {
            leagues.AddRange(ParseLeagues(root));
            return CountListed(root);
        }, cancellationToken);

        var byTeam = new Dictionary<string, List<ExternalLeague>>(StringComparer.OrdinalIgnoreCase);
        foreach (var league in leagues)
        {
            await DrainPagesAsync(
                $"teams/?league_id={Uri.EscapeDataString(league.ExternalId)}",
                pageSize,
                root =>
                {
                    foreach (var team in ParseTeams(root))
                    {
                        if (!byTeam.TryGetValue(team.ExternalId, out var list))
                        {
                            list = [];
                            byTeam[team.ExternalId] = list;
                        }

                        list.Add(league);
                    }

                    return CountListed(root);
                },
                cancellationToken);
        }

        return byTeam;
    }

    private static ExternalTransfer StampLeague(
        ExternalTransfer transfer,
        IReadOnlyDictionary<string, List<ExternalLeague>> byTeam)
    {
        if (!string.IsNullOrWhiteSpace(transfer.LeagueName) && !string.IsNullOrWhiteSpace(transfer.LeagueId))
            return transfer;

        var leagues = new List<ExternalLeague>();
        AddLeagues(leagues, byTeam, transfer.To?.ExternalId);
        AddLeagues(leagues, byTeam, transfer.From?.ExternalId);
        if (leagues.Count == 0)
            return transfer;

        var names = leagues.Select(league => league.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name.Contains("friendly", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return transfer with
        {
            LeagueId = transfer.LeagueId ?? leagues[0].ExternalId,
            LeagueName = transfer.LeagueName ?? string.Join(", ", names)
        };
    }

    private static void AddLeagues(
        List<ExternalLeague> target,
        IReadOnlyDictionary<string, List<ExternalLeague>> byTeam,
        string? teamId)
    {
        if (string.IsNullOrWhiteSpace(teamId))
            return;
        if (!byTeam.TryGetValue(teamId, out var leagues))
            return;
        target.AddRange(leagues);
    }

    private async Task DrainPagesAsync(
        string relativeBase,
        int pageSize,
        Func<JsonElement, int> onPage,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        var maxPages = Math.Clamp(_options.Value.MaxTransferPages, 1, 600);
        int? total = null;
        for (var page = 0; page < maxPages; page++)
        {
            var separator = relativeBase.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            var path = $"{relativeBase}{separator}limit={pageSize}&offset={offset}";
            using var document = await GetDocumentAsync(path, cancellationToken);
            total ??= FootballJson.GetInt(document.RootElement, "count");
            var listed = onPage(document.RootElement);
            offset += listed;
            if (listed == 0)
                break;
            if (total is int expected && offset >= expected)
                break;
            if (string.IsNullOrWhiteSpace(FootballJson.GetString(document.RootElement, "next")))
                break;
        }
    }

    private static int CountListed(JsonElement root)
    {
        var count = 0;
        foreach (var _ in Listed(root))
            count++;
        return count;
    }

    private async Task<JsonDocument> GetDocumentAsync(string relative, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var document = await _http.GetJsonAsync(relative, cancellationToken);
        try
        {
            ThrowIfApiError(document.RootElement, relative);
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

    private static void ThrowIfApiError(JsonElement root, string path)
    {
        if (!FootballJson.TryGet(root, "error", out var error))
            return;
        if (error.ValueKind == JsonValueKind.False)
            return;
        if (error.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(error.GetString()))
            return;

        var detail = FootballJson.GetString(root, "detail")
                     ?? FootballJson.GetString(root, "error")
                     ?? root.GetRawText();
        throw new InvalidOperationException($"Bzzoiro rejected {FootballJson.PathWithoutQuery(path)}: {detail}");
    }

    internal IReadOnlyList<ExternalClub> ParseTeams(JsonElement root)
    {
        var list = new List<ExternalClub>();
        foreach (var row in Listed(root))
        {
            var id = FootballJson.GetId(row, "id", "team_id");
            var name = FootballJson.GetString(row, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalClub(Source, id, name));
        }

        return list;
    }

    internal IReadOnlyList<ExternalLeague> ParseLeagues(JsonElement root)
    {
        var list = new List<ExternalLeague>();
        foreach (var row in Listed(root))
        {
            var id = FootballJson.GetId(row, "id", "league_id");
            var name = FootballJson.GetString(row, "name");
            if (id is null || name is null)
                continue;
            list.Add(new ExternalLeague(Source, id, name));
        }

        return list;
    }

    internal IReadOnlyList<ExternalPlayer> ParsePlayers(JsonElement root, string? teamId, string? teamName)
    {
        var list = new List<ExternalPlayer>();
        var rootTeamName = FootballJson.GetString(root, "name") ?? teamName;
        foreach (var row in Listed(root))
        {
            var playerEl = FootballJson.TryGet(row, "player", out var nested) ? nested : row;
            var player = ReadPlayer(playerEl, row, teamId, rootTeamName);
            if (player is not null)
                list.Add(player);
        }

        return list;
    }

    private ExternalPlayer? ReadPlayer(JsonElement playerEl, JsonElement row, string? teamId, string? teamName)
    {
        var id = FootballJson.GetId(playerEl, "id", "player_id") ?? FootballJson.GetId(row, "id", "player_id");
        var name = FootballJson.GetString(playerEl, "name", "display_name") ?? FootballJson.GetString(row, "name", "display_name");
        if (id is null || name is null)
            return null;

        var clubId = teamId ?? FootballJson.GetId(playerEl, "team_id", "current_team_id") ?? FootballJson.GetId(row, "team_id");
        var clubName = teamName;
        if (FootballJson.TryGet(playerEl, out var team, "current_team", "team") || FootballJson.TryGet(row, out team, "team"))
        {
            if (team.ValueKind == JsonValueKind.Object)
            {
                clubId ??= FootballJson.GetId(team, "id");
                clubName ??= FootballJson.GetString(team, "name");
            }
            else if (team.ValueKind == JsonValueKind.String)
                clubName ??= team.GetString();
        }

        clubName ??= FootballJson.GetString(playerEl, "team_name") ?? FootballJson.GetString(row, "team_name");
        return new ExternalPlayer(
            Source,
            id,
            name,
            FootballJson.GetDate(playerEl, "date_of_birth", "birth_date", "dob"),
            ReadNationality(playerEl),
            clubId,
            clubName,
            FootballJson.FromUnixSeconds(playerEl, "contract_until") ?? FootballJson.FromUnixSeconds(row, "contract_until"),
            FootballJson.GetInt64(playerEl, "wage_eur_annual") ?? FootballJson.GetInt64(row, "wage_eur_annual"));
    }

    internal IReadOnlyList<ExternalTransfer> ParseTransfers(JsonElement root)
    {
        var list = new List<ExternalTransfer>();
        foreach (var row in Listed(root))
        {
            string? playerId = null;
            string? playerName = null;
            if (FootballJson.TryGet(row, out var player, "player"))
            {
                playerId = FootballJson.GetId(player, "id");
                playerName = FootballJson.GetString(player, "name", "display_name");
            }

            playerId ??= FootballJson.GetId(row, "player_id");
            playerName ??= FootballJson.GetString(row, "player_name", "name");
            if (playerId is null)
                continue;

            var rawType = FootballJson.GetString(row, "type", "transfer_type");
            var feeEur = FootballJson.GetInt64(row, "fee_eur");
            var feeText = FootballJson.GetString(row, "fee_description", "fee");
            if (feeText is null && feeEur == 0)
                feeText = "0";

            var (leagueId, leagueName) = ReadLeague(row);
            list.Add(new ExternalTransfer(
                Source,
                playerId,
                playerName ?? playerId,
                FootballJson.GetDate(row, "date", "transfer_date", "moved_at"),
                BzzoiroQuota.Describe(rawType, feeText),
                ReadClub(row, "from_team", "fromTeam", "from_club", "from", "from_team_id", "from_team_name"),
                ReadClub(row, "to_team", "toTeam", "to_club", "to", "to_team_id", "to_team_name"),
                leagueId,
                leagueName,
                feeEur,
                feeText));
        }

        return list;
    }

    private ExternalClub? ReadClub(
        JsonElement row,
        string nested,
        string nestedAlt,
        string nestedClub,
        string nestedShort,
        string idField,
        string nameField)
    {
        if (FootballJson.TryGet(row, out var club, nested, nestedAlt, nestedClub, nestedShort))
        {
            if (club.ValueKind == JsonValueKind.String)
            {
                var name = club.GetString();
                return string.IsNullOrWhiteSpace(name) ? null : new ExternalClub(Source, name, name);
            }

            var nestedId = FootballJson.GetId(club, "id");
            var nestedName = FootballJson.GetString(club, "name");
            if (nestedId is not null && nestedName is not null)
                return new ExternalClub(Source, nestedId, nestedName);
            if (nestedName is not null)
                return new ExternalClub(Source, nestedId ?? nestedName, nestedName);
        }

        var fallbackId = FootballJson.GetId(row, idField);
        var fallbackName = FootballJson.GetString(row, nameField);
        if (fallbackId is null && fallbackName is null)
            return null;
        return new ExternalClub(Source, fallbackId ?? fallbackName!, fallbackName ?? fallbackId!);
    }

    private static (string? Id, string? Name) ReadLeague(JsonElement row)
    {
        if (FootballJson.TryGet(row, out var league, "league", "competition"))
        {
            if (league.ValueKind == JsonValueKind.String)
            {
                var name = league.GetString();
                return (name, name);
            }

            return (FootballJson.GetId(league, "id"), FootballJson.GetString(league, "name"));
        }

        return (FootballJson.GetId(row, "league_id", "competition_id"), FootballJson.GetString(row, "league_name", "competition_name"));
    }

    private static string? ReadNationality(JsonElement player)
    {
        var named = FootballJson.GetString(player, "nationality");
        if (!string.IsNullOrWhiteSpace(named) && named.Length > 3)
            return named;
        if (FootballJson.TryGet(player, out var nation, "nationality") && nation.ValueKind == JsonValueKind.Object)
            return FootballJson.GetString(nation, "name");
        return named ?? FootballJson.GetString(player, "nationality_code");
    }

    private static IEnumerable<JsonElement> Listed(JsonElement root) =>
        FootballJson.EnumerateArray(root, "results", "data", "players", "squad", "transfers");
}
