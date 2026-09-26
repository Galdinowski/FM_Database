namespace FmMarketUpdater.Core.Application;

public static class ContractWage
{
    public static long? WeeklyFromAnnual(long? annualEur)
    {
        if (annualEur is null or <= 0)
            return null;
        return (annualEur.Value + 26) / 52;
    }
}
