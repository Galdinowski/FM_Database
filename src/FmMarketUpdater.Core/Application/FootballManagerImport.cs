using System.Globalization;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class FootballManagerImportOptions
{
    public const string SectionName = "FootballManagerImport";

    public int MaxFileBytes { get; set; } = 80 * 1024 * 1024;
    public int MaxRecords { get; set; } = 1_000_000;
    public int ChunkSize { get; set; } = 400;
    public int MinSearchQueryLength { get; set; } = 2;
    public string[] SourcePrecedence { get; set; } =
    [
        FootballSources.GenieScout26,
        FootballSources.FootballManagerBlog,
        FootballSources.Fmme,
        FootballSources.Manual
    ];
}

public sealed class FootballManagerBlogOptions
{
    public const string SectionName = "FootballManagerBlog";

    public string BaseUrl { get; set; } = "https://database.footballmanagerblog.org";
    public bool Enabled { get; set; } = true;
    public int MaxConcurrency { get; set; } = 1;
}

public sealed record ImportRequest(
    string Source,
    FmEntityType EntityType,
    string? Query = null,
    Stream? File = null,
    string? FileName = null,
    string? ContentType = null,
    Guid? ResumeImportId = null);

public interface IFootballManagerDataImporter
{
    string Source { get; }
    bool Supports(ImportRequest request);

    Task<IReadOnlyList<IncomingFmRecord>> ReadAsync(
        ImportRequest request,
        CancellationToken cancellationToken);
}

