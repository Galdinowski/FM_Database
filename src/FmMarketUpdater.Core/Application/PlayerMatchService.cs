using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Logging;

namespace FmMarketUpdater.Core.Application;

public sealed class PlayerMatchService : IPlayerMatchService
{
    private readonly IFootballDataRouter _router;
    private readonly IClubCatalog _clubs;
    private readonly IPlayerIdentityStore _identities;
    private readonly IFmPlayerCatalog _players;
    private readonly IPlayerMatchStore _matches;
    private readonly ISyncCursorStore _cursors;
    private readonly IHttpCacheContext _cacheContext;
    private readonly MatchScorer _scorer;
    private readonly ILogger<PlayerMatchService> _logger;

    public PlayerMatchService(
        IFootballDataRouter router,
        IClubCatalog clubs,
        IPlayerIdentityStore identities,
        IFmPlayerCatalog players,
        IPlayerMatchStore matches,
        ISyncCursorStore cursors,
        IHttpCacheContext cacheContext,
        MatchScorer scorer,
        ILogger<PlayerMatchService> logger)
    {
        _router = router;
        _clubs = clubs;
        _identities = identities;
        _players = players;
        _matches = matches;
        _cursors = cursors;
        _cacheContext = cacheContext;
        _scorer = scorer;
        _logger = logger;
    }

    public Task<IReadOnlyList<PlayerMatch>> SyncTeamAsync(
        string? source,
        string teamId,
        bool force,
        CancellationToken cancellationToken) =>
        SyncAsync(
            source,
            "team",
            teamId,
            provider => provider.GetTransfersByTeamAsync(teamId, cancellationToken),
            provider => provider.GetPlayersByTeamAsync(teamId, null, cancellationToken),
            force,
            cancellationToken);

    public Task<IReadOnlyList<PlayerMatch>> SyncPlayerAsync(
        string? source,
        string playerId,
        bool force,
        CancellationToken cancellationToken) =>
        SyncAsync(
            source,
            "player",
            playerId,
            provider => provider.GetTransfersByPlayerAsync(playerId, cancellationToken),
            _ => Task.FromResult<IReadOnlyList<ExternalPlayer>>([]),
            force,
            cancellationToken);

    public Task<IReadOnlyList<PlayerMatch>> SyncLatestAsync(
        string? source,
        bool force,
        CancellationToken cancellationToken) =>
        SyncAsync(
            string.IsNullOrWhiteSpace(source) ? _router.DefaultLatestSource : source,
            "latest",
            "current",
            provider => provider.GetLatestTransfersAsync(cancellationToken),
            _ => Task.FromResult<IReadOnlyList<ExternalPlayer>>([]),
            force,
            cancellationToken);

    public async Task<PlayerMatch> ConfirmAsync(string matchKey, CancellationToken cancellationToken)
    {
        var match = await RequireMatch(matchKey, cancellationToken);
        if (match.FmPlayerShortId is null or <= 0)
            throw new InvalidOperationException("Vincula um Unique ID do FM antes de confirmar.");
        if (match.FromFmShortId is null || match.ToFmShortId is null)
            throw new InvalidOperationException("Clubes FM não resolvidos. Sem origem e destino o XML não pode ser gerado.");
        if (match.FromFmShortId == match.ToFmShortId)
            throw new InvalidOperationException("Origem e destino são o mesmo clube.");

        var identity = PlayerIdentityBinder.Bind(
            match.Source, match.ExternalPlayerId, null, match.FmPlayerShortId.Value, match.FmPlayerName ?? match.PlayerName);
        await _identities.UpsertAsync(identity, cancellationToken);
        await _players.UpsertManyAsync(
            [new FmPlayer(match.FmPlayerShortId.Value, match.FmPlayerName ?? match.PlayerName, match.BirthDate, match.Nationality, match.ToFmShortId, null)],
            cancellationToken);

        var updated = match with { Status = MatchStatus.Confirmed, UpdatedAt = DateTimeOffset.UtcNow };
        await _matches.UpsertAsync(updated, cancellationToken);
        _logger.LogInformation("{Event} key={Key} fmId={FmId}", AppLog.ChangeCreated, match.MatchKey, match.FmPlayerShortId);
        return updated;
    }

