using FmMarketUpdater.Core.Application;

namespace FmMarketUpdater.Core.Infrastructure.Http;

public sealed class HttpCachePolicy
{
    private readonly HttpCacheOptions _options;

    public HttpCachePolicy(HttpCacheOptions options)
    {
        _options = options;
    }

    public TimeSpan TransferTtl => TimeSpan.FromHours(Math.Max(1, _options.TransferTtlHours));

    public TimeSpan ForRelative(string relative)
    {
        var path = FootballJson.PathWithoutQuery(relative).ToLowerInvariant();
        if (path.Contains("transfer", StringComparison.Ordinal))
            return TransferTtl;
        if (path.Contains("player", StringComparison.Ordinal))
            return TimeSpan.FromHours(Math.Max(1, _options.PlayerTtlHours));
        if (path.Contains("team", StringComparison.Ordinal) || path.Contains("club", StringComparison.Ordinal))
            return TimeSpan.FromHours(Math.Max(1, _options.TeamTtlHours));
        return TransferTtl;
    }
}
