using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Api.Mapping;

internal static class ResponseMapper
{
    public static object Club(NamedFmEntity club) => new
    {
        club.Name,
        club.GenderTag,
        club.Id.ShortId,
        club.Id.LongId
    };

    public static object Transfer(ExternalTransfer transfer) => new
    {
        source = transfer.Source,
        player = transfer.PlayerName,
        playerId = transfer.PlayerExternalId,
        date = transfer.Date,
        type = transfer.Type,
        from = transfer.From?.Name,
        fromId = transfer.From?.ExternalId,
        to = transfer.To?.Name,
        toId = transfer.To?.ExternalId,
        league = transfer.LeagueName,
        leagueId = transfer.LeagueId,
        feeEur = transfer.FeeEur,
        fee = transfer.FeeText,
        contract = (string?)null
    };

    public static object Match(PlayerMatch match) => new
    {
        matchKey = match.MatchKey,
        source = match.Source,
        player = match.PlayerName,
        playerApiId = match.ExternalPlayerId,
        date = match.TransferDate,
        type = match.TransferType,
        fromApi = match.FromApiName,
        toApi = match.ToApiName,
        fromApiId = match.FromApiId,
        toApiId = match.ToApiId,
        fromFm = match.FromFmName,
        toFm = match.ToFmName,
        fromFmId = match.FromFmShortId,
        toFmId = match.ToFmShortId,
        fmPlayerId = match.FmPlayerShortId,
        fmPlayerName = match.FmPlayerName,
        matchStatus = match.Status.ToString(),
        matchScore = match.Score,
        factors = match.Factors,
        candidates = match.Candidates,
        birthDate = match.BirthDate,
        nationality = match.Nationality,
        scopeKind = match.ScopeKind,
        scopeId = match.ScopeId
    };

    public static object Export(TransferExportResult result, string? requestedSource) => new
    {
        source = result.Items.FirstOrDefault()?.Transfer.Source ?? requestedSource,
        xml = result.Xml,
        exported = result.Items.Count(x => x.Change is not null),
        skipped = result.Items.Count(x => x.Change is null),
        issues = result.Issues ?? [],
        items = result.Items.Select(x => new
        {
            matchKey = x.MatchKey,
            source = x.Transfer.Source,
            player = x.Transfer.PlayerName,
            playerApiId = x.Transfer.PlayerExternalId,
            date = x.Transfer.Date,
            type = x.Transfer.Type,
            fromApi = x.Transfer.From?.Name,
            toApi = x.Transfer.To?.Name,
            fromFm = x.FromClub?.Name,
            toFm = x.ToClub?.Name,
            fromFmId = x.FromClub?.Id.ShortId,
            toFmId = x.ToClub?.Id.ShortId,
            fmPlayerId = x.Identity?.FmPlayerShortId,
            matchStatus = x.Match.Status.ToString(),
            matchScore = x.Match.Score,
            factors = x.Match.Factors,
            willExport = x.Change is not null
        })
    };

    public static object DatabaseMap(DatabaseMapResult result) => new
    {
        fileVersion = result.FileVersion,
        productVersion = result.ProductVersion,
        sha256 = result.Sha256,
        persons = result.Persons,
        playersNamed = result.PlayersNamed,
        transfers = result.Transfers,
        dateFrom = result.DateFrom,
        dateTo = result.DateTo,
        exported = result.Exported,
        ambiguous = result.Ambiguous,
        unmatched = result.Unmatched,
        clubsUnresolved = result.ClubsUnresolved,
        transferError = result.TransferError,
        xml = result.Xml,
        rows = result.Rows,
        databaseId = result.SavedDatabaseId,
        databaseLabel = result.SavedDatabaseLabel
    };

    public static object Import(FmImportResult result) => new
    {
        importId = result.ImportId,
        status = result.Status.ToString(),
        result.TotalRecords,
        result.ProcessedRecords,
        result.InsertedRecords,
        result.UpdatedRecords,
        result.SkippedRecords,
        result.FailedRecords,
        result.ErrorMessage,
        format = result.Format
    };

    public static object ImportBatch(FmImportBatch batch) => new
    {
        importId = batch.ImportId,
        source = batch.Source,
        entityType = batch.EntityType.ToString(),
        status = batch.Status.ToString(),
        startedAt = batch.StartedAt,
        completedAt = batch.CompletedAt,
        batch.TotalRecords,
        batch.ProcessedRecords,
        batch.InsertedRecords,
        batch.UpdatedRecords,
        batch.SkippedRecords,
        batch.FailedRecords,
        batch.ErrorMessage,
        fileName = batch.FileName
    };

    public static object CatalogPlayer(FmCatalogPlayer player) => new
    {
        fmUid = player.FmUid,
        player.Name,
        player.NormalizedName,
        dateOfBirth = player.DateOfBirth,
        player.Nationality,
        player.Position,
        player.ClubName,
        clubFmUid = player.ClubFmUid,
        player.Source,
        player.SourceUrl,
        player.CreatedAt,
        player.UpdatedAt,
        player.LastSeenAt,
        importBatchId = player.ImportBatchId
    };

    public static object CatalogClub(FmCatalogClub club) => new
    {
        fmUid = club.FmUid,
        club.Name,
        club.NormalizedName,
        club.Country,
        club.City,
        club.CompetitionName,
        competitionFmUid = club.CompetitionFmUid,
        club.Source,
        club.SourceUrl,
        club.CreatedAt,
        club.UpdatedAt,
        club.LastSeenAt,
        importBatchId = club.ImportBatchId
    };
}
