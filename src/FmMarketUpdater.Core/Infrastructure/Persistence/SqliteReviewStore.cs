using System.Data;
using System.Globalization;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class SqliteReviewStore : IReviewStore
{
    private readonly AppDbContext _db;

    public SqliteReviewStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM saved_reviews";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<SavedReview>> ListAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Label, DateFrom, DateTo, Team, League, Player, XmlCount, IncompleteCount, CreatedAt
            FROM saved_reviews
            ORDER BY Id DESC
            """;
        var list = new List<SavedReview>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(ReadReview(reader));
        return list;
    }

    public async Task<SavedReview?> FindAsync(long id, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Label, DateFrom, DateTo, Team, League, Player, XmlCount, IncompleteCount, CreatedAt
            FROM saved_reviews WHERE Id = $id
            """;
        Add(command, "$id", id.ToString(CultureInfo.InvariantCulture));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadReview(reader) : null;
    }

    public async Task<SavedReview> InsertAsync(
        SavedReview review,
        IReadOnlyList<ExternalTransfer> xml,
        IReadOnlyList<ExternalTransfer> incomplete,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText =
            """
            INSERT INTO saved_reviews (
                Label, DateFrom, DateTo, Team, League, Player, XmlCount, IncompleteCount, CreatedAt)
            VALUES (
                $label, $from, $to, $team, $league, $player, $xml, $incomplete, $at)
            """;
        Add(insert, "$label", review.Label);
        Add(insert, "$from", review.DateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(insert, "$to", review.DateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(insert, "$team", review.Team);
        Add(insert, "$league", review.League);
        Add(insert, "$player", review.Player);
        Add(insert, "$xml", review.XmlCount.ToString(CultureInfo.InvariantCulture));
        Add(insert, "$incomplete", review.IncompleteCount.ToString(CultureInfo.InvariantCulture));
        Add(insert, "$at", review.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        await using var idCommand = connection.CreateCommand();
        idCommand.Transaction = transaction;
        idCommand.CommandText = "SELECT last_insert_rowid()";
        var id = Convert.ToInt64(await idCommand.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        await using var row = connection.CreateCommand();
        row.Transaction = transaction;
        row.CommandText =
            """
            INSERT INTO saved_review_rows (
                ReviewId, RowId, Lane, TransferDate, PlayerName, PlayerExternalId,
                FromName, FromId, ToName, ToId, LeagueName, LeagueId, Type, FeeEur, FeeText)
            VALUES (
                $review, $row, $lane, $date, $player, $playerId,
                $fromName, $fromId, $toName, $toId, $league, $leagueId, $type, $feeEur, $fee)
            """;
        var index = 0;
        WriteRows(row, id, "xml", xml, ref index);
        WriteRows(row, id, "incomplete", incomplete, ref index);
        await transaction.CommitAsync(cancellationToken);
        return review with { Id = id };
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var rows = connection.CreateCommand();
        rows.Transaction = transaction;
        rows.CommandText = "DELETE FROM saved_review_rows WHERE ReviewId = $id";
        Add(rows, "$id", id.ToString(CultureInfo.InvariantCulture));
        await rows.ExecuteNonQueryAsync(cancellationToken);
        await using var review = connection.CreateCommand();
        review.Transaction = transaction;
        review.CommandText = "DELETE FROM saved_reviews WHERE Id = $id";
        Add(review, "$id", id.ToString(CultureInfo.InvariantCulture));
        var deleted = await review.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (deleted == 0)
            throw new InvalidOperationException("Revisão não encontrada.");
    }

    public async Task<IReadOnlyList<ExternalTransfer>> ReadAsync(long id, bool? xmlLane, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT TransferDate, PlayerName, PlayerExternalId, FromName, FromId, ToName, ToId,
                   LeagueName, LeagueId, Type, FeeEur, FeeText
            FROM saved_review_rows
            WHERE ReviewId = $id
            """;
        if (xmlLane is bool lane)
            command.CommandText += " AND Lane = $lane";
        command.CommandText += " ORDER BY RowId";
        Add(command, "$id", id.ToString(CultureInfo.InvariantCulture));
        if (xmlLane is bool selected)
            Add(command, "$lane", selected ? "xml" : "incomplete");
        var list = new List<ExternalTransfer>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            list.Add(ReadTransfer(reader));
        return list;
    }

    private static void WriteRows(
        System.Data.Common.DbCommand command,
        long reviewId,
        string lane,
        IReadOnlyList<ExternalTransfer> rows,
        ref int index)
    {
        foreach (var transfer in rows)
        {
            command.Parameters.Clear();
            Add(command, "$review", reviewId.ToString(CultureInfo.InvariantCulture));
            Add(command, "$row", index.ToString(CultureInfo.InvariantCulture));
            Add(command, "$lane", lane);
            Add(command, "$date", transfer.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Add(command, "$player", transfer.PlayerName);
            Add(command, "$playerId", transfer.PlayerExternalId);
            Add(command, "$fromName", transfer.From?.Name);
            Add(command, "$fromId", transfer.From?.ExternalId);
            Add(command, "$toName", transfer.To?.Name);
            Add(command, "$toId", transfer.To?.ExternalId);
            Add(command, "$league", transfer.LeagueName);
            Add(command, "$leagueId", transfer.LeagueId);
            Add(command, "$type", transfer.Type);
            Add(command, "$feeEur", transfer.FeeEur?.ToString(CultureInfo.InvariantCulture));
            Add(command, "$fee", transfer.FeeText);
            command.ExecuteNonQuery();
            index++;
        }
    }

    private static SavedReview ReadReview(IDataRecord reader) =>
        new(
            Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            reader.GetString(1),
            DateOnly.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
            DateOnly.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            Convert.ToInt32(reader.GetValue(7), CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetValue(8), CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture));

    private static ExternalTransfer ReadTransfer(IDataRecord reader) =>
        new(
            FootballSources.Bzzoiro,
            reader.GetString(2),
            reader.GetString(1),
            reader.IsDBNull(0) ? null : DateOnly.Parse(reader.GetString(0), CultureInfo.InvariantCulture),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            Club(reader, 4, 3),
            Club(reader, 6, 5),
            reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.IsDBNull(10) ? null : Convert.ToInt64(reader.GetValue(10), CultureInfo.InvariantCulture),
            reader.IsDBNull(11) ? null : reader.GetString(11));

    private static ExternalClub? Club(IDataRecord reader, int idOrdinal, int nameOrdinal)
    {
        var name = reader.IsDBNull(nameOrdinal) ? null : reader.GetString(nameOrdinal);
        var id = reader.IsDBNull(idOrdinal) ? null : reader.GetString(idOrdinal);
        if (name is null && id is null)
            return null;
        return new ExternalClub(FootballSources.Bzzoiro, id ?? name!, name ?? id!);
    }

    private async Task<System.Data.Common.DbConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static void Add(System.Data.Common.DbCommand command, string name, string? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = (object?)value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
