namespace FmMarketUpdater.Core.Domain;

public enum FmEntityType
{
    Player = 0,
    Club = 1
}

public enum FmImportStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4
}

public sealed record IncomingFmRecord(
    FmEntityType EntityType,
    long FmUid,
    string Name,
    DateOnly? DateOfBirth = null,
    string? Nationality = null,
    string? Position = null,
    string? ClubName = null,
    long? ClubFmUid = null,
    string? Country = null,
    string? City = null,
    string? CompetitionName = null,
    long? CompetitionFmUid = null,
    string? SourceUrl = null);

public sealed record FmCatalogPlayer(
    long FmUid,
    string Name,
    string NormalizedName,
    DateOnly? DateOfBirth,
    string? Nationality,
    string? Position,
    string? ClubName,
    long? ClubFmUid,
    string Source,
    string? SourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset LastSeenAt,
    Guid? ImportBatchId);

public sealed record FmCatalogClub(
    long FmUid,
    string Name,
    string NormalizedName,
    string? Country,
    string? City,
    string? CompetitionName,
    long? CompetitionFmUid,
    string Source,
    string? SourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset LastSeenAt,
    Guid? ImportBatchId);

public sealed record FmImportBatch(
    Guid ImportId,
    string Source,
    FmEntityType EntityType,
    FmImportStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    int TotalRecords,
    int ProcessedRecords,
    int InsertedRecords,
    int UpdatedRecords,
    int SkippedRecords,
    int FailedRecords,
    int CheckpointOffset,
    string? ErrorMessage,
    string? FileName);

public sealed record FmImportResult(
    Guid ImportId,
    FmImportStatus Status,
    int TotalRecords,
    int ProcessedRecords,
    int InsertedRecords,
    int UpdatedRecords,
    int SkippedRecords,
    int FailedRecords,
    string? ErrorMessage,
    string? Format);
