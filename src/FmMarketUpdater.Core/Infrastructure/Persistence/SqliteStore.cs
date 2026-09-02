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
            entity.HasKey(x => x.ApiFootballPlayerId);
            entity.Property(x => x.DisplayName).HasMaxLength(200);
        });
    }
}

public sealed class PlayerIdentityRow
{
    public int ApiFootballPlayerId { get; set; }
    public long FmPlayerShortId { get; set; }
    public string? DisplayName { get; set; }
}

public sealed class SqlitePlayerIdentityStore : IPlayerIdentityStore
{
    private readonly AppDbContext _db;

    public SqlitePlayerIdentityStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<PlayerIdentity?> GetByApiIdAsync(int apiFootballPlayerId, CancellationToken cancellationToken)
    {
        var row = await _db.Identities.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ApiFootballPlayerId == apiFootballPlayerId, cancellationToken);
        return row is null
            ? null
            : new PlayerIdentity(row.ApiFootballPlayerId, row.FmPlayerShortId, row.DisplayName);
    }

    public async Task<IReadOnlyList<PlayerIdentity>> GetAllAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.Identities.AsNoTracking().ToListAsync(cancellationToken);
        return rows.ConvertAll(x => new PlayerIdentity(x.ApiFootballPlayerId, x.FmPlayerShortId, x.DisplayName));
    }

    public async Task UpsertAsync(PlayerIdentity identity, CancellationToken cancellationToken)
    {
        var row = await _db.Identities.FindAsync([identity.ApiFootballPlayerId], cancellationToken);
        if (row is null)
        {
            _db.Identities.Add(new PlayerIdentityRow
            {
                ApiFootballPlayerId = identity.ApiFootballPlayerId,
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
}
