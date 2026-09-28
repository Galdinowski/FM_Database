using System.Data;
using System.Data.Common;
using System.Globalization;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class SqliteSavedDatabaseStore : ISavedDatabaseStore
{
    private readonly AppDbContext _db;

    public SqliteSavedDatabaseStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM saved_databases";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<SavedDatabase>> ListAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Label, FileVersion, ProductVersion, Sha256, PersonCount, PlayerCount, ClubCount, CreatedAt
            FROM saved_databases
            ORDER BY Id DESC
            """;
        var list = new List<SavedDatabase>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(ReadHeader(reader));
        return list;
    }

    public async Task<DatabaseBrowsePage> BrowseAsync(
        long id,
        string kind,
        string? query,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        var header = await ReadHeaderAsync(connection, id, cancellationToken)
            ?? throw new InvalidOperationException("Database salva não encontrada.");
        var clubs = await ReadClubViewsAsync(connection, id, cancellationToken);
        var size = Math.Clamp(pageSize, 1, 100);
        var needle = NameNormalizer.Normalize(query);
        long? number = long.TryParse(query?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

        if (kind == "clubs")
        {
            var matched = clubs
                .Where(club => Hits(club.Uid, club.Name, club.ShortName, null, null, 0, needle, number))
                .OrderBy(club => club.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(club => club.Uid)
                .ToList();
            return Slice(header, "clubs", matched.Count, page, size, matched, []);
        }

        var byClub = clubs.GroupBy(club => club.Uid).ToDictionary(group => group.Key, group => group.First());
        var players = await ReadPlayerViewsAsync(connection, id, byClub, cancellationToken);
        var found = players
            .Where(player => Hits(player.Uid, player.Name, player.CommonName, player.Club, player.ClubShort, player.ClubUid, needle, number))
            .OrderBy(player => player.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(player => player.Uid)
            .ToList();
        return Slice(header, "players", found.Count, page, size, [], found);
    }

    public async Task<SavedDatabaseSnapshot?> ReadAsync(long id, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        var database = await ReadHeaderAsync(connection, id, cancellationToken);
        if (database is null)
            return null;

        var players = await ReadPlayersAsync(connection, id, database.PlayerCount, cancellationToken);
        var clubs = await ReadClubsAsync(connection, id, database.ClubCount, cancellationToken);

        return new SavedDatabaseSnapshot(
            database,
            new FmLiveDatabaseSnapshot(
                database.FileVersion,
                database.ProductVersion,
                database.Sha256,
                database.PersonCount,
                players,
                clubs));
    }

    public async Task<SavedDatabase> InsertAsync(
        SavedDatabase database,
        FmLiveDatabaseSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandTimeout = 300;
        insert.CommandText =
            """
            INSERT INTO saved_databases (
                Label, FileVersion, ProductVersion, Sha256, PersonCount, PlayerCount, ClubCount, CreatedAt)
            VALUES (
                $label, $file, $product, $sha, $persons, $players, $clubs, $at)
            """;
        Add(insert, "$label", database.Label);
        Add(insert, "$file", database.FileVersion);
        Add(insert, "$product", database.ProductVersion);
        Add(insert, "$sha", database.Sha256);
        Add(insert, "$persons", database.PersonCount);
        Add(insert, "$players", database.PlayerCount);
        Add(insert, "$clubs", database.ClubCount);
        Add(insert, "$at", database.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        await insert.ExecuteNonQueryAsync(cancellationToken);

        await using var idCommand = connection.CreateCommand();
        idCommand.Transaction = transaction;
        idCommand.CommandText = "SELECT last_insert_rowid()";
        var id = Convert.ToInt64(await idCommand.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        await WritePlayers(connection, transaction, id, snapshot.Players, cancellationToken);
        await WriteClubs(connection, transaction, id, snapshot.Clubs, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return database with { Id = id };
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var players = connection.CreateCommand();
        players.Transaction = transaction;
        players.CommandText = "DELETE FROM saved_database_players WHERE DatabaseId = $id";
        Add(players, "$id", id);
        await players.ExecuteNonQueryAsync(cancellationToken);
        await using var clubs = connection.CreateCommand();
        clubs.Transaction = transaction;
        clubs.CommandText = "DELETE FROM saved_database_clubs WHERE DatabaseId = $id";
        Add(clubs, "$id", id);
        await clubs.ExecuteNonQueryAsync(cancellationToken);
        await using var database = connection.CreateCommand();
        database.Transaction = transaction;
        database.CommandText = "DELETE FROM saved_databases WHERE Id = $id";
        Add(database, "$id", id);
        var deleted = await database.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (deleted == 0)
            throw new InvalidOperationException("Database salva não encontrada.");
    }

    private static async Task WritePlayers(
        DbConnection connection,
        DbTransaction transaction,
        long databaseId,
        IReadOnlyList<FmMappedPlayer> players,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 300;
        command.CommandText =
            """
            INSERT INTO saved_database_players (
                DatabaseId, RowId, Uid, FirstName, LastName, Type, CommonName, ClubUid)
            VALUES ($db, $row, $uid, $first, $last, $type, $common, $club)
            """;
        var db = Bind(command, "$db");
        var row = Bind(command, "$row");
        var uid = Bind(command, "$uid");
        var first = Bind(command, "$first");
        var last = Bind(command, "$last");
        var type = Bind(command, "$type");
        var common = Bind(command, "$common");
        var club = Bind(command, "$club");
        for (var index = 0; index < players.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var player = players[index];
            db.Value = databaseId;
            row.Value = index;
            uid.Value = player.Uid;
            first.Value = player.FirstName;
            last.Value = player.LastName;
            type.Value = player.Type;
            common.Value = player.CommonName;
            club.Value = player.ClubUid;
            command.ExecuteNonQuery();
        }
    }

    private static async Task WriteClubs(
        DbConnection connection,
        DbTransaction transaction,
        long databaseId,
        IReadOnlyList<FmMappedClub> clubs,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 300;
        command.CommandText =
            """
            INSERT INTO saved_database_clubs (
                DatabaseId, RowId, Uid, FullName, ShortName, Reputation, Women)
            VALUES ($db, $row, $uid, $full, $short, $reputation, $women)
            """;
        var db = Bind(command, "$db");
        var row = Bind(command, "$row");
        var uid = Bind(command, "$uid");
        var full = Bind(command, "$full");
        var shortName = Bind(command, "$short");
        var reputation = Bind(command, "$reputation");
        var women = Bind(command, "$women");
        for (var index = 0; index < clubs.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var club = clubs[index];
            db.Value = databaseId;
            row.Value = index;
            uid.Value = club.Uid;
            full.Value = club.FullName;
            shortName.Value = club.ShortName;
            reputation.Value = club.Reputation;
            women.Value = club.Women ? 1 : 0;
            command.ExecuteNonQuery();
        }
    }

    private static async Task<List<FmMappedPlayer>> ReadPlayersAsync(
        DbConnection connection,
        long id,
        int count,
        CancellationToken cancellationToken)
    {
        var players = new List<FmMappedPlayer>(count);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 300;
        command.CommandText =
            """
            SELECT Uid, FirstName, LastName, Type, CommonName, ClubUid
            FROM saved_database_players
            WHERE DatabaseId = $id
            ORDER BY RowId
            """;
        Add(command, "$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            players.Add(new FmMappedPlayer(
                Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                Convert.ToInt64(reader.GetValue(5), CultureInfo.InvariantCulture)));
        }

        return players;
    }

    private static async Task<List<FmMappedClub>> ReadClubsAsync(
        DbConnection connection,
        long id,
        int count,
        CancellationToken cancellationToken)
    {
        var clubs = new List<FmMappedClub>(count);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 300;
        command.CommandText =
            """
            SELECT Uid, FullName, ShortName, Reputation, Women
            FROM saved_database_clubs
            WHERE DatabaseId = $id
            ORDER BY RowId
            """;
        Add(command, "$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            clubs.Add(new FmMappedClub(
                Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
                reader.GetString(1),
                reader.GetString(2),
                Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture) != 0));
        }

        return clubs;
    }

    private static async Task<SavedDatabase?> ReadHeaderAsync(DbConnection connection, long id, CancellationToken cancellationToken)
    {
        await using var header = connection.CreateCommand();
        header.CommandText =
            """
            SELECT Id, Label, FileVersion, ProductVersion, Sha256, PersonCount, PlayerCount, ClubCount, CreatedAt
            FROM saved_databases WHERE Id = $id
            """;
        Add(header, "$id", id);
        await using var reader = await header.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadHeader(reader) : null;
    }

    private static SavedDatabase ReadHeader(IDataRecord reader) =>
        new(
            Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetValue(6), CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetValue(7), CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(reader.GetString(8), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static async Task<List<DatabaseBrowseClub>> ReadClubViewsAsync(
        DbConnection connection,
        long id,
        CancellationToken cancellationToken)
    {
        var clubs = new List<DatabaseBrowseClub>();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 300;
        command.CommandText =
            """
            SELECT Uid, FullName, ShortName, Reputation, Women
            FROM saved_database_clubs
            WHERE DatabaseId = $id
            ORDER BY RowId
            """;
        Add(command, "$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var uid = Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture);
            clubs.Add(new DatabaseBrowseClub(
                uid,
                FmId.FromShort(uid).LongId.ToString(CultureInfo.InvariantCulture),
                reader.GetString(1),
                reader.GetString(2),
                Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture) != 0));
        }

        return clubs;
    }

    private static async Task<List<DatabaseBrowsePlayer>> ReadPlayerViewsAsync(
        DbConnection connection,
        long id,
        IReadOnlyDictionary<long, DatabaseBrowseClub> clubs,
        CancellationToken cancellationToken)
    {
        var players = new List<DatabaseBrowsePlayer>();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 300;
        command.CommandText =
            """
            SELECT Uid, FirstName, LastName, CommonName, ClubUid, Type
            FROM saved_database_players
            WHERE DatabaseId = $id
            ORDER BY RowId
            """;
        Add(command, "$id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var uid = Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture);
            var clubUid = Convert.ToInt64(reader.GetValue(4), CultureInfo.InvariantCulture);
            clubs.TryGetValue(clubUid, out var club);
            var first = reader.GetString(1);
            var last = reader.GetString(2);
            var name = string.Join(' ', new[] { first, last }.Where(part => !string.IsNullOrWhiteSpace(part)));
            players.Add(new DatabaseBrowsePlayer(
                uid,
                FmId.FromShort(uid).LongId.ToString(CultureInfo.InvariantCulture),
                name,
                reader.GetString(3),
                PersonKind(reader.GetString(5)),
                clubUid,
                clubUid > 0 ? FmId.FromShort(clubUid).LongId.ToString(CultureInfo.InvariantCulture) : "",
                club?.Name,
                club?.ShortName));
        }

        return players;
    }

    private static string PersonKind(string type)
    {
        if (type.Contains("VIRTUAL_PLAYER", StringComparison.Ordinal))
            return "Virtual";
        if (type.Contains("ACTUAL_PLAYER", StringComparison.Ordinal))
            return "Jogador";
        return "Pessoa";
    }

    private static bool Hits(
        long uid,
        string name,
        string? extra,
        string? club,
        string? clubShort,
        long clubUid,
        string needle,
        long? number)
    {
        if (needle.Length == 0 && number is null)
            return true;
        if (number is long value && (SameUid(uid, value) || (clubUid > 0 && SameUid(clubUid, value))))
            return true;
        if (needle.Length == 0)
            return false;
        return Contains(name, needle)
            || Contains(extra, needle)
            || Contains(club, needle)
            || Contains(clubShort, needle);
    }

    private static bool SameUid(long uid, long value) =>
        uid == value || (value % FmId.FermatFactor == 0 && value / FmId.FermatFactor == uid);

    private static bool Contains(string? value, string needle) =>
        NameNormalizer.Normalize(value).Contains(needle, StringComparison.Ordinal);

    private static DatabaseBrowsePage Slice(
        SavedDatabase header,
        string kind,
        int total,
        int page,
        int pageSize,
        IReadOnlyList<DatabaseBrowseClub> clubs,
        IReadOnlyList<DatabaseBrowsePlayer> players)
    {
        var pageCount = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        var safe = pageCount == 0 ? 1 : Math.Clamp(page, 1, pageCount);
        var skip = (safe - 1) * pageSize;
        return new DatabaseBrowsePage(
            header.Id,
            header.Label,
            header.PlayerCount,
            header.ClubCount,
            kind,
            total,
            safe,
            pageSize,
            pageCount,
            kind == "players" ? players.Skip(skip).Take(pageSize).ToList() : [],
            kind == "clubs" ? clubs.Skip(skip).Take(pageSize).ToList() : []);
    }

    private async Task<DbConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static DbParameter Bind(DbCommand command, string name)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        command.Parameters.Add(parameter);
        return parameter;
    }

    private static void Add(DbCommand command, string name, object? value)
    {
        var parameter = Bind(command, name);
        parameter.Value = value ?? DBNull.Value;
    }
}
