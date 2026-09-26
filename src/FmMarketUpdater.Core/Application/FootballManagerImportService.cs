using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Application;

public sealed class FootballManagerImportService : IFootballManagerImportService
{
    public static readonly IReadOnlyList<string> FileFormats = ["CSV", "TXT", "HTML"];

    private readonly IReadOnlyList<IFootballManagerDataImporter> _importers;
    private readonly IFmCatalogPlayerStore _players;
    private readonly IFmClubStore _clubs;
    private readonly IFmImportBatchStore _batches;
    private readonly FootballManagerImportOptions _options;
    private readonly ILogger<FootballManagerImportService> _logger;

    public FootballManagerImportService(
        IEnumerable<IFootballManagerDataImporter> importers,
        IFmCatalogPlayerStore players,
        IFmClubStore clubs,
        IFmImportBatchStore batches,
        IOptions<FootballManagerImportOptions> options,
        ILogger<FootballManagerImportService> logger)
    {
        _importers = importers.ToList();
        _players = players;
        _clubs = clubs;
        _batches = batches;
        _options = options.Value;
        _logger = logger;
    }

    public IReadOnlyList<string> SupportedFileFormats => FileFormats;

    public Task<FmImportBatch?> GetBatchAsync(Guid importId, CancellationToken cancellationToken) =>
        _batches.GetAsync(importId, cancellationToken);

    public Task<FmCatalogPlayer?> GetPlayerAsync(long fmUid, CancellationToken cancellationToken) =>
        _players.GetByFmUidAsync(fmUid, cancellationToken);

    public Task<IReadOnlyList<FmCatalogPlayer>> SearchPlayersAsync(string? name, int take, CancellationToken cancellationToken) =>
        _players.SearchAsync(name, take, cancellationToken);

    public Task<FmCatalogClub?> GetClubAsync(long fmUid, CancellationToken cancellationToken) =>
        _clubs.GetByFmUidAsync(fmUid, cancellationToken);

    public Task<IReadOnlyList<FmCatalogClub>> SearchClubsAsync(string? name, int take, CancellationToken cancellationToken) =>
        _clubs.SearchAsync(name, take, cancellationToken);

    public async Task<FmImportResult> ImportAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        var source = ResolveSource(request);
        var importer = _importers.FirstOrDefault(item => item.Supports(request))
            ?? throw new InvalidOperationException(UnsupportedMessage(request));

