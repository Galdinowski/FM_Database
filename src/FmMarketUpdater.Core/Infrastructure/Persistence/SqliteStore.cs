using System.Data;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<PlayerIdentityRow> Identities => Set<PlayerIdentityRow>();
    public DbSet<FmPlayerRow> Players => Set<FmPlayerRow>();
    public DbSet<FmClubRow> Clubs => Set<FmClubRow>();
    public DbSet<FmImportBatchRow> ImportBatches => Set<FmImportBatchRow>();
    public DbSet<PlayerMatchRow> Matches => Set<PlayerMatchRow>();
    public DbSet<HttpCacheRow> HttpCache => Set<HttpCacheRow>();
    public DbSet<SyncCursorRow> SyncCursors => Set<SyncCursorRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlayerIdentityRow>(entity =>
        {
            entity.ToTable("player_identities");
            entity.HasKey(x => new { x.Source, x.ExternalPlayerId });
            entity.Property(x => x.Source).HasMaxLength(40);
            entity.Property(x => x.ExternalPlayerId).HasMaxLength(80);
            entity.Property(x => x.DisplayName).HasMaxLength(200);
        });

        modelBuilder.Entity<FmPlayerRow>(entity =>
        {
            entity.ToTable("fm_players");
            entity.HasKey(x => x.ShortId);
            entity.Property(x => x.Name).HasMaxLength(200);
            entity.Property(x => x.NormalizedName).HasMaxLength(200);
            entity.Property(x => x.Nationality).HasMaxLength(80);
            entity.Property(x => x.Position).HasMaxLength(40);
            entity.Property(x => x.ClubName).HasMaxLength(200);
            entity.Property(x => x.Source).HasMaxLength(40);
            entity.Property(x => x.SourceUrl).HasMaxLength(400);
            entity.HasIndex(x => x.NormalizedName);
        });

        modelBuilder.Entity<FmClubRow>(entity =>
        {
            entity.ToTable("fm_clubs");
            entity.HasKey(x => x.FmUid);
            entity.Property(x => x.Name).HasMaxLength(200);
            entity.Property(x => x.NormalizedName).HasMaxLength(200);
            entity.Property(x => x.Country).HasMaxLength(80);
            entity.Property(x => x.City).HasMaxLength(80);
            entity.Property(x => x.CompetitionName).HasMaxLength(200);
            entity.Property(x => x.Source).HasMaxLength(40);
            entity.Property(x => x.SourceUrl).HasMaxLength(400);
            entity.HasIndex(x => x.NormalizedName);
        });

        modelBuilder.Entity<FmImportBatchRow>(entity =>
        {
            entity.ToTable("fm_import_batches");
            entity.HasKey(x => x.ImportId);
            entity.Property(x => x.Source).HasMaxLength(40);
            entity.Property(x => x.FileName).HasMaxLength(260);
            entity.Property(x => x.ErrorMessage).HasMaxLength(1000);
        });

        modelBuilder.Entity<PlayerMatchRow>(entity =>
        {
            entity.ToTable("player_matches");
            entity.HasKey(x => x.MatchKey);
            entity.Property(x => x.MatchKey).HasMaxLength(240);
            entity.HasIndex(x => new { x.Source, x.Status });
            entity.HasIndex(x => new { x.ScopeKind, x.ScopeId });
        });

        modelBuilder.Entity<HttpCacheRow>(entity =>
        {
            entity.ToTable("http_cache");
            entity.HasKey(x => new { x.Provider, x.CacheKey });
            entity.Property(x => x.Provider).HasMaxLength(40);
            entity.Property(x => x.CacheKey).HasMaxLength(400);
        });

        modelBuilder.Entity<SyncCursorRow>(entity =>
        {
            entity.ToTable("sync_cursors");
            entity.HasKey(x => new { x.Source, x.ScopeKind, x.ScopeId });
            entity.Property(x => x.Source).HasMaxLength(40);
            entity.Property(x => x.ScopeKind).HasMaxLength(20);
            entity.Property(x => x.ScopeId).HasMaxLength(80);
        });
    }
}

public sealed class PlayerIdentityRow
{
    public string Source { get; set; } = FootballSources.ApiFootball;
    public string ExternalPlayerId { get; set; } = "";
    public long FmPlayerShortId { get; set; }
    public string? DisplayName { get; set; }
}

