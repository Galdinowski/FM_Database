using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Bzzoiro;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Application;

public sealed class PublishedWindowService : IPublishedWindowService
{
    public const int PageSize = 20;

    private readonly IPublishedWindowStore _store;
    private readonly IBzzoiroWindowFeed _feed;
    private readonly ITransferSnapshotStore _snapshots;
    private readonly IOptions<BzzoiroOptions> _options;
    private readonly IWindowClock _clock;

    public PublishedWindowService(
        IPublishedWindowStore store,
        IBzzoiroWindowFeed feed,
        ITransferSnapshotStore snapshots,
        IOptions<BzzoiroOptions> options,
        IWindowClock clock)
    {
        _store = store;
        _feed = feed;
        _snapshots = snapshots;
        _options = options;
        _clock = clock;
    }

    public Task<PublishedWindowState> GetAsync(CancellationToken cancellationToken) =>
        StateAsync(cancellationToken);

    public async Task<PublishedWindowState> SetPeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        TransferPortrait.EnsurePeriod(from, to);
        var current = await _store.GetPeriodAsync(cancellationToken);
        await _store.SetPeriodAsync(from, to, cancellationToken);
        if (current is null || current.Value.From != from || current.Value.To != to)
        {
            await _store.ClearResumeAsync(cancellationToken);
            await _store.ClearStagingAsync(cancellationToken);
        }

