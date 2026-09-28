using System.Data;
using System.Globalization;
using System.Text;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace FmMarketUpdater.Core.Infrastructure.Persistence;

public sealed class SqlitePublishedWindowStore : IPublishedWindowStore
{
    private const string Period = "period";
    private const string Resume = "resume";
    private const string Staging = "staging";
    private const string Published = "published";

    private readonly AppDbContext _db;

    public SqlitePublishedWindowStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<(DateOnly From, DateOnly To)?> GetPeriodAsync(CancellationToken cancellationToken)
    {
        var slot = await ReadSlotAsync(Period, cancellationToken);
        if (slot?.DateFrom is null || slot.DateTo is null)
            return null;
        return (slot.DateFrom.Value, slot.DateTo.Value);
    }

    public Task SetPeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        WriteSlotAsync(new Slot(Period, from, to, null, 0, 0, false, null, null, 0), cancellationToken);

    public Task ClearResumeAsync(CancellationToken cancellationToken) =>
        DeleteKindAsync(Resume, cancellationToken);

    public Task ClearStagingAsync(CancellationToken cancellationToken) =>
        DeleteKindAsync(Staging, cancellationToken);

    public async Task<WindowResume?> GetResumeAsync(CancellationToken cancellationToken)
    {
        var slot = await ReadSlotAsync(Resume, cancellationToken);
        if (slot?.DateFrom is null || slot.DateTo is null)
            return null;
        var items = await ReadItemsAsync(Resume, cancellationToken);
        return new WindowResume(
            slot.DateFrom.Value,
            slot.DateTo.Value,
            slot.NextOffset,
            slot.PagesStored,
            slot.PayloadComplete,
            slot.PauseReason,
            items.ConvertAll(item => item.Transfer));
    }

    public async Task SaveResumeAsync(WindowResume resume, CancellationToken cancellationToken)
    {
        await WriteSlotAsync(
            new Slot(Resume, resume.From, resume.To, null, resume.NextOffset, resume.PagesStored, resume.PayloadComplete, resume.PauseReason, null, 0),
            cancellationToken);
        await ReplaceItemsAsync(Resume, resume.Items.Select(item => new StoredRow(item, null, false)).ToList(), cancellationToken);
    }

    public async Task<WindowStaging?> GetStagingAsync(CancellationToken cancellationToken)
    {
        var slot = await ReadSlotAsync(Staging, cancellationToken);
        if (slot?.DateFrom is null || slot.DateTo is null)
            return null;
        var items = await ReadItemsAsync(Staging, cancellationToken);
        return new WindowStaging(slot.DateFrom.Value, slot.DateTo.Value, items.ConvertAll(item => item.Transfer));
    }

    public async Task<(DateOnly From, DateOnly To, int Count)?> GetStagingInfoAsync(CancellationToken cancellationToken)
    {
        var slot = await ReadSlotAsync(Staging, cancellationToken);
        if (slot?.DateFrom is null || slot.DateTo is null)
            return null;
        return (slot.DateFrom.Value, slot.DateTo.Value, slot.ExportableCount);
    }

    public Task<PublishedWindowPage> QueryStagingAsync(
        string? team,
        string? league,
        string? player,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        QueryAsync(Staging, team, league, player, page, pageSize, cancellationToken);

    public async Task SaveStagingAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ExternalTransfer> items,
        CancellationToken cancellationToken)
    {
        await WriteSlotAsync(new Slot(Staging, from, to, DateTimeOffset.UtcNow, 0, 0, true, null, null, items.Count), cancellationToken);
        await ReplaceItemsAsync(Staging, items.Select(item => new StoredRow(item, null, false)).ToList(), cancellationToken);
    }

