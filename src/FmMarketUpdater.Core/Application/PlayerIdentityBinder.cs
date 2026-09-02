using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public static class PlayerIdentityBinder
{
    public static PlayerIdentity Bind(
        string? source,
        string? externalPlayerId,
        int? apiFootballPlayerId,
        long fmPlayerShortId,
        string? displayName)
    {
        var resolvedSource = string.IsNullOrWhiteSpace(source)
            ? FootballSources.ApiFootball
            : source.Trim();
        var external = string.IsNullOrWhiteSpace(externalPlayerId)
            ? apiFootballPlayerId?.ToString()
            : externalPlayerId.Trim();
        if (string.IsNullOrWhiteSpace(external))
            throw new InvalidOperationException("Provide externalPlayerId (or apiFootballPlayerId for API-Football).");
        if (fmPlayerShortId <= 0)
            throw new InvalidOperationException("fmPlayerShortId must be the FM Unique ID (short).");

        return new PlayerIdentity(resolvedSource, external, fmPlayerShortId, displayName);
    }
}