public interface IFmCatalogPlayerStore
{
    Task<FmCatalogPlayer?> GetByFmUidAsync(long fmUid, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<long, FmCatalogPlayer>> GetByFmUidsAsync(
        IReadOnlyList<long> fmUids,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<FmCatalogPlayer>> SearchAsync(string? query, int take, CancellationToken cancellationToken);
    Task<(int Inserted, int Updated)> UpsertManyAsync(IReadOnlyList<FmCatalogPlayer> players, CancellationToken cancellationToken);
}

public interface IFmClubStore
{
    Task<FmCatalogClub?> GetByFmUidAsync(long fmUid, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<long, FmCatalogClub>> GetByFmUidsAsync(
        IReadOnlyList<long> fmUids,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<FmCatalogClub>> SearchAsync(string? query, int take, CancellationToken cancellationToken);
    Task<(int Inserted, int Updated)> UpsertManyAsync(IReadOnlyList<FmCatalogClub> clubs, CancellationToken cancellationToken);
}

public interface IFmImportBatchStore
{
    Task<FmImportBatch?> GetAsync(Guid importId, CancellationToken cancellationToken);
    Task UpsertAsync(FmImportBatch batch, CancellationToken cancellationToken);
}

public interface IFootballManagerImportService
{
    IReadOnlyList<string> SupportedFileFormats { get; }

    Task<FmImportResult> ImportAsync(ImportRequest request, CancellationToken cancellationToken);
    Task<FmImportBatch?> GetBatchAsync(Guid importId, CancellationToken cancellationToken);
    Task<FmCatalogPlayer?> GetPlayerAsync(long fmUid, CancellationToken cancellationToken);
    Task<IReadOnlyList<FmCatalogPlayer>> SearchPlayersAsync(string? name, int take, CancellationToken cancellationToken);
    Task<FmCatalogClub?> GetClubAsync(long fmUid, CancellationToken cancellationToken);
    Task<IReadOnlyList<FmCatalogClub>> SearchClubsAsync(string? name, int take, CancellationToken cancellationToken);
}

public static class FmUidParser
{
    public static bool TryParse(string? raw, out long fmUid)
    {
        fmUid = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        var trimmed = raw.Trim().Trim('"');
        if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            return false;
        if (value <= 0)
            return false;
        if (!FmId.TryFromRaw(value, out var id) || id.ShortId <= 0)
            return false;
        fmUid = id.ShortId;
        return true;
    }
}

public static class CatalogMerge
{
    public static int Rank(string? source, IReadOnlyList<string> precedence)
    {
        if (string.IsNullOrWhiteSpace(source) || precedence.Count == 0)
            return 0;
        for (var i = 0; i < precedence.Count; i++)
        {
            if (string.Equals(precedence[i], source, StringComparison.OrdinalIgnoreCase))
                return precedence.Count - i;
        }

        return 0;
    }

    public static FmCatalogPlayer MergePlayer(
        FmCatalogPlayer? existing,
        IncomingFmRecord incoming,
        string source,
        IReadOnlyList<string> precedence,
        Guid batchId,
        DateTimeOffset now)
    {
        var normalized = NameNormalizer.Normalize(incoming.Name);
        if (existing is null)
        {
            return new FmCatalogPlayer(
                incoming.FmUid,
                incoming.Name.Trim(),
                normalized,
                incoming.DateOfBirth,
                incoming.Nationality,
                incoming.Position,
                incoming.ClubName,
                incoming.ClubFmUid,
                source,
                incoming.SourceUrl,
                now,
                now,
                now,
                batchId);
        }

        var incomingWins = Rank(source, precedence) >= Rank(existing.Source, precedence);
        return existing with
        {
            Name = Pick(incomingWins, incoming.Name, existing.Name) ?? existing.Name,
            NormalizedName = NameNormalizer.Normalize(Pick(incomingWins, incoming.Name, existing.Name) ?? existing.Name),
            DateOfBirth = Pick(incomingWins, incoming.DateOfBirth, existing.DateOfBirth),
            Nationality = Pick(incomingWins, incoming.Nationality, existing.Nationality),
            Position = Pick(incomingWins, incoming.Position, existing.Position),
            ClubName = Pick(incomingWins, incoming.ClubName, existing.ClubName),
            ClubFmUid = Pick(incomingWins, incoming.ClubFmUid, existing.ClubFmUid),
            Source = incomingWins ? source : existing.Source,
            SourceUrl = Pick(incomingWins, incoming.SourceUrl, existing.SourceUrl),
            UpdatedAt = incomingWins ? now : existing.UpdatedAt,
            LastSeenAt = now,
            ImportBatchId = batchId
        };
    }

    public static FmCatalogClub MergeClub(
        FmCatalogClub? existing,
        IncomingFmRecord incoming,
        string source,
        IReadOnlyList<string> precedence,
        Guid batchId,
        DateTimeOffset now)
    {
        var normalized = NameNormalizer.Normalize(incoming.Name);
        if (existing is null)
        {
            return new FmCatalogClub(
                incoming.FmUid,
                incoming.Name.Trim(),
                normalized,
                incoming.Country,
                incoming.City,
                incoming.CompetitionName,
                incoming.CompetitionFmUid,
                source,
                incoming.SourceUrl,
                now,
                now,
                now,
                batchId);
        }

        var incomingWins = Rank(source, precedence) >= Rank(existing.Source, precedence);
        return existing with
        {
            Name = Pick(incomingWins, incoming.Name, existing.Name) ?? existing.Name,
            NormalizedName = NameNormalizer.Normalize(Pick(incomingWins, incoming.Name, existing.Name) ?? existing.Name),
            Country = Pick(incomingWins, incoming.Country, existing.Country),
            City = Pick(incomingWins, incoming.City, existing.City),
            CompetitionName = Pick(incomingWins, incoming.CompetitionName, existing.CompetitionName),
            CompetitionFmUid = Pick(incomingWins, incoming.CompetitionFmUid, existing.CompetitionFmUid),
            Source = incomingWins ? source : existing.Source,
            SourceUrl = Pick(incomingWins, incoming.SourceUrl, existing.SourceUrl),
            UpdatedAt = incomingWins ? now : existing.UpdatedAt,
            LastSeenAt = now,
            ImportBatchId = batchId
        };
    }

    private static string? Pick(bool incomingWins, string? incoming, string? existing)
    {
        var incomingValue = string.IsNullOrWhiteSpace(incoming) ? null : incoming.Trim();
        var existingValue = string.IsNullOrWhiteSpace(existing) ? null : existing;
        if (incomingWins)
            return incomingValue ?? existingValue;
        return existingValue ?? incomingValue;
    }

    private static T? Pick<T>(bool incomingWins, T? incoming, T? existing) where T : struct
    {
        if (incomingWins)
            return incoming ?? existing;
        return existing ?? incoming;
    }
}