    public async Task SavePublishedAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ExternalTransfer> items,
        CancellationToken cancellationToken)
    {
        await WriteSlotAsync(
            new Slot(Published, from, to, DateTimeOffset.UtcNow, 0, 0, true, null, null, items.Count),
            cancellationToken);
        await ReplaceItemsAsync(
            Published,
            items.Select(item => new StoredRow(item, null, false)).ToList(),
            cancellationToken);
    }

    public Task<PublishedWindowPage> QueryPublishedAsync(
        string? team,
        string? league,
        string? player,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        QueryAsync(Published, team, league, player, page, pageSize, cancellationToken);

    private async Task<PublishedWindowPage> QueryAsync(
        string kind,
        string? team,
        string? league,
        string? player,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var slot = await ReadSlotAsync(kind, cancellationToken);
        if (slot?.DateFrom is null || slot.DateTo is null)
            return new PublishedWindowPage(1, pageSize, 0, 0, null, null, false, []);

        var connection = await OpenAsync(cancellationToken);
        var where = new StringBuilder("Kind = $kind");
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

        await using var count = connection.CreateCommand();
        count.CommandText = $"SELECT COUNT(*) FROM window_rows WHERE {where}";
        Bind(count, kind, team, league, player, teamNorm, leagueNorm, playerNorm);
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        var size = Math.Max(1, pageSize);
        var pageCount = total == 0 ? 0 : (int)Math.Ceiling(total / (double)size);
        var safePage = pageCount == 0 ? 1 : Math.Clamp(page, 1, pageCount);

        await using var rows = connection.CreateCommand();
        rows.CommandText =
            $"""
            SELECT TransferDate, PlayerName, PlayerExternalId, FromName, FromId, ToName, ToId,
                   LeagueName, LeagueId, Type, FeeEur, FeeText, Status, InXml
            FROM window_rows
            WHERE {where}
            ORDER BY TransferDate DESC, RowId
            LIMIT $limit OFFSET $offset
            """;
        Bind(rows, kind, team, league, player, teamNorm, leagueNorm, playerNorm);
        Add(rows, "$limit", size.ToString(CultureInfo.InvariantCulture));
        Add(rows, "$offset", ((safePage - 1) * size).ToString(CultureInfo.InvariantCulture));
        var items = new List<ExternalTransfer>();
        await using var body = await rows.ExecuteReaderAsync(cancellationToken);
        while (await body.ReadAsync(cancellationToken))
            items.Add(ReadTransfer(body));

        return new PublishedWindowPage(
            safePage,
            size,
            total,
            pageCount,
            slot.DateFrom,
            slot.DateTo,
            kind == Published,
            items);
    }

    private async Task DeleteKindAsync(string kind, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var slot = connection.CreateCommand();
        slot.Transaction = transaction;
        slot.CommandText = "DELETE FROM window_slots WHERE Kind = $kind";
        Add(slot, "$kind", kind);
        await slot.ExecuteNonQueryAsync(cancellationToken);
        await using var rows = connection.CreateCommand();
        rows.Transaction = transaction;
        rows.CommandText = "DELETE FROM window_rows WHERE Kind = $kind";
        Add(rows, "$kind", kind);
        await rows.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task WriteSlotAsync(Slot slot, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO window_slots (
                Kind, DateFrom, DateTo, MarkerAt, NextOffset, PagesStored, PayloadComplete, PauseReason, Xml, ExportableCount)
            VALUES (
                $kind, $from, $to, $at, $offset, $pages, $complete, $pause, $xml, $count)
            ON CONFLICT(Kind) DO UPDATE SET
                DateFrom = excluded.DateFrom,
                DateTo = excluded.DateTo,
                MarkerAt = excluded.MarkerAt,
                NextOffset = excluded.NextOffset,
                PagesStored = excluded.PagesStored,
                PayloadComplete = excluded.PayloadComplete,
                PauseReason = excluded.PauseReason,
                Xml = excluded.Xml,
                ExportableCount = excluded.ExportableCount
            """;
        Add(command, "$kind", slot.Kind);
        Add(command, "$from", Date(slot.DateFrom));
        Add(command, "$to", Date(slot.DateTo));
        Add(command, "$at", slot.MarkerAt?.ToString("O", CultureInfo.InvariantCulture));
        Add(command, "$offset", slot.NextOffset.ToString(CultureInfo.InvariantCulture));
        Add(command, "$pages", slot.PagesStored.ToString(CultureInfo.InvariantCulture));
        Add(command, "$complete", slot.PayloadComplete ? "1" : "0");
        Add(command, "$pause", slot.PauseReason);
        Add(command, "$xml", slot.Xml);
        Add(command, "$count", slot.ExportableCount.ToString(CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<Slot?> ReadSlotAsync(string kind, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT DateFrom, DateTo, MarkerAt, NextOffset, PagesStored, PayloadComplete, PauseReason, Xml, ExportableCount
            FROM window_slots WHERE Kind = $kind
            """;
        Add(command, "$kind", kind);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;
        return new Slot(
            kind,
            reader.IsDBNull(0) ? null : DateOnly.Parse(reader.GetString(0), CultureInfo.InvariantCulture),
            reader.IsDBNull(1) ? null : DateOnly.Parse(reader.GetString(1), CultureInfo.InvariantCulture),
            reader.IsDBNull(2) ? null : DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
            Number(reader, 3),
            Number(reader, 4),
            Number(reader, 5) != 0,
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            Number(reader, 8));
    }

    private async Task ReplaceItemsAsync(string kind, IReadOnlyList<StoredRow> items, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var clear = connection.CreateCommand();
        clear.Transaction = transaction;
        clear.CommandText = "DELETE FROM window_rows WHERE Kind = $kind";
        Add(clear, "$kind", kind);
        await clear.ExecuteNonQueryAsync(cancellationToken);

        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText =
            """
            INSERT INTO window_rows (
                Kind, RowId, TransferDate, PlayerName, PlayerNameNorm, PlayerExternalId,
                FromName, FromNameNorm, FromId, ToName, ToNameNorm, ToId,
                LeagueName, LeagueNameNorm, LeagueId, Type, FeeEur, FeeText, Status, InXml)
            VALUES (
                $kind, $row, $date, $player, $playerNorm, $playerId,
                $fromName, $fromNorm, $fromId, $toName, $toNorm, $toId,
                $league, $leagueNorm, $leagueId, $type, $feeEur, $fee, $status, $inXml)
            """;
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            insert.Parameters.Clear();
            Add(insert, "$kind", kind);
            Add(insert, "$row", index.ToString(CultureInfo.InvariantCulture));
            Add(insert, "$date", item.Transfer.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Add(insert, "$player", item.Transfer.PlayerName);
            Add(insert, "$playerNorm", NameNormalizer.Normalize(item.Transfer.PlayerName));
            Add(insert, "$playerId", item.Transfer.PlayerExternalId);
            Add(insert, "$fromName", item.Transfer.From?.Name);
            Add(insert, "$fromNorm", NameNormalizer.Normalize(item.Transfer.From?.Name));
            Add(insert, "$fromId", item.Transfer.From?.ExternalId);
            Add(insert, "$toName", item.Transfer.To?.Name);
            Add(insert, "$toNorm", NameNormalizer.Normalize(item.Transfer.To?.Name));
            Add(insert, "$toId", item.Transfer.To?.ExternalId);
            Add(insert, "$league", item.Transfer.LeagueName);
            Add(insert, "$leagueNorm", NameNormalizer.Normalize(item.Transfer.LeagueName));
            Add(insert, "$leagueId", item.Transfer.LeagueId);
            Add(insert, "$type", item.Transfer.Type);
            Add(insert, "$feeEur", item.Transfer.FeeEur?.ToString(CultureInfo.InvariantCulture));
            Add(insert, "$fee", item.Transfer.FeeText);
            Add(insert, "$status", item.Status);
            Add(insert, "$inXml", item.InXml ? "1" : "0");
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<List<StoredRow>> ReadItemsAsync(string kind, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT TransferDate, PlayerName, PlayerExternalId, FromName, FromId, ToName, ToId,
                   LeagueName, LeagueId, Type, FeeEur, FeeText, Status, InXml
            FROM window_rows
            WHERE Kind = $kind
            ORDER BY RowId
            """;
        Add(command, "$kind", kind);
        var items = new List<StoredRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new StoredRow(
                ReadTransfer(reader),
                reader.IsDBNull(12) ? null : reader.GetString(12),
                !reader.IsDBNull(13) && Number(reader, 13) != 0));
        }

        return items;
    }

    private static ExternalTransfer ReadTransfer(IDataRecord reader) =>
        new(
            FootballSources.Bzzoiro,
            reader.GetString(2),
            reader.GetString(1),
            reader.IsDBNull(0) ? null : DateOnly.Parse(reader.GetString(0), CultureInfo.InvariantCulture),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            ReadClub(reader, 4, 3),
            ReadClub(reader, 6, 5),
            reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.IsDBNull(10) ? null : Convert.ToInt64(reader.GetValue(10), CultureInfo.InvariantCulture),
            reader.IsDBNull(11) ? null : reader.GetString(11));

    private static ExternalClub? ReadClub(IDataRecord reader, int idOrdinal, int nameOrdinal)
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

    private static void Bind(
        System.Data.Common.DbCommand command,
        string kind,
        string? team,
        string? league,
        string? player,
        string teamNorm,
        string leagueNorm,
        string playerNorm)
    {
        Add(command, "$kind", kind);
        if (IsId(team) || teamNorm.Length > 0)
            Add(command, "$team", IsId(team) ? team!.Trim() : Like(teamNorm));
        if (IsId(player) || playerNorm.Length > 0)
            Add(command, "$player", IsId(player) ? player!.Trim() : Like(playerNorm));
        if (IsId(league) || leagueNorm.Length > 0)
            Add(command, "$league", IsId(league) ? league!.Trim() : Like(leagueNorm));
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
        "%" + normalized
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";

    private static int Number(IDataRecord reader, int ordinal) =>
        Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static string? Date(DateOnly? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Add(System.Data.Common.DbCommand command, string name, string? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = (object?)value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    private sealed record Slot(
        string Kind,
        DateOnly? DateFrom,
        DateOnly? DateTo,
        DateTimeOffset? MarkerAt,
        int NextOffset,
        int PagesStored,
        bool PayloadComplete,
        string? PauseReason,
        string? Xml,
        int ExportableCount);

    private sealed record StoredRow(ExternalTransfer Transfer, string? Status, bool InXml);
}