public sealed class FmPlayerRow
{
    public long ShortId { get; set; }
    public string Name { get; set; } = "";
    public string? BirthDate { get; set; }
    public string? Nationality { get; set; }
    public long? ClubShortId { get; set; }
    public string? Position { get; set; }
    public string? NormalizedName { get; set; }
    public string? ClubName { get; set; }
    public string? Source { get; set; }
    public string? SourceUrl { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public Guid? ImportBatchId { get; set; }
}

public sealed class FmClubRow
{
    public long FmUid { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string? Country { get; set; }
    public string? City { get; set; }
    public string? CompetitionName { get; set; }
    public long? CompetitionFmUid { get; set; }
    public string Source { get; set; } = FootballSources.Fmme;
    public string? SourceUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public Guid? ImportBatchId { get; set; }
}

public sealed class FmImportBatchRow
{
    public Guid ImportId { get; set; }
    public string Source { get; set; } = "";
    public int EntityType { get; set; }
    public int Status { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int TotalRecords { get; set; }
    public int ProcessedRecords { get; set; }
    public int InsertedRecords { get; set; }
    public int UpdatedRecords { get; set; }
    public int SkippedRecords { get; set; }
    public int FailedRecords { get; set; }
    public int CheckpointOffset { get; set; }
    public string? ErrorMessage { get; set; }
    public string? FileName { get; set; }
}

public sealed class PlayerMatchRow
{
    public string MatchKey { get; set; } = "";
    public string Source { get; set; } = "";
    public string ExternalPlayerId { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public string? TransferDate { get; set; }
    public string? TransferType { get; set; }
    public string? FromApiId { get; set; }
    public string? FromApiName { get; set; }
    public string? ToApiId { get; set; }
    public string? ToApiName { get; set; }
    public long? FromFmShortId { get; set; }
    public string? FromFmName { get; set; }
    public long? ToFmShortId { get; set; }
    public string? ToFmName { get; set; }
    public long? FmPlayerShortId { get; set; }
    public string? FmPlayerName { get; set; }
    public int Score { get; set; }
    public int Status { get; set; }
    public string FactorsJson { get; set; } = "[]";
    public string CandidatesJson { get; set; } = "[]";
    public string? BirthDate { get; set; }
    public string? Nationality { get; set; }
    public string? ScopeKind { get; set; }
    public string? ScopeId { get; set; }
    public string UpdatedAt { get; set; } = "";
}

public sealed class HttpCacheRow
{
    public string Provider { get; set; } = "";
    public string CacheKey { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class SyncCursorRow
{
    public string Source { get; set; } = "";
    public string ScopeKind { get; set; } = "";
    public string ScopeId { get; set; } = "";
    public DateTimeOffset LastSyncAt { get; set; }
}

public static class AppSchema
{
    public static void Ensure(AppDbContext db)
    {
        db.Database.EnsureCreated();
        MigrateLegacyIdentities(db);
        using var command = db.Database.GetDbConnection().CreateCommand();
        var openedHere = db.Database.GetDbConnection().State != ConnectionState.Open;
        if (openedHere)
            db.Database.OpenConnection();
        try
        {
            command.CommandText =
                """
                CREATE TABLE IF NOT EXISTS fm_players (
                    ShortId INTEGER NOT NULL PRIMARY KEY,
                    Name TEXT NOT NULL,
                    BirthDate TEXT,
                    Nationality TEXT,
                    ClubShortId INTEGER,
                    Position TEXT,
                    NormalizedName TEXT,
                    ClubName TEXT,
                    Source TEXT,
                    SourceUrl TEXT,
                    CreatedAt TEXT,
                    UpdatedAt TEXT,
                    LastSeenAt TEXT,
                    ImportBatchId TEXT
                );
                CREATE TABLE IF NOT EXISTS fm_clubs (
                    FmUid INTEGER NOT NULL PRIMARY KEY,
                    Name TEXT NOT NULL,
                    NormalizedName TEXT NOT NULL,
                    Country TEXT,
                    City TEXT,
                    CompetitionName TEXT,
                    CompetitionFmUid INTEGER,
                    Source TEXT NOT NULL,
                    SourceUrl TEXT,
                    CreatedAt TEXT NOT NULL,
                    UpdatedAt TEXT NOT NULL,
                    LastSeenAt TEXT NOT NULL,
                    ImportBatchId TEXT
                );
                CREATE TABLE IF NOT EXISTS fm_import_batches (
                    ImportId TEXT NOT NULL PRIMARY KEY,
                    Source TEXT NOT NULL,
                    EntityType INTEGER NOT NULL,
                    Status INTEGER NOT NULL,
                    StartedAt TEXT NOT NULL,
                    CompletedAt TEXT,
                    TotalRecords INTEGER NOT NULL,
                    ProcessedRecords INTEGER NOT NULL,
                    InsertedRecords INTEGER NOT NULL,
                    UpdatedRecords INTEGER NOT NULL,
                    SkippedRecords INTEGER NOT NULL,
                    FailedRecords INTEGER NOT NULL,
                    CheckpointOffset INTEGER NOT NULL,
                    ErrorMessage TEXT,
                    FileName TEXT
                );
                CREATE TABLE IF NOT EXISTS player_matches (
                    MatchKey TEXT NOT NULL PRIMARY KEY,
                    Source TEXT NOT NULL,
                    ExternalPlayerId TEXT NOT NULL,
                    PlayerName TEXT NOT NULL,
                    TransferDate TEXT,
                    TransferType TEXT,
                    FromApiId TEXT,
                    FromApiName TEXT,
                    ToApiId TEXT,
                    ToApiName TEXT,
                    FromFmShortId INTEGER,
                    FromFmName TEXT,
                    ToFmShortId INTEGER,
                    ToFmName TEXT,
                    FmPlayerShortId INTEGER,
                    FmPlayerName TEXT,
                    Score INTEGER NOT NULL,
                    Status INTEGER NOT NULL,
                    FactorsJson TEXT NOT NULL,
                    CandidatesJson TEXT NOT NULL,
                    BirthDate TEXT,
                    Nationality TEXT,
                    ScopeKind TEXT,
                    ScopeId TEXT,
                    UpdatedAt TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS http_cache (
                    Provider TEXT NOT NULL,
                    CacheKey TEXT NOT NULL,
                    Body TEXT NOT NULL,
                    ExpiresAt TEXT NOT NULL,
                    PRIMARY KEY (Provider, CacheKey)
                );
                CREATE TABLE IF NOT EXISTS sync_cursors (
                    Source TEXT NOT NULL,
                    ScopeKind TEXT NOT NULL,
                    ScopeId TEXT NOT NULL,
                    LastSyncAt TEXT NOT NULL,
                    PRIMARY KEY (Source, ScopeKind, ScopeId)
                );
                CREATE TABLE IF NOT EXISTS transfer_snapshots (
                    Source TEXT NOT NULL PRIMARY KEY,
                    DateFrom TEXT NOT NULL,
                    DateTo TEXT NOT NULL,
                    FetchedAt TEXT NOT NULL,
                    Payload TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS transfer_snapshot_items (
                    Source TEXT NOT NULL,
                    RowId INTEGER NOT NULL,
                    TransferDate TEXT,
                    PlayerName TEXT NOT NULL,
                    PlayerNameNorm TEXT NOT NULL,
                    PlayerExternalId TEXT NOT NULL,
                    FromName TEXT,
                    FromNameNorm TEXT NOT NULL,
                    FromId TEXT,
                    ToName TEXT,
                    ToNameNorm TEXT NOT NULL,
                    ToId TEXT,
                    LeagueName TEXT,
                    LeagueNameNorm TEXT NOT NULL,
                    LeagueId TEXT,
                    Type TEXT,
                    FeeEur INTEGER,
                    FeeText TEXT,
                    PRIMARY KEY (Source, RowId)
                );
                CREATE INDEX IF NOT EXISTS ix_snapshot_items_date ON transfer_snapshot_items (Source, TransferDate);
                """;
            command.ExecuteNonQuery();
            EnsurePlayerCatalogColumns(command);
            command.CommandText =
                """
                CREATE INDEX IF NOT EXISTS ix_fm_players_normalized_name ON fm_players (NormalizedName);
                CREATE INDEX IF NOT EXISTS ix_fm_clubs_normalized_name ON fm_clubs (NormalizedName);
                CREATE INDEX IF NOT EXISTS ix_player_matches_source_status ON player_matches (Source, Status);
                CREATE INDEX IF NOT EXISTS ix_player_matches_scope ON player_matches (ScopeKind, ScopeId);
                """;
            command.ExecuteNonQuery();
            EnsurePublishedWindow(command);
            EnsureSavedDatabases(command);
        }
        finally
        {
            if (openedHere)
                db.Database.CloseConnection();
        }
    }

    private static void EnsurePublishedWindow(IDbCommand command)
    {
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS window_slots (
                Kind TEXT NOT NULL PRIMARY KEY,
                DateFrom TEXT,
                DateTo TEXT,
                MarkerAt TEXT,
                NextOffset INTEGER NOT NULL DEFAULT 0,
                PagesStored INTEGER NOT NULL DEFAULT 0,
                PayloadComplete INTEGER NOT NULL DEFAULT 0,
                PauseReason TEXT,
                Xml TEXT,
                ExportableCount INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS window_rows (
                Kind TEXT NOT NULL,
                RowId INTEGER NOT NULL,
                TransferDate TEXT,
                PlayerName TEXT NOT NULL,
                PlayerNameNorm TEXT NOT NULL,
                PlayerExternalId TEXT NOT NULL,
                FromName TEXT,
                FromNameNorm TEXT NOT NULL,
                FromId TEXT,
                ToName TEXT,
                ToNameNorm TEXT NOT NULL,
                ToId TEXT,
                LeagueName TEXT,
                LeagueNameNorm TEXT NOT NULL,
                LeagueId TEXT,
                Type TEXT,
                FeeEur INTEGER,
                FeeText TEXT,
                Status TEXT,
                InXml INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (Kind, RowId)
            );
            CREATE INDEX IF NOT EXISTS ix_window_rows_player ON window_rows (Kind, PlayerNameNorm);
            CREATE TABLE IF NOT EXISTS saved_reviews (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Label TEXT NOT NULL,
                DateFrom TEXT NOT NULL,
                DateTo TEXT NOT NULL,
                Team TEXT,
                League TEXT,
                Player TEXT,
                XmlCount INTEGER NOT NULL,
                IncompleteCount INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS saved_review_rows (
                ReviewId INTEGER NOT NULL,
                RowId INTEGER NOT NULL,
                Lane TEXT NOT NULL,
                TransferDate TEXT,
                PlayerName TEXT NOT NULL,
                PlayerExternalId TEXT NOT NULL,
                FromName TEXT,
                FromId TEXT,
                ToName TEXT,
                ToId TEXT,
                LeagueName TEXT,
                LeagueId TEXT,
                Type TEXT,
                FeeEur INTEGER,
                FeeText TEXT,
                PRIMARY KEY (ReviewId, RowId)
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void EnsureSavedDatabases(IDbCommand command)
    {
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS saved_databases (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Label TEXT NOT NULL,
                FileVersion TEXT NOT NULL,
                ProductVersion TEXT NOT NULL,
                Sha256 TEXT NOT NULL,
                PersonCount INTEGER NOT NULL,
                PlayerCount INTEGER NOT NULL,
                ClubCount INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS saved_database_players (
                DatabaseId INTEGER NOT NULL,
                RowId INTEGER NOT NULL,
                Uid INTEGER NOT NULL,
                FirstName TEXT NOT NULL,
                LastName TEXT NOT NULL,
                Type TEXT NOT NULL,
                CommonName TEXT NOT NULL,
                ClubUid INTEGER NOT NULL,
                PRIMARY KEY (DatabaseId, RowId)
            );
            CREATE TABLE IF NOT EXISTS saved_database_clubs (
                DatabaseId INTEGER NOT NULL,
                RowId INTEGER NOT NULL,
                Uid INTEGER NOT NULL,
                FullName TEXT NOT NULL,
                ShortName TEXT NOT NULL,
                Reputation INTEGER NOT NULL,
                Women INTEGER NOT NULL,
                PRIMARY KEY (DatabaseId, RowId)
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void EnsurePlayerCatalogColumns(IDbCommand command)
    {
        EnsureColumn(command, "fm_players", "NormalizedName", "TEXT");
        EnsureColumn(command, "fm_players", "ClubName", "TEXT");
        EnsureColumn(command, "fm_players", "Source", "TEXT");
        EnsureColumn(command, "fm_players", "SourceUrl", "TEXT");
        EnsureColumn(command, "fm_players", "CreatedAt", "TEXT");
        EnsureColumn(command, "fm_players", "UpdatedAt", "TEXT");
        EnsureColumn(command, "fm_players", "LastSeenAt", "TEXT");
        EnsureColumn(command, "fm_players", "ImportBatchId", "TEXT");
    }

    private static void EnsureColumn(IDbCommand command, string table, string column, string definition)
    {
        command.CommandText = $"PRAGMA table_info({table})";
        using var reader = command.ExecuteReader();
        var exists = false;
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                exists = true;
                break;
            }
        }

        reader.Dispose();
        if (exists)
            return;
        command.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        command.ExecuteNonQuery();
    }

    private static void MigrateLegacyIdentities(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
            connection.Open();

        try
        {
            using var inspect = connection.CreateCommand();
            inspect.CommandText = "PRAGMA table_info(player_identities)";
            using var reader = inspect.ExecuteReader();
            var columns = new List<string>();
            while (reader.Read())
                columns.Add(reader.GetString(1));
            reader.Dispose();

            if (columns.Count == 0 ||
                columns.Exists(c => c.Equals("Source", StringComparison.OrdinalIgnoreCase)) ||
                !columns.Exists(c => c.Equals("ApiFootballPlayerId", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            using var tx = connection.BeginTransaction();
            using (var migrate = connection.CreateCommand())
            {
                migrate.Transaction = tx;
                migrate.CommandText =
                    """
                    CREATE TABLE player_identities_v2 (
                        Source TEXT NOT NULL,
                        ExternalPlayerId TEXT NOT NULL,
                        FmPlayerShortId INTEGER NOT NULL,
                        DisplayName TEXT,
                        PRIMARY KEY (Source, ExternalPlayerId)
                    );
                    INSERT INTO player_identities_v2 (Source, ExternalPlayerId, FmPlayerShortId, DisplayName)
                    SELECT 'api-football', CAST(ApiFootballPlayerId AS TEXT), FmPlayerShortId, DisplayName
                    FROM player_identities;
                    DROP TABLE player_identities;
                    ALTER TABLE player_identities_v2 RENAME TO player_identities;
                    """;
                migrate.ExecuteNonQuery();
            }

            tx.Commit();
        }
        finally
        {
            if (openedHere)
                connection.Close();
        }
    }
}

public static class PlayerIdentitySchema
{
    public static void Ensure(AppDbContext db) => AppSchema.Ensure(db);
}

public sealed class SqlitePlayerIdentityStore : IPlayerIdentityStore
{
    private readonly AppDbContext _db;

    public SqlitePlayerIdentityStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<PlayerIdentity?> GetAsync(string source, string externalPlayerId, CancellationToken cancellationToken)
    {
        var row = await _db.Identities.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Source == source && x.ExternalPlayerId == externalPlayerId,
                cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<IReadOnlyList<PlayerIdentity>> GetAllAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.Identities.AsNoTracking().ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    public async Task UpsertAsync(PlayerIdentity identity, CancellationToken cancellationToken)
    {
        var row = await _db.Identities.FindAsync([identity.Source, identity.ExternalPlayerId], cancellationToken);
        if (row is null)
        {
            _db.Identities.Add(new PlayerIdentityRow
            {
                Source = identity.Source,
                ExternalPlayerId = identity.ExternalPlayerId,
                FmPlayerShortId = identity.FmPlayerShortId,
                DisplayName = identity.DisplayName
            });
        }
        else
        {
            row.FmPlayerShortId = identity.FmPlayerShortId;
            row.DisplayName = identity.DisplayName;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(string source, string externalPlayerId, CancellationToken cancellationToken)
    {
        var row = await _db.Identities.FindAsync([source, externalPlayerId], cancellationToken);
        if (row is null)
            return false;
        _db.Identities.Remove(row);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static PlayerIdentity ToDomain(PlayerIdentityRow row) =>
        new(row.Source, row.ExternalPlayerId, row.FmPlayerShortId, row.DisplayName);
}