        var now = DateTimeOffset.UtcNow;
        var batch = await StartBatchAsync(request, source, now, cancellationToken);
        try
        {
            var records = await importer.ReadAsync(request, cancellationToken);
            var skip = request.ResumeImportId is not null ? Math.Max(0, batch.CheckpointOffset) : 0;
            if (skip > 0)
                records = records.Skip(skip).ToList();

            var (inserted, updated, skipped, failed, processed) = await PersistAsync(
                records, request.EntityType, source, batch, cancellationToken);

            batch = batch with
            {
                Status = FmImportStatus.Completed,
                CompletedAt = DateTimeOffset.UtcNow,
                TotalRecords = skip + records.Count,
                ProcessedRecords = skip + processed,
                InsertedRecords = batch.InsertedRecords + inserted,
                UpdatedRecords = batch.UpdatedRecords + updated,
                SkippedRecords = batch.SkippedRecords + skipped,
                FailedRecords = batch.FailedRecords + failed,
                CheckpointOffset = skip + processed,
                ErrorMessage = null
            };
            await _batches.UpsertAsync(batch, cancellationToken);
            return ToResult(batch, request.FileName);
        }
        catch (OperationCanceledException)
        {
            await FailBatchAsync(batch, FmImportStatus.Cancelled, "Importação cancelada.", cancellationToken);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("{Event} import={ImportId} {Message}", AppLog.Error, batch.ImportId, ex.Message);
            await FailBatchAsync(batch, FmImportStatus.Failed, ex.Message, cancellationToken);
            throw;
        }
    }

    private async Task<(int Inserted, int Updated, int Skipped, int Failed, int Processed)> PersistAsync(
        IReadOnlyList<IncomingFmRecord> records,
        FmEntityType entityType,
        string source,
        FmImportBatch batch,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var precedence = _options.SourcePrecedence;
        var failed = 0;
        var skipped = 0;
        var inserted = 0;
        var updated = 0;
        var seen = new HashSet<long>();
        var pending = new List<IncomingFmRecord>();
        var chunkSize = Math.Clamp(_options.ChunkSize, 50, 1000);
        var processed = 0;

        async Task FlushAsync()
        {
            if (pending.Count == 0)
                return;
            if (entityType == FmEntityType.Player)
            {
                var counts = await UpsertPlayersAsync(pending.ToArray(), source, precedence, batch.ImportId, now, cancellationToken);
                inserted += counts.Inserted;
                updated += counts.Updated;
            }
            else
            {
                var counts = await UpsertClubsAsync(pending.ToArray(), source, precedence, batch.ImportId, now, cancellationToken);
                inserted += counts.Inserted;
                updated += counts.Updated;
            }

            pending.Clear();
            await _batches.UpsertAsync(
                batch with
                {
                    Status = FmImportStatus.Running,
                    TotalRecords = records.Count,
                    ProcessedRecords = processed,
                    InsertedRecords = inserted,
                    UpdatedRecords = updated,
                    SkippedRecords = skipped,
                    FailedRecords = failed,
                    CheckpointOffset = processed
                },
                cancellationToken);
        }

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            processed++;
            if (record.EntityType != entityType || record.FmUid <= 0 || string.IsNullOrWhiteSpace(record.Name))
            {
                failed++;
                continue;
            }

            if (!seen.Add(record.FmUid))
            {
                skipped++;
                continue;
            }

            pending.Add(record);
            if (pending.Count >= chunkSize)
                await FlushAsync();
        }

        await FlushAsync();
        return (inserted, updated, skipped, failed, processed);
    }

    private async Task<(int Inserted, int Updated)> UpsertPlayersAsync(
        IncomingFmRecord[] chunk,
        string source,
        IReadOnlyList<string> precedence,
        Guid batchId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await _players.GetByFmUidsAsync(chunk.Select(x => x.FmUid).ToList(), cancellationToken);
        var merged = new List<FmCatalogPlayer>(chunk.Length);
        var relatedClubs = new List<IncomingFmRecord>();
        foreach (var record in chunk)
        {
            existing.TryGetValue(record.FmUid, out var current);
            merged.Add(CatalogMerge.MergePlayer(current, record, source, precedence, batchId, now));
            if (record.ClubFmUid is > 0 && !string.IsNullOrWhiteSpace(record.ClubName))
            {
                relatedClubs.Add(record with
                {
                    EntityType = FmEntityType.Club,
                    FmUid = record.ClubFmUid.Value,
                    Name = record.ClubName
                });
            }
        }

        var counts = await _players.UpsertManyAsync(merged, cancellationToken);
        if (relatedClubs.Count > 0)
            await UpsertClubsAsync(Deduplicate(relatedClubs, FmEntityType.Club).ToArray(), source, precedence, batchId, now, cancellationToken);
        return counts;
    }

    private async Task<(int Inserted, int Updated)> UpsertClubsAsync(
        IncomingFmRecord[] chunk,
        string source,
        IReadOnlyList<string> precedence,
        Guid batchId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await _clubs.GetByFmUidsAsync(chunk.Select(x => x.FmUid).ToList(), cancellationToken);
        var merged = new List<FmCatalogClub>(chunk.Length);
        foreach (var record in chunk)
        {
            existing.TryGetValue(record.FmUid, out var current);
            merged.Add(CatalogMerge.MergeClub(current, record, source, precedence, batchId, now));
        }

        return await _clubs.UpsertManyAsync(merged, cancellationToken);
    }

    private static IReadOnlyList<IncomingFmRecord> Deduplicate(
        IEnumerable<IncomingFmRecord> records,
        FmEntityType entityType)
    {
        var byUid = new Dictionary<long, IncomingFmRecord>();
        foreach (var record in records)
        {
            if (record.EntityType != entityType)
                continue;
            byUid[record.FmUid] = record;
        }

        return byUid.Values.ToList();
    }

    private async Task<FmImportBatch> StartBatchAsync(
        ImportRequest request,
        string source,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.ResumeImportId is { } resumeId)
        {
            var existing = await _batches.GetAsync(resumeId, cancellationToken)
                ?? throw new InvalidOperationException($"Importação {resumeId} não encontrada.");
            if (existing.EntityType != request.EntityType ||
                !string.Equals(existing.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("O lote a retomar não corresponde à fonte ou ao tipo de entidade.");
            }

            var running = existing with { Status = FmImportStatus.Running, ErrorMessage = null };
            await _batches.UpsertAsync(running, cancellationToken);
            return running;
        }

        var batch = new FmImportBatch(
            Guid.NewGuid(),
            source,
            request.EntityType,
            FmImportStatus.Running,
            now,
            null,
            0, 0, 0, 0, 0, 0, 0,
            null,
            request.FileName);
        await _batches.UpsertAsync(batch, cancellationToken);
        return batch;
    }

    private async Task FailBatchAsync(
        FmImportBatch batch,
        FmImportStatus status,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _batches.UpsertAsync(
                batch with { Status = status, CompletedAt = DateTimeOffset.UtcNow, ErrorMessage = message },
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("{Event} failed to persist import status: {Message}", AppLog.Error, ex.Message);
        }
    }

    private static string ResolveSource(ImportRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Source))
            return request.Source.Trim();
        return request.File is null ? FootballSources.FootballManagerBlog : FootballSources.GenieScout26;
    }

    private string UnsupportedMessage(ImportRequest request)
    {
        if (request.File is not null)
        {
            return "Formato de exportação não suportado. Formatos suportados: " +
                   string.Join(", ", FileFormats) + ".";
        }

        return $"Nenhum importer disponível para a fonte '{ResolveSource(request)}'.";
    }

    private static FmImportResult ToResult(FmImportBatch batch, string? fileName) =>
        new(
            batch.ImportId,
            batch.Status,
            batch.TotalRecords,
            batch.ProcessedRecords,
            batch.InsertedRecords,
            batch.UpdatedRecords,
            batch.SkippedRecords,
            batch.FailedRecords,
            batch.ErrorMessage,
            fileName is null ? null : Path.GetExtension(fileName).Trim('.').ToUpperInvariant());
}