    public async Task<PlayerMatch> RejectAsync(string matchKey, CancellationToken cancellationToken)
    {
        var match = await RequireMatch(matchKey, cancellationToken);
        var updated = match with { Status = MatchStatus.Rejected, UpdatedAt = DateTimeOffset.UtcNow };
        await _matches.UpsertAsync(updated, cancellationToken);
        return updated;
    }

    public async Task<PlayerMatch> AssignUidAsync(string matchKey, long fmPlayerShortId, string? displayName, CancellationToken cancellationToken)
    {
        var match = await RequireMatch(matchKey, cancellationToken);
        var name = string.IsNullOrWhiteSpace(displayName) ? match.PlayerName : displayName.Trim();
        var identity = PlayerIdentityBinder.Bind(match.Source, match.ExternalPlayerId, null, fmPlayerShortId, name);
        await _identities.UpsertAsync(identity, cancellationToken);
        await _players.UpsertManyAsync(
            [new FmPlayer(fmPlayerShortId, name, match.BirthDate, match.Nationality, match.ToFmShortId, null)],
            cancellationToken);

        var factors = match.Factors.ToList();
        factors.Add(new MatchFactor("manual_uid", _scorer.ExternalIdWeight, $"UID {fmPlayerShortId} vinculado à mão"));
        var candidates = match.Candidates
            .Where(c => c.FmPlayerShortId != fmPlayerShortId)
            .Prepend(new MatchCandidate(fmPlayerShortId, name, _scorer.ExternalIdWeight, factors))
            .ToList();

        var updated = match with
        {
            FmPlayerShortId = fmPlayerShortId,
            FmPlayerName = name,
            Score = Math.Max(match.Score, _scorer.ExternalIdWeight),
            Status = match.Status == MatchStatus.Confirmed ? MatchStatus.Confirmed : MatchStatus.ReviewRequired,
            Factors = factors,
            Candidates = candidates,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        await _matches.UpsertAsync(updated, cancellationToken);
        return updated;
    }

    public async Task<PlayerMatch> AssignClubsAsync(
        string matchKey,
        long? fromClubId,
        long? toClubId,
        CancellationToken cancellationToken)
    {
        var match = await RequireMatch(matchKey, cancellationToken);
        var hasFrom = fromClubId is not null;
        var hasTo = toClubId is not null;
        if (!hasFrom && !hasTo)
            throw new InvalidOperationException("Informe o clube de origem ou de destino da database.");

        var from = hasFrom ? RequireClub(fromClubId!.Value, "origem") : null;
        var to = hasTo ? RequireClub(toClubId!.Value, "destino") : null;
        var nextFromId = from?.Id.ShortId ?? match.FromFmShortId;
        var nextToId = to?.Id.ShortId ?? match.ToFmShortId;
        if (nextFromId is not null && nextToId is not null && nextFromId == nextToId)
            throw new InvalidOperationException("Origem e destino são o mesmo clube.");

        var nextFromName = from?.Name ?? match.FromFmName;
        var nextToName = to?.Name ?? match.ToFmName;
        var changed = nextFromId != match.FromFmShortId || nextToId != match.ToFmShortId;
        var factors = match.Factors.Where(factor => factor.Name != "manual_club").ToList();
        if (changed)
            factors.Add(new MatchFactor("manual_club", 0, $"{nextFromName ?? "?"} → {nextToName ?? "?"}"));

        var updated = match with
        {
            FromFmShortId = nextFromId,
            FromFmName = nextFromName,
            ToFmShortId = nextToId,
            ToFmName = nextToName,
            Factors = factors,
            Status = changed && match.Status == MatchStatus.Confirmed ? MatchStatus.ReviewRequired : match.Status,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        await _matches.UpsertAsync(updated, cancellationToken);
        return updated;
    }

    private NamedFmEntity RequireClub(long shortId, string side)
    {
        if (shortId <= 0)
            throw new InvalidOperationException($"O clube de {side} não está na database.");
        return _clubs.ResolveByShortId(shortId)
            ?? throw new InvalidOperationException($"O clube de {side} não está na database.");
    }

    private async Task<IReadOnlyList<PlayerMatch>> SyncAsync(
        string? source,
        string scopeKind,
        string scopeId,
        Func<IFootballDataProvider, Task<IReadOnlyList<ExternalTransfer>>> loadTransfers,
        Func<IFootballDataProvider, Task<IReadOnlyList<ExternalPlayer>>> loadSquad,
        bool force,
        CancellationToken cancellationToken)
    {
        var provider = _router.Resolve(source);
        _cacheContext.Bypass = force;
        _logger.LogInformation(
            "{Event} source={Source} scope={ScopeKind} id={ScopeId} force={Force}",
            AppLog.SyncStarted, provider.Source, scopeKind, scopeId, force);

        var transfers = await loadTransfers(provider);
        var squadById = await LoadSquadMap(loadSquad, provider, cancellationToken);
        var identities = (await _identities.GetAllAsync(cancellationToken))
            .Where(i => string.Equals(i.Source, provider.Source, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(i => i.ExternalPlayerId, StringComparer.OrdinalIgnoreCase);
        var index = new FmPlayerIndex(await _players.GetAllAsync(cancellationToken));
        var previous = (await _matches.QueryAsync(provider.Source, null, scopeKind, scopeId, cancellationToken))
            .ToDictionary(m => m.MatchKey, StringComparer.Ordinal);

        var results = new List<PlayerMatch>(transfers.Count);
        foreach (var transfer in transfers)
        {
            var key = PlayerMatchKey.Create(
                transfer.Source, transfer.PlayerExternalId, transfer.Date, transfer.From?.ExternalId, transfer.To?.ExternalId);
            if (previous.TryGetValue(key, out var decided) &&
                decided.Status is MatchStatus.Confirmed or MatchStatus.Rejected)
            {
                results.Add(decided with { ScopeKind = scopeKind, ScopeId = scopeId });
                continue;
            }

            var fromClub = _clubs.Resolve(transfer.From?.Name);
            var toClub = _clubs.Resolve(transfer.To?.Name);
            squadById.TryGetValue(transfer.PlayerExternalId, out var enriched);
            var apiPlayer = new ExternalPlayer(
                transfer.Source,
                transfer.PlayerExternalId,
                transfer.PlayerName,
                enriched?.BirthDate,
                enriched?.Nationality,
                transfer.To?.ExternalId ?? enriched?.TeamId,
                transfer.To?.Name ?? enriched?.TeamName);

            PlayerMatch match;
            if (identities.TryGetValue(transfer.PlayerExternalId, out var identity))
            {
                var scored = _scorer.ScoreKnownIdentity(apiPlayer, identity);
                var fm = index.ById.GetValueOrDefault(identity.FmPlayerShortId);
                match = BuildMatch(
                    key, transfer, fromClub, toClub, apiPlayer, scored,
                    [new MatchCandidate(
                        identity.FmPlayerShortId,
                        fm?.Name ?? identity.DisplayName ?? transfer.PlayerName,
                        scored.Score,
                        scored.Factors)],
                    identity.FmPlayerShortId,
                    fm?.Name ?? identity.DisplayName,
                    scopeKind,
                    scopeId);
            }
            else
            {
                var block = index.Block(apiPlayer, toClub ?? fromClub);
                var scored = block
                    .Select(fm => _scorer.ScorePlayer(apiPlayer, fm, SameClub(fm, fromClub, toClub)))
                    .ToList();
                var picked = _scorer.Select(apiPlayer, scored);
                var candidates = _scorer.CloseCandidates(scored);
                match = BuildMatch(
                    key, transfer, fromClub, toClub, apiPlayer, picked, candidates,
                    picked.FmPlayerShortId,
                    candidates.FirstOrDefault(c => c.FmPlayerShortId == picked.FmPlayerShortId)?.Name,
                    scopeKind,
                    scopeId);
            }

            _logger.LogInformation(
                "{Event} player={Player} status={Status} score={Score}",
                AppLog.PlayerMatched, match.PlayerName, match.Status, match.Score);
            results.Add(match);
        }

        await _matches.UpsertManyAsync(results, cancellationToken);
        await _cursors.SetAsync(provider.Source, scopeKind, scopeId, DateTimeOffset.UtcNow, cancellationToken);
        return results;
    }

    private async Task<Dictionary<string, ExternalPlayer>> LoadSquadMap(
        Func<IFootballDataProvider, Task<IReadOnlyList<ExternalPlayer>>> loadSquad,
        IFootballDataProvider provider,
        CancellationToken cancellationToken)
    {
        try
        {
            var squad = await loadSquad(provider);
            return squad
                .Where(p => !string.IsNullOrWhiteSpace(p.ExternalId))
                .GroupBy(p => p.ExternalId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "{Event} enrichment failed source={Source}", AppLog.Error, provider.Source);
            return new Dictionary<string, ExternalPlayer>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private async Task<PlayerMatch> RequireMatch(string matchKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(matchKey))
            throw new InvalidOperationException("matchKey is required.");
        var match = await _matches.GetAsync(matchKey, cancellationToken);
        return match ?? throw new InvalidOperationException($"Match não encontrado: {matchKey}");
    }

    private static PlayerMatch BuildMatch(
        string key,
        ExternalTransfer transfer,
        NamedFmEntity? fromClub,
        NamedFmEntity? toClub,
        ExternalPlayer apiPlayer,
        PlayerMatchResult scored,
        IReadOnlyList<MatchCandidate> candidates,
        long? fmPlayerShortId,
        string? fmPlayerName,
        string scopeKind,
        string scopeId) =>
        new(
            key,
            transfer.Source,
            transfer.PlayerExternalId,
            transfer.PlayerName,
            transfer.Date,
            transfer.Type,
            transfer.From?.ExternalId,
            transfer.From?.Name,
            transfer.To?.ExternalId,
            transfer.To?.Name,
            fromClub?.Id.ShortId,
            fromClub?.Name,
            toClub?.Id.ShortId,
            toClub?.Name,
            fmPlayerShortId,
            fmPlayerName,
            scored.Score,
            scored.Status,
            scored.Factors,
            candidates,
            apiPlayer.BirthDate,
            apiPlayer.Nationality,
            scopeKind,
            scopeId,
            DateTimeOffset.UtcNow);

    private static bool SameClub(FmPlayer fm, NamedFmEntity? fromClub, NamedFmEntity? toClub) =>
        fm.ClubShortId is { } id &&
        (id == fromClub?.Id.ShortId || id == toClub?.Id.ShortId);

    internal sealed class FmPlayerIndex
    {
        public Dictionary<long, FmPlayer> ById { get; }
        private readonly Dictionary<DateOnly, List<FmPlayer>> _byBirth = [];
        private readonly Dictionary<string, List<FmPlayer>> _byName = new(StringComparer.Ordinal);
        private readonly Dictionary<long, List<FmPlayer>> _byClub = [];
        private readonly Dictionary<string, List<FmPlayer>> _byNation = new(StringComparer.Ordinal);

        public FmPlayerIndex(IReadOnlyList<FmPlayer> players)
        {
            ById = new Dictionary<long, FmPlayer>(players.Count);
            foreach (var player in players)
            {
                ById[player.ShortId] = player;
                if (player.BirthDate is { } birth)
                    Add(_byBirth, birth, player);
                var name = NameNormalizer.Normalize(player.Name);
                if (name.Length > 0)
                    Add(_byName, name, player);
                if (player.ClubShortId is { } club)
                    Add(_byClub, club, player);
                var nation = NameNormalizer.Normalize(player.Nationality);
                if (nation.Length > 0)
                    Add(_byNation, nation, player);
            }
        }

        public IReadOnlyList<FmPlayer> Block(ExternalPlayer api, NamedFmEntity? club)
        {
            if (api.BirthDate is { } birth && _byBirth.TryGetValue(birth, out var born) && born.Count > 0)
                return born;

            var name = NameNormalizer.Normalize(api.Name);
            if (name.Length > 0 && _byName.TryGetValue(name, out var exact) && exact.Count > 0)
                return exact;

            if (club is not null && _byClub.TryGetValue(club.Id.ShortId, out var squad) && squad.Count is > 0 and <= 120)
                return squad;

            var nation = NameNormalizer.Normalize(api.Nationality);
            if (nation.Length > 0 &&
                club is not null &&
                _byNation.TryGetValue(nation, out var nationals) &&
                _byClub.TryGetValue(club.Id.ShortId, out var clubPlayers))
            {
                var clubIds = clubPlayers.Select(p => p.ShortId).ToHashSet();
                return nationals.Where(p => clubIds.Contains(p.ShortId)).ToList();
            }

            return [];
        }

        private static void Add<TKey>(Dictionary<TKey, List<FmPlayer>> map, TKey key, FmPlayer player)
            where TKey : notnull
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = [];
                map[key] = list;
            }

            list.Add(player);
        }
    }
}
