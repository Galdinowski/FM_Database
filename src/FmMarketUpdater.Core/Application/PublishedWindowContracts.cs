using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed record BzzoiroWindowPage(
    IReadOnlyList<ExternalTransfer> Items,
    int NextOffset,
    bool WindowComplete,
    string? PauseReason,
    int? Total = null,
    int? QuotaRemaining = null);

public interface IBzzoiroWindowFeed
{
    Task<BzzoiroWindowPage> ReadPageAsync(DateOnly from, DateOnly to, int offset, CancellationToken cancellationToken);
}

public sealed record WindowResume(
    DateOnly From,
    DateOnly To,
    int NextOffset,
    int PagesStored,
    bool PayloadComplete,
    string? PauseReason,
    IReadOnlyList<ExternalTransfer> Items);

public sealed record WindowStaging(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ExternalTransfer> Items);

public sealed record PublishedWindowPage(
    int Page,
    int PageSize,
    int Total,
    int PageCount,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    bool Published,
    IReadOnlyList<ExternalTransfer> Items);

public sealed record PublishedWindowState(
    DateOnly SuggestedFrom,
    DateOnly SuggestedTo,
    DateOnly? PeriodFrom,
    DateOnly? PeriodTo,
    int ResumePages,
    bool ResumeComplete,
    string? PauseReason,
    bool Published,
    DateOnly? PublishedFrom,
    DateOnly? PublishedTo,
    int StoredCount,
    bool StagingReady,
    int StagingCount);

public interface IPublishedWindowStore
{
    Task<(DateOnly From, DateOnly To)?> GetPeriodAsync(CancellationToken cancellationToken);
    Task SetPeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task ClearResumeAsync(CancellationToken cancellationToken);
    Task ClearStagingAsync(CancellationToken cancellationToken);
    Task<WindowResume?> GetResumeAsync(CancellationToken cancellationToken);
    Task SaveResumeAsync(WindowResume resume, CancellationToken cancellationToken);
    Task<WindowStaging?> GetStagingAsync(CancellationToken cancellationToken);
    Task SaveStagingAsync(DateOnly from, DateOnly to, IReadOnlyList<ExternalTransfer> items, CancellationToken cancellationToken);
    Task<(DateOnly From, DateOnly To, int Count)?> GetStagingInfoAsync(CancellationToken cancellationToken);
    Task<PublishedWindowPage> QueryStagingAsync(
        string? team,
        string? league,
        string? player,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task SavePublishedAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ExternalTransfer> items,
        CancellationToken cancellationToken);
    Task<PublishedWindowPage> QueryPublishedAsync(
        string? team,
        string? league,
        string? player,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}

public interface IWindowClock
{
    DateOnly Today { get; }
}

public sealed class SystemWindowClock : IWindowClock
{
    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
}

public interface IPublishedWindowService
{
    Task<PublishedWindowState> GetAsync(CancellationToken cancellationToken);
    Task<PublishedWindowState> SetPeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<PublishedWindowState> FetchAsync(CancellationToken cancellationToken);
    Task<PublishedWindowState> SaveAsync(CancellationToken cancellationToken);
    Task<PublishedWindowPage> SearchAsync(string? team, string? league, string? player, int page, CancellationToken cancellationToken);
    Task<PublishedWindowPage> SearchDraftAsync(string? team, string? league, string? player, int page, CancellationToken cancellationToken);
}
