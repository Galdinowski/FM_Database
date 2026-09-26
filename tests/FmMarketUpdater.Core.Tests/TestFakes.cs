using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Tests;

internal sealed class FakeFootballProvider : IFootballDataProvider, IPlayerProfileSource
{
    private readonly IReadOnlyList<ExternalTransfer> _transfers;
    private readonly IReadOnlyList<ExternalPlayer> _squad;
    private readonly IReadOnlyDictionary<string, ExternalPlayer>? _playersById;

    public FakeFootballProvider(
        IReadOnlyList<ExternalTransfer>? transfers = null,
        IReadOnlyList<ExternalPlayer>? squad = null,
        string source = FootballSources.ApiFootball,
        bool configured = true,
        bool supportsLatestTransfers = true,
        IReadOnlyDictionary<string, ExternalPlayer>? playersById = null)
    {
        _transfers = transfers ?? [];
        _squad = squad ?? [];
        _playersById = playersById;
        Source = source;
        IsConfigured = configured;
        SupportsLatestTransfers = supportsLatestTransfers;
    }

    public string Source { get; }
    public string DisplayName => Source;
    public bool OfficialApi => true;
    public bool IsConfigured { get; }
    public bool SupportsLatestTransfers { get; }
    public string? LastTransferMode { get; private set; }
    public string FreeTierNote => "";
    public IReadOnlyList<string> Endpoints => [];
    public string MissingConfigMessage => "missing";

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalClub>>([]);

    public Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken) =>
        Task.FromResult(_squad.Count > 0
            ? _squad
            : (IReadOnlyList<ExternalPlayer>)
            [
                new ExternalPlayer(Source, "276", "Neymar", new DateOnly(1992, 2, 5), "Brazil", "85", "Paris Saint Germain")
            ]);

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalPlayer>>([]);

    public Task<ExternalPlayer?> TryGetPlayerAsync(string playerId, CancellationToken cancellationToken) =>
        Task.FromResult(_playersById is not null && _playersById.TryGetValue(playerId, out var player) ? player : null);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken)
    {
        LastTransferMode = "team";
        return Task.FromResult(_transfers);
    }

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken)
    {
        LastTransferMode = "player";
        return Task.FromResult(_transfers);
    }

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken)
    {
        LastTransferMode = "latest";
        return Task.FromResult(_transfers);
    }
}

internal sealed class FakeClubCatalog : IClubCatalog
{
    private readonly NamedFmEntity _barca = new("Barcelona", FmId.FromShort(131), null);
    private readonly NamedFmEntity _psg = new("Paris Saint Germain", FmId.FromShort(868), null);
    public string Kind => "club";
    public IReadOnlyCollection<NamedFmEntity> All => [_barca, _psg];

    public NamedFmEntity? Resolve(string? name)
    {
        var n = NameNormalizer.Normalize(name);
        if (n.Contains("barcelona", StringComparison.Ordinal)) return _barca;
        if (n.Contains("paris saint germain", StringComparison.Ordinal)) return _psg;
        if (n.Contains("manchester city", StringComparison.Ordinal)) return new NamedFmEntity("Manchester City", FmId.FromShort(679), null);
        return null;
    }

    public NamedFmEntity? ResolveByShortId(long shortId) =>
        All.FirstOrDefault(x => x.Id.ShortId == shortId);
}

internal sealed class MemoryIdentityStore : IPlayerIdentityStore
{
    private readonly Dictionary<string, PlayerIdentity> _items;

    public MemoryIdentityStore(IEnumerable<PlayerIdentity>? seed = null) =>
        _items = (seed ?? []).ToDictionary(x => $"{x.Source}|{x.ExternalPlayerId}", StringComparer.OrdinalIgnoreCase);

    public Task<PlayerIdentity?> GetAsync(string source, string externalPlayerId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault($"{source}|{externalPlayerId}"));

    public Task<IReadOnlyList<PlayerIdentity>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlayerIdentity>>(_items.Values.ToList());

