namespace FmMarketUpdater.Core.Application;

public static class PlayerMatchKey
{
    public static string Create(
        string source,
        string externalPlayerId,
        DateOnly? date,
        string? fromApiId,
        string? toApiId) =>
        string.Join('|',
            source.Trim(),
            externalPlayerId.Trim(),
            date?.ToString("yyyy-MM-dd") ?? "",
            fromApiId?.Trim() ?? "",
            toApiId?.Trim() ?? "");
}