        return await StateAsync(cancellationToken);
    }

    public async Task<PublishedWindowState> FetchAsync(CancellationToken cancellationToken)
    {
        var period = await _store.GetPeriodAsync(cancellationToken)
            ?? throw new InvalidOperationException("Define as duas datas antes de pesquisar.");
        TransferPortrait.EnsurePeriod(period.From, period.To);

        var resume = await _store.GetResumeAsync(cancellationToken);
        if (resume is not null && (resume.From != period.From || resume.To != period.To))
        {
            await _store.ClearResumeAsync(cancellationToken);
            resume = null;
        }

        var items = resume?.Items.ToList() ?? [];
        var offset = resume?.NextOffset ?? 0;
        var pages = resume?.PagesStored ?? 0;
        var complete = resume?.PayloadComplete ?? false;
        string? pause = resume?.PauseReason;
        var maxPages = Math.Clamp(_options.Value.MaxTransferPages, 1, 600);
        var attempts = 0;

        async Task<BzzoiroWindowPage> ReadOrThrow(int pageOffset)
        {
            try
            {
                return await _feed.ReadPageAsync(period.From, period.To, pageOffset, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await _store.SaveResumeAsync(
                    new WindowResume(period.From, period.To, pageOffset, pages, false, ex.Message, Dedupe(items)),
                    cancellationToken);
                throw;
            }
        }

        bool Absorb(int requested, BzzoiroWindowPage page)
        {
            if (page.Items.Count > 0)
            {
                items.AddRange(page.Items);
                pages++;
            }

            var previous = requested;
            offset = page.NextOffset;
            if (page.WindowComplete)
            {
                complete = true;
                pause = null;
                return false;
            }

            if (page.PauseReason is not null || (page.Items.Count == 0 && offset == previous))
            {
                pause = page.PauseReason ?? "A janela ainda não fechou.";
                return false;
            }

            return true;
        }

        async Task<(int Offset, BzzoiroWindowPage? Page, Exception? Error)> ReadSafe(int pageOffset)
        {
            try
            {
                return (pageOffset, await _feed.ReadPageAsync(period.From, period.To, pageOffset, cancellationToken), null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return (pageOffset, null, ex);
            }
        }

        if (!complete && pages < maxPages)
        {
            var headRequested = offset;
            var head = await ReadOrThrow(headRequested);
            attempts++;
            if (Absorb(headRequested, head))
            {
                if (head.Total is int total)
                    await ReadRemainingAsync(total, head.QuotaRemaining, headRequested);
                else
                    await ReadOneByOneAsync();
            }
        }

        if (!complete && pages >= maxPages && string.IsNullOrWhiteSpace(pause))
            pause = "A pesquisa parou no limite de páginas.";

        async Task ReadRemainingAsync(int total, int? quotaRemaining, int headRequested)
        {
            var stride = offset - headRequested;
            if (stride <= 0)
            {
                if (string.IsNullOrWhiteSpace(pause))
                    pause = "A janela ainda não fechou.";
                return;
            }

            if (offset >= total)
                return;

            var extraNeeded = (int)Math.Ceiling((total - offset) / (double)stride);
            var room = Math.Max(0, Math.Min(maxPages - pages, maxPages - attempts));
            var allowed = room;
            var limitedByQuota = false;
            if (quotaRemaining is int left)
            {
                var budget = Math.Max(0, left);
                if (budget < extraNeeded)
                    limitedByQuota = true;
                allowed = Math.Min(allowed, budget);
            }

            var planned = new List<int>(Math.Max(0, allowed));
            for (var next = offset; planned.Count < allowed && next < total; next += stride)
                planned.Add(next);

            var reached = pages + planned.Count;
            var needed = pages + extraNeeded;
            if (planned.Count == 0)
            {
                if (limitedByQuota && room > 0)
                    pause = QuotaText(reached, needed);
                return;
            }

            var results = await Task.WhenAll(planned.Select(ReadSafe));
            foreach (var result in results)
            {
                attempts++;
                if (result.Error is not null)
                {
                    await _store.SaveResumeAsync(
                        new WindowResume(period.From, period.To, result.Offset, pages, false, result.Error.Message, Dedupe(items)),
                        cancellationToken);
                    throw result.Error;
                }

                if (!Absorb(result.Offset, result.Page!))
                    return;
            }

            if (limitedByQuota && !complete && string.IsNullOrWhiteSpace(pause))
                pause = QuotaText(reached, needed);
        }

        async Task ReadOneByOneAsync()
        {
            while (pages < maxPages && attempts < maxPages && !complete)
            {
                var requested = offset;
                var page = await ReadOrThrow(requested);
                attempts++;
                if (!Absorb(requested, page))
                    return;
            }
        }

        var deduped = Dedupe(items);
        if (!complete)
        {
            await _store.SaveResumeAsync(
                new WindowResume(period.From, period.To, offset, pages, false, pause, deduped),
                cancellationToken);
            return await StateAsync(cancellationToken);
        }

        try
        {
            await _store.SaveStagingAsync(period.From, period.To, deduped, cancellationToken);
            await _store.ClearResumeAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await _store.SaveResumeAsync(
                new WindowResume(period.From, period.To, offset, pages, true, ex.Message, deduped),
                cancellationToken);
            throw;
        }

        return await StateAsync(cancellationToken);
    }

    public async Task<PublishedWindowState> SaveAsync(CancellationToken cancellationToken)
    {
        var period = await _store.GetPeriodAsync(cancellationToken)
            ?? throw new InvalidOperationException("Define as duas datas antes de gravar.");
        var staging = await _store.GetStagingAsync(cancellationToken)
            ?? throw new InvalidOperationException("Puxe a janela antes de gravar.");
        if (staging.From != period.From || staging.To != period.To)
            throw new InvalidOperationException("A pesquisa é de outro período. Puxe de novo.");

        await _store.SavePublishedAsync(staging.From, staging.To, staging.Items, cancellationToken);
        await _snapshots.SaveAsync(
            new TransferSnapshot(FootballSources.Bzzoiro, staging.From, staging.To, DateTimeOffset.UtcNow, staging.Items),
            cancellationToken);
        await _store.ClearStagingAsync(cancellationToken);
        return await StateAsync(cancellationToken);
    }

    public Task<PublishedWindowPage> SearchAsync(
        string? team,
        string? league,
        string? player,
        int page,
        CancellationToken cancellationToken) =>
        _store.QueryPublishedAsync(team, league, player, page, PageSize, cancellationToken);

    public Task<PublishedWindowPage> SearchDraftAsync(
        string? team,
        string? league,
        string? player,
        int page,
        CancellationToken cancellationToken) =>
        _store.QueryStagingAsync(team, league, player, page, PageSize, cancellationToken);

    private async Task<PublishedWindowState> StateAsync(CancellationToken cancellationToken)
    {
        var lookback = Math.Clamp(_options.Value.TransferLookbackDays, 1, TransferDateWindow.MaxSpanDays);
        var (suggestedFrom, suggestedTo) = TransferDateWindow.Resolve(null, null, lookback, _clock.Today);
        var period = await _store.GetPeriodAsync(cancellationToken);
        var resume = await _store.GetResumeAsync(cancellationToken);
        var published = await _store.QueryPublishedAsync(null, null, null, 1, 1, cancellationToken);
        var staging = await _store.GetStagingInfoAsync(cancellationToken);
        var sameResume = resume is not null && period is { } dates && resume.From == dates.From && resume.To == dates.To;
        var stagingReady = staging is not null && period is { } current && staging.Value.From == current.From && staging.Value.To == current.To;
        return new PublishedWindowState(
            suggestedFrom,
            suggestedTo,
            period?.From,
            period?.To,
            sameResume ? resume!.PagesStored : 0,
            sameResume && resume!.PayloadComplete,
            sameResume ? resume!.PauseReason : null,
            published.Published,
            published.DateFrom,
            published.DateTo,
            published.Total,
            stagingReady,
            stagingReady ? staging!.Value.Count : 0);
    }

    private static string QuotaText(int reached, int needed) =>
        $"A cota gratuita da Bzzoiro só chega para {reached} de {needed} páginas. A atualização parou na última página que deu certo.";

    private static List<ExternalTransfer> Dedupe(IReadOnlyList<ExternalTransfer> items)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ExternalTransfer>(items.Count);
        foreach (var item in items)
        {
            var key = PlayerMatchKey.Create(
                item.Source,
                item.PlayerExternalId,
                item.Date,
                item.From?.ExternalId,
                item.To?.ExternalId);
            if (seen.Add(key))
                result.Add(item);
        }

        return result;
    }
}