    public Task UpsertAsync(PlayerIdentity identity, CancellationToken cancellationToken)
    {
        _items[$"{identity.Source}|{identity.ExternalPlayerId}"] = identity;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string source, string externalPlayerId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.Remove($"{source}|{externalPlayerId}"));
}

internal sealed class MemoryPlayerCatalog : IFmPlayerCatalog
{
    private readonly Dictionary<long, FmPlayer> _items;

    public MemoryPlayerCatalog(IEnumerable<FmPlayer>? seed = null) =>
        _items = (seed ?? []).ToDictionary(x => x.ShortId);

    public Task<int> CountAsync(CancellationToken cancellationToken) => Task.FromResult(_items.Count);

    public Task<IReadOnlyList<FmPlayer>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FmPlayer>>(_items.Values.ToList());

    public Task<FmPlayer?> GetByShortIdAsync(long shortId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault(shortId));

    public Task<IReadOnlyList<FmPlayer>> SearchAsync(string? query, int take, CancellationToken cancellationToken) =>
        GetAllAsync(cancellationToken);

    public Task UpsertManyAsync(IReadOnlyList<FmPlayer> players, CancellationToken cancellationToken)
    {
        foreach (var player in players)
            _items[player.ShortId] = player;
        return Task.CompletedTask;
    }
}

internal sealed class MemoryMatchStore : IPlayerMatchStore
{
    private readonly Dictionary<string, PlayerMatch> _items = new(StringComparer.Ordinal);

    public Task<PlayerMatch?> GetAsync(string matchKey, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault(matchKey));

    public Task<IReadOnlyList<PlayerMatch>> QueryAsync(
        string? source,
        MatchStatus? status,
        string? scopeKind,
        string? scopeId,
        CancellationToken cancellationToken)
    {
        IEnumerable<PlayerMatch> query = _items.Values;
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(x => x.Source == source);
        if (status is { } matchStatus) query = query.Where(x => x.Status == matchStatus);
        if (!string.IsNullOrWhiteSpace(scopeKind)) query = query.Where(x => x.ScopeKind == scopeKind);
        if (!string.IsNullOrWhiteSpace(scopeId)) query = query.Where(x => x.ScopeId == scopeId);
        return Task.FromResult<IReadOnlyList<PlayerMatch>>(query.ToList());
    }

    public Task UpsertAsync(PlayerMatch match, CancellationToken cancellationToken)
    {
        _items[match.MatchKey] = match;
        return Task.CompletedTask;
    }

    public Task UpsertManyAsync(IReadOnlyList<PlayerMatch> matches, CancellationToken cancellationToken)
    {
        foreach (var match in matches)
            _items[match.MatchKey] = match;
        return Task.CompletedTask;
    }
}

internal sealed class MemoryCursorStore : ISyncCursorStore
{
    private readonly Dictionary<string, DateTimeOffset> _items = new(StringComparer.Ordinal);

    public Task<DateTimeOffset?> GetAsync(string source, string scopeKind, string scopeId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.TryGetValue($"{source}|{scopeKind}|{scopeId}", out var at) ? at : (DateTimeOffset?)null);

    public Task SetAsync(string source, string scopeKind, string scopeId, DateTimeOffset lastSyncAt, CancellationToken cancellationToken)
    {
        _items[$"{source}|{scopeKind}|{scopeId}"] = lastSyncAt;
        return Task.CompletedTask;
    }
}

internal sealed class MemoryCacheContext : IHttpCacheContext
{
    public bool Bypass { get; set; }
}

internal sealed class MemoryMetrics : IAppMetrics
{
    public void IncrementProviderRequest() { }
    public void IncrementRateLimit() { }
    public void IncrementExport() { }

    public AppMetricSnapshot Snapshot(int matchesReview, int matchesConfirmed, int fmPlayers) =>
        new(0, 0, 0, matchesReview, matchesConfirmed, fmPlayers);
}
