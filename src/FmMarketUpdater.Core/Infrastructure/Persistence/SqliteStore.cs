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
    }
}

public sealed class PlayerIdentityRow
{
    public string Source { get; set; } = FootballSources.ApiFootball;
    public string ExternalPlayerId { get; set; } = "";
    public long FmPlayerShortId { get; set; }
    public string? DisplayName { get; set; }
}

public static class PlayerIdentitySchema
{
    public static void Ensure(AppDbContext db)
    {
        db.Database.EnsureCreated();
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

    private static PlayerIdentity ToDomain(PlayerIdentityRow row) =>
        new(row.Source, row.ExternalPlayerId, row.FmPlayerShortId, row.DisplayName);
}
