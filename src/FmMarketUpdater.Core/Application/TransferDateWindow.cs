namespace FmMarketUpdater.Core.Application;

public static class TransferDateWindow
{
    public const int DefaultLookbackDays = 30;
    public const int MaxSpanDays = 365;

    public static (DateOnly From, DateOnly To) Resolve(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        int defaultLookbackDays,
        DateOnly today)
    {
        var to = dateTo ?? today;
        if (to > today)
            to = today;

        var lookback = Math.Clamp(defaultLookbackDays, 1, MaxSpanDays);
        var from = dateFrom ?? to.AddDays(-lookback);
        if (from > to)
            throw new InvalidOperationException("A data inicial não pode ser depois da data final.");
        if (to.DayNumber - from.DayNumber > MaxSpanDays)
            throw new InvalidOperationException($"O intervalo não pode exceder {MaxSpanDays} dias.");

        return (from, to);
    }
}
