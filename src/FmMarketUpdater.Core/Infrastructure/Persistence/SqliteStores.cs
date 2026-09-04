using System.Globalization;
using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class SqliteFmPlayerCatalog : IFmPlayerCatalog
{
    private readonly AppDbContext _db;

    public SqliteFmPlayerCatalog(AppDbContext db)
    {
        _db = db;
    }

    public Task<int> CountAsync(CancellationToken cancellationToken) =>
        _db.Players.AsNoTracking().CountAsync(cancellationToken);

    public async Task<IReadOnlyList<FmPlayer>> GetAllAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.Players.AsNoTracking().ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    public async Task<FmPlayer?> GetByShortIdAsync(long shortId, CancellationToken cancellationToken)
    {
        var row = await _db.Players.AsNoTracking().FirstOrDefaultAsync(x => x.ShortId == shortId, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<FmPlayer>> SearchAsync(string? query, int take, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take, 1, 80);
        var rows = await _db.Players.AsNoTracking().ToListAsync(cancellationToken);
        IEnumerable<FmPlayerRow> filtered = rows;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var needle = NameNormalizer.Normalize(query);
            filtered = rows.Where(row =>
                NameNormalizer.Normalize(row.Name).Contains(needle, StringComparison.Ordinal) ||
                row.ShortId.ToString(CultureInfo.InvariantCulture) == query.Trim());
        }

        return filtered.Take(limit).Select(ToDomain).ToList();
    }

    public async Task UpsertManyAsync(IReadOnlyList<FmPlayer> players, CancellationToken cancellationToken)
    {
        foreach (var player in players)
        {
            var row = await _db.Players.FindAsync([player.ShortId], cancellationToken);
            if (row is null)
            {
                _db.Players.Add(ToRow(player));
            }
            else
            {
                row.Name = player.Name;
                row.BirthDate = FormatDate(player.BirthDate);
                row.Nationality = player.Nationality;
                row.ClubShortId = player.ClubShortId;
                row.Position = player.Position;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private static FmPlayer ToDomain(FmPlayerRow row) =>
        new(row.ShortId, row.Name, ParseDate(row.BirthDate), row.Nationality, row.ClubShortId, row.Position);

    private static FmPlayerRow ToRow(FmPlayer player) => new()
    {
        ShortId = player.ShortId,
        Name = player.Name,
        BirthDate = FormatDate(player.BirthDate),
        Nationality = player.Nationality,
        ClubShortId = player.ClubShortId,
        Position = player.Position
    };

    internal static DateOnly? ParseDate(string? raw) =>
        DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    internal static string? FormatDate(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class SqlitePlayerMatchStore : IPlayerMatchStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly AppDbContext _db;

    public SqlitePlayerMatchStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<PlayerMatch?> GetAsync(string matchKey, CancellationToken cancellationToken)
    {
        var row = await _db.Matches.AsNoTracking().FirstOrDefaultAsync(x => x.MatchKey == matchKey, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<PlayerMatch>> QueryAsync(
        string? source,
        MatchStatus? status,
        string? scopeKind,
        string? scopeId,
        CancellationToken cancellationToken)
    {
        var query = _db.Matches.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(source))
            query = query.Where(x => x.Source == source);
        if (status is { } matchStatus)
            query = query.Where(x => x.Status == (int)matchStatus);
        if (!string.IsNullOrWhiteSpace(scopeKind))
            query = query.Where(x => x.ScopeKind == scopeKind);
        if (!string.IsNullOrWhiteSpace(scopeId))
            query = query.Where(x => x.ScopeId == scopeId);

        var rows = await query.OrderByDescending(x => x.UpdatedAt).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    public async Task UpsertAsync(PlayerMatch match, CancellationToken cancellationToken)
    {
        await UpsertManyAsync([match], cancellationToken);
    }

    public async Task UpsertManyAsync(IReadOnlyList<PlayerMatch> matches, CancellationToken cancellationToken)
    {
        foreach (var match in matches)
        {
            var row = await _db.Matches.FindAsync([match.MatchKey], cancellationToken);
            var mapped = ToRow(match);
            if (row is null)
            {
                _db.Matches.Add(mapped);
            }
            else
            {
                _db.Entry(row).CurrentValues.SetValues(mapped);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private static PlayerMatch ToDomain(PlayerMatchRow row) =>
        new(
            row.MatchKey,
            row.Source,
            row.ExternalPlayerId,
            row.PlayerName,
            SqliteFmPlayerCatalog.ParseDate(row.TransferDate),
            row.TransferType,
            row.FromApiId,
            row.FromApiName,
            row.ToApiId,
            row.ToApiName,
            row.FromFmShortId,
            row.FromFmName,
            row.ToFmShortId,
            row.ToFmName,
            row.FmPlayerShortId,
            row.FmPlayerName,
            row.Score,
            (MatchStatus)row.Status,
            Deserialize<MatchFactor>(row.FactorsJson),
            Deserialize<MatchCandidate>(row.CandidatesJson),
            SqliteFmPlayerCatalog.ParseDate(row.BirthDate),
            row.Nationality,
            row.ScopeKind,
            row.ScopeId,
            ParseTimestamp(row.UpdatedAt));

    private static PlayerMatchRow ToRow(PlayerMatch match) => new()
    {
        MatchKey = match.MatchKey,
        Source = match.Source,
        ExternalPlayerId = match.ExternalPlayerId,
        PlayerName = match.PlayerName,
        TransferDate = SqliteFmPlayerCatalog.FormatDate(match.TransferDate),
        TransferType = match.TransferType,
        FromApiId = match.FromApiId,
        FromApiName = match.FromApiName,
        ToApiId = match.ToApiId,
        ToApiName = match.ToApiName,
        FromFmShortId = match.FromFmShortId,
        FromFmName = match.FromFmName,
        ToFmShortId = match.ToFmShortId,
        ToFmName = match.ToFmName,
        FmPlayerShortId = match.FmPlayerShortId,
        FmPlayerName = match.FmPlayerName,
        Score = match.Score,
        Status = (int)match.Status,
        FactorsJson = JsonSerializer.Serialize(match.Factors, JsonOptions),
        CandidatesJson = JsonSerializer.Serialize(match.Candidates, JsonOptions),
        BirthDate = SqliteFmPlayerCatalog.FormatDate(match.BirthDate),
        Nationality = match.Nationality,
        ScopeKind = match.ScopeKind,
        ScopeId = match.ScopeId,
        UpdatedAt = match.UpdatedAt.ToUniversalTime().ToString("O")
    };

    private static DateTimeOffset ParseTimestamp(string? raw) =>
        DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value)
            ? value
            : DateTimeOffset.UnixEpoch;

    private static IReadOnlyList<T> Deserialize<T>(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
    }
}

public sealed class SqliteHttpCache : IHttpResponseCache
{
    private readonly AppDbContext _db;

    public SqliteHttpCache(AppDbContext db)
    {
        _db = db;
    }

    public async Task<string?> GetAsync(string provider, string cacheKey, CancellationToken cancellationToken)
    {
        var row = await _db.HttpCache.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Provider == provider && x.CacheKey == cacheKey, cancellationToken);
        if (row is null)
            return null;
        if (row.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            var stale = await _db.HttpCache.FindAsync([provider, cacheKey], cancellationToken);
            if (stale is not null)
            {
                _db.HttpCache.Remove(stale);
                await _db.SaveChangesAsync(cancellationToken);
            }

            return null;
        }

        return row.Body;
    }

    public async Task SetAsync(string provider, string cacheKey, string body, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var row = await _db.HttpCache.FindAsync([provider, cacheKey], cancellationToken);
        var expires = DateTimeOffset.UtcNow.Add(ttl);
        if (row is null)
        {
            _db.HttpCache.Add(new HttpCacheRow
            {
                Provider = provider,
                CacheKey = cacheKey,
                Body = body,
                ExpiresAt = expires
            });
        }
        else
        {
            row.Body = body;
            row.ExpiresAt = expires;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class SqliteSyncCursorStore : ISyncCursorStore
{
    private readonly AppDbContext _db;

    public SqliteSyncCursorStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<DateTimeOffset?> GetAsync(string source, string scopeKind, string scopeId, CancellationToken cancellationToken)
    {
        var row = await _db.SyncCursors.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Source == source && x.ScopeKind == scopeKind && x.ScopeId == scopeId,
                cancellationToken);
        return row?.LastSyncAt;
    }

    public async Task SetAsync(string source, string scopeKind, string scopeId, DateTimeOffset lastSyncAt, CancellationToken cancellationToken)
    {
        var row = await _db.SyncCursors.FindAsync([source, scopeKind, scopeId], cancellationToken);
        if (row is null)
        {
            _db.SyncCursors.Add(new SyncCursorRow
            {
                Source = source,
                ScopeKind = scopeKind,
                ScopeId = scopeId,
                LastSyncAt = lastSyncAt
            });
        }
        else
        {
            row.LastSyncAt = lastSyncAt;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class MemoryAppMetrics : IAppMetrics
{
    private long _requests;
    private long _rateLimits;
    private long _exports;

    public void IncrementProviderRequest() => Interlocked.Increment(ref _requests);
    public void IncrementRateLimit() => Interlocked.Increment(ref _rateLimits);
    public void IncrementExport() => Interlocked.Increment(ref _exports);

    public AppMetricSnapshot Snapshot(int matchesReview, int matchesConfirmed, int fmPlayers) =>
        new(Interlocked.Read(ref _requests), Interlocked.Read(ref _rateLimits), Interlocked.Read(ref _exports),
            matchesReview, matchesConfirmed, fmPlayers);
}

public sealed class HttpCacheContext : IHttpCacheContext
{
    public bool Bypass { get; set; }
}
