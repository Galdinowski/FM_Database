namespace FmMarketUpdater.Core.Application;

public sealed record SavedDatabase(
    long Id,
    string Label,
    string FileVersion,
    string ProductVersion,
    string Sha256,
    int PersonCount,
    int PlayerCount,
    int ClubCount,
    DateTimeOffset CreatedAt);

public sealed record SavedDatabaseSnapshot(SavedDatabase Database, FmLiveDatabaseSnapshot Snapshot);

public sealed record DatabaseBrowsePlayer(
    long Uid,
    string LongUid,
    string Name,
    string CommonName,
    string Kind,
    long ClubUid,
    string ClubLongUid,
    string? Club,
    string? ClubShort);

public sealed record DatabaseBrowseClub(
    long Uid,
    string LongUid,
    string Name,
    string ShortName,
    int Reputation,
    bool Women);

public sealed record DatabaseBrowsePage(
    long Id,
    string Label,
    int PlayerCount,
    int ClubCount,
    string Kind,
    int Total,
    int Page,
    int PageSize,
    int PageCount,
    IReadOnlyList<DatabaseBrowsePlayer> Players,
    IReadOnlyList<DatabaseBrowseClub> Clubs);

public interface ISavedDatabaseStore
{
    Task<int> CountAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SavedDatabase>> ListAsync(CancellationToken cancellationToken);
    Task<SavedDatabaseSnapshot?> ReadAsync(long id, CancellationToken cancellationToken);
    Task<SavedDatabase> InsertAsync(SavedDatabase database, FmLiveDatabaseSnapshot snapshot, CancellationToken cancellationToken);
    Task<DatabaseBrowsePage> BrowseAsync(long id, string kind, string? query, int page, int pageSize, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

public interface ISavedDatabaseArchive
{
    Task<IReadOnlyList<SavedDatabase>> ListAsync(CancellationToken cancellationToken);
    Task<SavedDatabase> ExtractAsync(CancellationToken cancellationToken);
    Task<SavedDatabaseSnapshot> OpenAsync(long? databaseId, CancellationToken cancellationToken);
    Task<DatabaseBrowsePage> BrowseAsync(long id, string kind, string? query, int page, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

public sealed class SavedDatabaseArchive : ISavedDatabaseArchive
{
    public const int MaxSaved = 5;

    private readonly ISavedDatabaseStore _store;
    private readonly IFmLiveDatabase _live;

    public SavedDatabaseArchive(ISavedDatabaseStore store, IFmLiveDatabase live)
    {
        _store = store;
        _live = live;
    }

    public Task<IReadOnlyList<SavedDatabase>> ListAsync(CancellationToken cancellationToken) =>
        _store.ListAsync(cancellationToken);

    public async Task<SavedDatabase> ExtractAsync(CancellationToken cancellationToken)
    {
        if (await _store.CountAsync(cancellationToken) >= MaxSaved)
            throw new InvalidOperationException("Já há 5 databases salvas. Apague uma para extrair outra.");

        var snapshot = await _live.ReadAsync(cancellationToken);
        return await SaveAsync(snapshot, cancellationToken);
    }

    public async Task<SavedDatabaseSnapshot> OpenAsync(long? databaseId, CancellationToken cancellationToken)
    {
        if (databaseId is long id)
        {
            return await _store.ReadAsync(id, cancellationToken)
                ?? throw new InvalidOperationException("Database salva não encontrada.");
        }

        var snapshot = await _live.ReadAsync(cancellationToken);
        if (await _store.CountAsync(cancellationToken) > 0)
        {
            return new SavedDatabaseSnapshot(
                new SavedDatabase(
                    0,
                    "Jogo aberto",
                    snapshot.FileVersion,
                    snapshot.ProductVersion,
                    snapshot.Sha256,
                    snapshot.PersonCount,
                    snapshot.Players.Count,
                    snapshot.Clubs.Count,
                    DateTimeOffset.UtcNow),
                snapshot);
        }

        var saved = await SaveAsync(snapshot, cancellationToken);
        return new SavedDatabaseSnapshot(saved, snapshot);
    }

    public Task<DatabaseBrowsePage> BrowseAsync(long id, string kind, string? query, int page, CancellationToken cancellationToken)
    {
        var selected = kind.Trim().ToLowerInvariant();
        if (selected is not ("players" or "clubs"))
            throw new ArgumentException("kind deve ser players ou clubs.");
        return _store.BrowseAsync(id, selected, query, page, 40, cancellationToken);
    }

    private async Task<SavedDatabase> SaveAsync(FmLiveDatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var created = DateTimeOffset.UtcNow;
        var database = new SavedDatabase(
            0,
            Label(snapshot, created),
            snapshot.FileVersion,
            snapshot.ProductVersion,
            snapshot.Sha256,
            snapshot.PersonCount,
            snapshot.Players.Count,
            snapshot.Clubs.Count,
            created);
        return await _store.InsertAsync(database, snapshot, cancellationToken);
    }

    public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
        _store.DeleteAsync(id, cancellationToken);

    internal static string Label(FmLiveDatabaseSnapshot snapshot, DateTimeOffset created)
    {
        var named = snapshot.Players.Count(DatabaseMapJoiner.IsNamedActual);
        var version = string.IsNullOrWhiteSpace(snapshot.FileVersion) ? snapshot.ProductVersion : snapshot.FileVersion;
        if (string.IsNullOrWhiteSpace(version))
            version = "fm.exe";
        var local = created.ToLocalTime();
        var players = named == 1 ? "jogador" : "jogadores";
        var clubs = snapshot.Clubs.Count == 1 ? "clube" : "clubes";
        return $"{version} · {local:dd/MM/yyyy HH:mm} · {named} {players} · {snapshot.Clubs.Count} {clubs}";
    }
}
