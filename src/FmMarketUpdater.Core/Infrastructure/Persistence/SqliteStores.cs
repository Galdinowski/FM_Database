using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class SqliteFmPlayerCatalog : IFmPlayerCatalog, IFmCatalogPlayerStore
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
        var rows = await FilterPlayers(query).Take(limit).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    public async Task UpsertManyAsync(IReadOnlyList<FmPlayer> players, CancellationToken cancellationToken)
    {
        foreach (var chunk in players.Chunk(400))
        {
            var ids = chunk.Select(player => player.ShortId).ToList();
            var existing = await _db.Players.Where(row => ids.Contains(row.ShortId))
                .ToDictionaryAsync(row => row.ShortId, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            foreach (var player in chunk)
            {
                if (existing.TryGetValue(player.ShortId, out var row))
                {
                    ApplyMatching(row, player, now);
                }
                else
                {
                    var created = ToRow(player);
                    created.Source ??= FootballSources.Manual;
                    created.CreatedAt ??= now;
                    created.UpdatedAt = now;
                    created.LastSeenAt = now;
                    _db.Players.Add(created);
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
            _db.ChangeTracker.Clear();
        }
    }

    public async Task<FmCatalogPlayer?> GetByFmUidAsync(long fmUid, CancellationToken cancellationToken)
    {
        var row = await _db.Players.AsNoTracking().FirstOrDefaultAsync(x => x.ShortId == fmUid, cancellationToken);
        return row is null ? null : ToCatalog(row);
    }

    public async Task<IReadOnlyDictionary<long, FmCatalogPlayer>> GetByFmUidsAsync(
        IReadOnlyList<long> fmUids,
        CancellationToken cancellationToken)
    {
        if (fmUids.Count == 0)
            return new Dictionary<long, FmCatalogPlayer>();
        var rows = await _db.Players.AsNoTracking().Where(row => fmUids.Contains(row.ShortId)).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.ShortId, ToCatalog);
    }

    Task<IReadOnlyList<FmCatalogPlayer>> IFmCatalogPlayerStore.SearchAsync(
        string? query,
        int take,
        CancellationToken cancellationToken) =>
        SearchCatalogAsync(query, take, cancellationToken);

    public async Task<IReadOnlyList<FmCatalogPlayer>> SearchCatalogAsync(string? query, int take, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take, 1, 80);
        var rows = await FilterPlayers(query).Take(limit).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToCatalog);
    }

    public async Task<(int Inserted, int Updated)> UpsertManyAsync(
        IReadOnlyList<FmCatalogPlayer> players,
        CancellationToken cancellationToken)
    {
        var inserted = 0;
        var updated = 0;
        foreach (var chunk in players.Chunk(400))
        {
            var ids = chunk.Select(player => player.FmUid).ToList();
            var existing = await _db.Players.Where(row => ids.Contains(row.ShortId))
                .ToDictionaryAsync(row => row.ShortId, cancellationToken);
            foreach (var player in chunk)
            {
                if (existing.TryGetValue(player.FmUid, out var row))
                {
                    ApplyCatalog(row, player);
                    updated++;
                }
                else
                {
                    _db.Players.Add(ToRow(player));
                    inserted++;
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
            _db.ChangeTracker.Clear();
        }

        return (inserted, updated);
    }

    private IQueryable<FmPlayerRow> FilterPlayers(string? query)
    {
        var source = _db.Players.AsNoTracking();
        if (string.IsNullOrWhiteSpace(query))
            return source;
        var trimmed = query.Trim();
        if (long.TryParse(trimmed, CultureInfo.InvariantCulture, out var id))
            return source.Where(row => row.ShortId == id);
        var needle = NameNormalizer.Normalize(trimmed);
        return source.Where(row =>
            (row.NormalizedName != null && row.NormalizedName.Contains(needle)) ||
            row.Name.Contains(trimmed));
    }

    private static FmPlayer ToDomain(FmPlayerRow row) =>
        new(row.ShortId, row.Name, ParseDate(row.BirthDate), row.Nationality, row.ClubShortId, row.Position);

    private static FmCatalogPlayer ToCatalog(FmPlayerRow row)
    {
        var created = row.CreatedAt ?? DateTimeOffset.UnixEpoch;
        return new FmCatalogPlayer(
            row.ShortId,
            row.Name,
            row.NormalizedName ?? NameNormalizer.Normalize(row.Name),
            ParseDate(row.BirthDate),
            row.Nationality,
            row.Position,
            row.ClubName,
            row.ClubShortId,
            row.Source ?? FootballSources.Manual,
            row.SourceUrl,
            created,
            row.UpdatedAt ?? created,
            row.LastSeenAt ?? created,
            row.ImportBatchId);
    }

    private static FmPlayerRow ToRow(FmPlayer player)
    {
        var now = DateTimeOffset.UtcNow;
        return new FmPlayerRow
        {
            ShortId = player.ShortId,
            Name = player.Name,
            BirthDate = FormatDate(player.BirthDate),
            Nationality = player.Nationality,
            ClubShortId = player.ClubShortId,
            Position = player.Position,
            NormalizedName = NameNormalizer.Normalize(player.Name),
            Source = FootballSources.Manual,
            CreatedAt = now,
            UpdatedAt = now,
            LastSeenAt = now
        };
    }

    private static FmPlayerRow ToRow(FmCatalogPlayer player) => new()
    {
        ShortId = player.FmUid,
        Name = player.Name,
        BirthDate = FormatDate(player.DateOfBirth),
        Nationality = player.Nationality,
        ClubShortId = player.ClubFmUid,
        Position = player.Position,
        NormalizedName = player.NormalizedName,
        ClubName = player.ClubName,
        Source = player.Source,
        SourceUrl = player.SourceUrl,
        CreatedAt = player.CreatedAt,
        UpdatedAt = player.UpdatedAt,
        LastSeenAt = player.LastSeenAt,
        ImportBatchId = player.ImportBatchId
    };

    private static void ApplyMatching(FmPlayerRow row, FmPlayer player, DateTimeOffset now)
    {
        row.Name = player.Name;
        row.BirthDate = FormatDate(player.BirthDate);
        row.Nationality = player.Nationality;
        row.ClubShortId = player.ClubShortId;
        row.Position = player.Position;
        row.NormalizedName = NameNormalizer.Normalize(player.Name);
        row.UpdatedAt = now;
        row.LastSeenAt = now;
        row.Source ??= FootballSources.Manual;
    }

    private static void ApplyCatalog(FmPlayerRow row, FmCatalogPlayer player)
    {
        row.Name = player.Name;
        row.BirthDate = FormatDate(player.DateOfBirth);
        row.Nationality = player.Nationality;
        row.ClubShortId = player.ClubFmUid;
        row.Position = player.Position;
        row.NormalizedName = player.NormalizedName;
        row.ClubName = player.ClubName;
        row.Source = player.Source;
        row.SourceUrl = player.SourceUrl;
        row.UpdatedAt = player.UpdatedAt;
        row.LastSeenAt = player.LastSeenAt;
        row.ImportBatchId = player.ImportBatchId;
        row.CreatedAt ??= player.CreatedAt;
    }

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
    // Providers fan out requests in parallel, so each call needs its own DbContext.
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    public SqliteHttpCache(IDbContextFactory<AppDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<string?> GetAsync(string provider, string cacheKey, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.HttpCache.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Provider == provider && x.CacheKey == cacheKey, cancellationToken);
        if (row is null)
            return null;
        if (row.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            await db.HttpCache
                .Where(x => x.Provider == provider && x.CacheKey == cacheKey)
                .ExecuteDeleteAsync(cancellationToken);
            return null;
        }

        return row.Body;
    }

    public async Task SetAsync(string provider, string cacheKey, string body, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var expires = DateTimeOffset.UtcNow.Add(ttl);
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var updated = await db.HttpCache
            .Where(x => x.Provider == provider && x.CacheKey == cacheKey)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Body, body)
                .SetProperty(x => x.ExpiresAt, expires), cancellationToken);
        if (updated > 0)
            return;

        db.HttpCache.Add(new HttpCacheRow
        {
            Provider = provider,
            CacheKey = cacheKey,
            Body = body,
            ExpiresAt = expires
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another request inserted the same key between the update and the insert; its body is equally fresh.
        }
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

public sealed class SqliteFmClubStore : IFmClubStore
{
    private readonly AppDbContext _db;

    public SqliteFmClubStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<FmCatalogClub?> GetByFmUidAsync(long fmUid, CancellationToken cancellationToken)
    {
        var row = await _db.Clubs.AsNoTracking().FirstOrDefaultAsync(x => x.FmUid == fmUid, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyDictionary<long, FmCatalogClub>> GetByFmUidsAsync(
        IReadOnlyList<long> fmUids,
        CancellationToken cancellationToken)
    {
        if (fmUids.Count == 0)
            return new Dictionary<long, FmCatalogClub>();
        var rows = await _db.Clubs.AsNoTracking().Where(row => fmUids.Contains(row.FmUid)).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.FmUid, ToDomain);
    }

    public async Task<IReadOnlyList<FmCatalogClub>> SearchAsync(string? query, int take, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take, 1, 80);
        var source = _db.Clubs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var trimmed = query.Trim();
            if (long.TryParse(trimmed, CultureInfo.InvariantCulture, out var id))
                source = source.Where(row => row.FmUid == id);
            else
            {
                var needle = NameNormalizer.Normalize(trimmed);
                source = source.Where(row => row.NormalizedName.Contains(needle) || row.Name.Contains(trimmed));
            }
        }

        var rows = await source.Take(limit).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    public async Task<(int Inserted, int Updated)> UpsertManyAsync(
        IReadOnlyList<FmCatalogClub> clubs,
        CancellationToken cancellationToken)
    {
        var inserted = 0;
        var updated = 0;
        foreach (var chunk in clubs.Chunk(400))
        {
            var ids = chunk.Select(club => club.FmUid).ToList();
            var existing = await _db.Clubs.Where(row => ids.Contains(row.FmUid))
                .ToDictionaryAsync(row => row.FmUid, cancellationToken);
            foreach (var club in chunk)
            {
                if (existing.TryGetValue(club.FmUid, out var row))
                {
                    row.Name = club.Name;
                    row.NormalizedName = club.NormalizedName;
                    row.Country = club.Country;
                    row.City = club.City;
                    row.CompetitionName = club.CompetitionName;
                    row.CompetitionFmUid = club.CompetitionFmUid;
                    row.Source = club.Source;
                    row.SourceUrl = club.SourceUrl;
                    row.UpdatedAt = club.UpdatedAt;
                    row.LastSeenAt = club.LastSeenAt;
                    row.ImportBatchId = club.ImportBatchId;
                    updated++;
                }
                else
                {
                    _db.Clubs.Add(ToRow(club));
                    inserted++;
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
            _db.ChangeTracker.Clear();
        }

        return (inserted, updated);
    }

    private static FmCatalogClub ToDomain(FmClubRow row) =>
        new(
            row.FmUid,
            row.Name,
            row.NormalizedName,
            row.Country,
            row.City,
            row.CompetitionName,
            row.CompetitionFmUid,
            row.Source,
            row.SourceUrl,
            row.CreatedAt,
            row.UpdatedAt,
            row.LastSeenAt,
            row.ImportBatchId);

    private static FmClubRow ToRow(FmCatalogClub club) => new()
    {
        FmUid = club.FmUid,
        Name = club.Name,
        NormalizedName = club.NormalizedName,
        Country = club.Country,
        City = club.City,
        CompetitionName = club.CompetitionName,
        CompetitionFmUid = club.CompetitionFmUid,
        Source = club.Source,
        SourceUrl = club.SourceUrl,
        CreatedAt = club.CreatedAt,
        UpdatedAt = club.UpdatedAt,
        LastSeenAt = club.LastSeenAt,
        ImportBatchId = club.ImportBatchId
    };
}

public sealed class SqliteFmImportBatchStore : IFmImportBatchStore
{
    private readonly AppDbContext _db;

    public SqliteFmImportBatchStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<FmImportBatch?> GetAsync(Guid importId, CancellationToken cancellationToken)
    {
        var row = await _db.ImportBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ImportId == importId, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task UpsertAsync(FmImportBatch batch, CancellationToken cancellationToken)
    {
        var row = await _db.ImportBatches.FindAsync([batch.ImportId], cancellationToken);
        var mapped = ToRow(batch);
        if (row is null)
            _db.ImportBatches.Add(mapped);
        else
            _db.Entry(row).CurrentValues.SetValues(mapped);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static FmImportBatch ToDomain(FmImportBatchRow row) =>
        new(
            row.ImportId,
            row.Source,
            (FmEntityType)row.EntityType,
            (FmImportStatus)row.Status,
            row.StartedAt,
            row.CompletedAt,
            row.TotalRecords,
            row.ProcessedRecords,
            row.InsertedRecords,
            row.UpdatedRecords,
            row.SkippedRecords,
            row.FailedRecords,
            row.CheckpointOffset,
            row.ErrorMessage,
            row.FileName);

    private static FmImportBatchRow ToRow(FmImportBatch batch) => new()
    {
        ImportId = batch.ImportId,
        Source = batch.Source,
        EntityType = (int)batch.EntityType,
        Status = (int)batch.Status,
        StartedAt = batch.StartedAt,
        CompletedAt = batch.CompletedAt,
        TotalRecords = batch.TotalRecords,
        ProcessedRecords = batch.ProcessedRecords,
        InsertedRecords = batch.InsertedRecords,
        UpdatedRecords = batch.UpdatedRecords,
        SkippedRecords = batch.SkippedRecords,
        FailedRecords = batch.FailedRecords,
        CheckpointOffset = batch.CheckpointOffset,
        ErrorMessage = batch.ErrorMessage,
        FileName = batch.FileName
    };
}

public sealed class SqliteTransferSnapshotStore : ITransferSnapshotStore
{
    private readonly AppDbContext _db;

    public SqliteTransferSnapshotStore(AppDbContext db)
    {
        _db = db;
    }

    public Task<TransferSnapshotPage?> QueryPageAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        QueryAsync(source, team, league, player, dateFrom, dateTo, page, pageSize, unbounded: false, cancellationToken);

    public Task<TransferSnapshotPage?> QueryAllAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken) =>
        QueryAsync(source, team, league, player, dateFrom, dateTo, page: 1, pageSize: 0, unbounded: true, cancellationToken);

    private async Task<TransferSnapshotPage?> QueryAsync(
        string source,
        string? team,
        string? league,
        string? player,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int page,
        int pageSize,
        bool unbounded,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var header = connection.CreateCommand();
        header.CommandText = "SELECT DateFrom, DateTo, FetchedAt FROM transfer_snapshots WHERE Source = $source";
        Add(header, "$source", source);
        await using var reader = await header.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;
        var from = DateOnly.Parse(reader.GetString(0), CultureInfo.InvariantCulture);
        var to = DateOnly.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
        var fetchedAt = DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture);
        await reader.DisposeAsync();

        var where = new StringBuilder("Source = $source");
        var teamNorm = NameNormalizer.Normalize(team);
        var playerNorm = NameNormalizer.Normalize(player);
        var leagueNorm = NameNormalizer.Normalize(league);
        if (IsId(team))
            where.Append(" AND (FromId = $team OR ToId = $team)");
        else if (teamNorm.Length > 0)
            where.Append(" AND (FromNameNorm LIKE $team ESCAPE '\\' OR ToNameNorm LIKE $team ESCAPE '\\')");
        if (IsId(player))
            where.Append(" AND PlayerExternalId = $player");
        else if (playerNorm.Length > 0)
            where.Append(" AND PlayerNameNorm LIKE $player ESCAPE '\\'");
        if (IsId(league))
            where.Append(" AND LeagueId = $league");
        else if (leagueNorm.Length > 0)
            where.Append(" AND LeagueNameNorm LIKE $league ESCAPE '\\'");
        var windowFrom = dateFrom ?? from;
        var windowTo = dateTo ?? to;
        where.Append(" AND (TransferDate IS NULL OR (TransferDate >= $from AND TransferDate <= $to))");

        await using var count = connection.CreateCommand();
        count.CommandText = $"SELECT COUNT(*) FROM transfer_snapshot_items WHERE {where}";
        BindFilters(count, source, team, league, player, teamNorm, leagueNorm, playerNorm, windowFrom, windowTo);
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        var size = unbounded ? total : Math.Clamp(pageSize, 1, 80);
        var pageCount = total == 0 ? 0 : (int)Math.Ceiling(total / (double)Math.Max(1, size));
        var safePage = Math.Clamp(page, 1, Math.Max(1, pageCount));

        await using var rows = connection.CreateCommand();
        rows.CommandText =
            $"""
            SELECT TransferDate, PlayerName, PlayerExternalId, FromName, FromId, ToName, ToId,
                   LeagueName, LeagueId, Type, FeeEur, FeeText
            FROM transfer_snapshot_items
            WHERE {where}
            ORDER BY TransferDate DESC, RowId
            {(unbounded ? "" : "LIMIT $limit OFFSET $offset")}
            """;
        BindFilters(rows, source, team, league, player, teamNorm, leagueNorm, playerNorm, windowFrom, windowTo);
        if (!unbounded)
        {
            Add(rows, "$limit", size.ToString(CultureInfo.InvariantCulture));
            Add(rows, "$offset", ((safePage - 1) * size).ToString(CultureInfo.InvariantCulture));
        }
        var items = new List<ExternalTransfer>();
        await using var body = await rows.ExecuteReaderAsync(cancellationToken);
        while (await body.ReadAsync(cancellationToken))
        {
            items.Add(new ExternalTransfer(
                source,
                body.GetString(2),
                body.GetString(1),
                body.IsDBNull(0) ? null : DateOnly.Parse(body.GetString(0), CultureInfo.InvariantCulture),
                body.IsDBNull(9) ? null : body.GetString(9),
                ReadClub(source, body, 4, 3),
                ReadClub(source, body, 6, 5),
                body.IsDBNull(8) ? null : body.GetString(8),
                body.IsDBNull(7) ? null : body.GetString(7),
                body.IsDBNull(10) ? null : body.GetInt64(10),
                body.IsDBNull(11) ? null : body.GetString(11)));
        }

        return new TransferSnapshotPage(from, to, fetchedAt, total, items);
    }

    public async Task SaveAsync(TransferSnapshot snapshot, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var header = connection.CreateCommand();
        header.Transaction = transaction;
        header.CommandText =
            """
            INSERT INTO transfer_snapshots (Source, DateFrom, DateTo, FetchedAt, Payload)
            VALUES ($source, $from, $to, $at, '')
            ON CONFLICT(Source) DO UPDATE SET
                DateFrom = excluded.DateFrom,
                DateTo = excluded.DateTo,
                FetchedAt = excluded.FetchedAt,
                Payload = ''
            """;
        Add(header, "$source", snapshot.Source);
        Add(header, "$from", snapshot.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(header, "$to", snapshot.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(header, "$at", snapshot.FetchedAt.ToString("O", CultureInfo.InvariantCulture));
        await header.ExecuteNonQueryAsync(cancellationToken);

        await using var clear = connection.CreateCommand();
        clear.Transaction = transaction;
        clear.CommandText = "DELETE FROM transfer_snapshot_items WHERE Source = $source";
        Add(clear, "$source", snapshot.Source);
        await clear.ExecuteNonQueryAsync(cancellationToken);

        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText =
            """
            INSERT INTO transfer_snapshot_items (
                Source, RowId, TransferDate, PlayerName, PlayerNameNorm, PlayerExternalId,
                FromName, FromNameNorm, FromId, ToName, ToNameNorm, ToId,
                LeagueName, LeagueNameNorm, LeagueId, Type, FeeEur, FeeText)
            VALUES (
                $source, $row, $date, $player, $playerNorm, $playerId,
                $fromName, $fromNorm, $fromId, $toName, $toNorm, $toId,
                $league, $leagueNorm, $leagueId, $type, $feeEur, $fee)
            """;
        for (var index = 0; index < snapshot.Items.Count; index++)
        {
            var item = snapshot.Items[index];
            insert.Parameters.Clear();
            Add(insert, "$source", snapshot.Source);
            Add(insert, "$row", index.ToString(CultureInfo.InvariantCulture));
            Add(insert, "$date", item.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Add(insert, "$player", item.PlayerName);
            Add(insert, "$playerNorm", NameNormalizer.Normalize(item.PlayerName));
            Add(insert, "$playerId", item.PlayerExternalId);
            Add(insert, "$fromName", item.From?.Name);
            Add(insert, "$fromNorm", NameNormalizer.Normalize(item.From?.Name));
            Add(insert, "$fromId", item.From?.ExternalId);
            Add(insert, "$toName", item.To?.Name);
            Add(insert, "$toNorm", NameNormalizer.Normalize(item.To?.Name));
            Add(insert, "$toId", item.To?.ExternalId);
            Add(insert, "$league", item.LeagueName);
            Add(insert, "$leagueNorm", NameNormalizer.Normalize(item.LeagueName));
            Add(insert, "$leagueId", item.LeagueId);
            Add(insert, "$type", item.Type);
            Add(insert, "$feeEur", item.FeeEur?.ToString(CultureInfo.InvariantCulture));
            Add(insert, "$fee", item.FeeText);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<System.Data.Common.DbConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static void BindFilters(
        System.Data.Common.DbCommand command,
        string source,
        string? team,
        string? league,
        string? player,
        string teamNorm,
        string leagueNorm,
        string playerNorm,
        DateOnly from,
        DateOnly to)
    {
        Add(command, "$source", source);
        Add(command, "$team", IsId(team) ? team!.Trim() : Like(teamNorm));
        Add(command, "$player", IsId(player) ? player!.Trim() : Like(playerNorm));
        Add(command, "$league", IsId(league) ? league!.Trim() : Like(leagueNorm));
        Add(command, "$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(command, "$to", to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static ExternalClub? ReadClub(string source, System.Data.Common.DbDataReader reader, int idOrdinal, int nameOrdinal)
    {
        var name = reader.IsDBNull(nameOrdinal) ? null : reader.GetString(nameOrdinal);
        var id = reader.IsDBNull(idOrdinal) ? null : reader.GetString(idOrdinal);
        if (name is null && id is null)
            return null;
        return new ExternalClub(source, id ?? name!, name ?? id!);
    }

    private static bool IsId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        foreach (var ch in value.Trim())
        {
            if (!char.IsAsciiDigit(ch))
                return false;
        }

        return true;
    }

    private static string Like(string normalized) =>
        "%" + normalized.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    private static void Add(System.Data.Common.DbCommand command, string name, string? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = (object?)value ?? DBNull.Value;
        command.Parameters.Add(parameter);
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
