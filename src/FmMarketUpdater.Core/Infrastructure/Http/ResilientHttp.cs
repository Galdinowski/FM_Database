using System.Net;
using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using Microsoft.Extensions.Logging;

namespace FmMarketUpdater.Core.Infrastructure.Http;

internal sealed class ResilientHttp
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate;
    private readonly string _providerName;
    private readonly IHttpResponseCache? _cache;
    private readonly IHttpCacheContext? _cacheContext;
    private readonly HttpCachePolicy? _policy;
    private readonly IAppMetrics? _metrics;

    public ResilientHttp(
        HttpClient http,
        ILogger logger,
        string providerName,
        int maxConcurrency,
        IHttpResponseCache? cache = null,
        IHttpCacheContext? cacheContext = null,
        HttpCachePolicy? policy = null,
        IAppMetrics? metrics = null)
    {
        _http = http;
        _logger = logger;
        _providerName = providerName;
        _gate = new SemaphoreSlim(Math.Max(1, maxConcurrency));
        _cache = cache;
        _cacheContext = cacheContext;
        _policy = policy;
        _metrics = metrics;
    }

    public async Task<(JsonDocument Document, int? QuotaRemaining)> GetLiveJsonAsync(
        string relative,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _logger.LogInformation("{Event} provider={Provider} path={Path}", AppLog.ProviderRequest, _providerName, FootballJson.PathWithoutQuery(relative));
            _metrics?.IncrementProviderRequest();
            using var response = await SendWithRetryAsync(relative, cancellationToken);
            var remaining = ReadQuotaRemaining(response);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (_cache is not null)
            {
                var ttl = _policy?.ForRelative(relative) ?? TimeSpan.FromHours(12);
                await _cache.SetAsync(_providerName, FootballJson.CacheKey(relative), body, ttl, cancellationToken);
            }

            return (JsonDocument.Parse(body), remaining);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<JsonDocument> GetJsonAsync(string relative, CancellationToken cancellationToken)
    {
        var cacheKey = FootballJson.CacheKey(relative);
        if (_cache is not null && _cacheContext is not { Bypass: true })
        {
            var hit = await _cache.GetAsync(_providerName, cacheKey, cancellationToken);
            if (hit is not null)
                return JsonDocument.Parse(hit);
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _logger.LogInformation("{Event} provider={Provider} path={Path}", AppLog.ProviderRequest, _providerName, FootballJson.PathWithoutQuery(relative));
            _metrics?.IncrementProviderRequest();
            using var response = await SendWithRetryAsync(relative, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (_cache is not null)
            {
                var ttl = _policy?.ForRelative(relative) ?? TimeSpan.FromHours(12);
                await _cache.SetAsync(_providerName, cacheKey, body, ttl, cancellationToken);
            }

            return JsonDocument.Parse(body);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(string relative, CancellationToken cancellationToken)
    {
        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            last?.Dispose();
            last = await _http.GetAsync(relative, cancellationToken);
            var path = FootballJson.PathWithoutQuery(relative);

            if (last.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _metrics?.IncrementRateLimit();
                var body = await last.Content.ReadAsStringAsync(cancellationToken);
                var wait = last.Headers.RetryAfter?.Delta;
                if (body.Contains("taster_exhausted", StringComparison.OrdinalIgnoreCase) ||
                    wait is { } pause && pause > TimeSpan.FromMinutes(2))
                {
                    throw new DailyQuotaException(
                        "A cota gratuita da Bzzoiro acabou. A atualização parou na última página que deu certo.");
                }

                var delay = Jitter(wait ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1)));
                _logger.LogWarning("{Event} {Provider} 429 on {Path}. Waiting {Delay}.", AppLog.Error, _providerName, path, delay);
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if ((int)last.StatusCode >= 500)
            {
                var delay = Jitter(TimeSpan.FromMilliseconds(400 * (attempt + 1)));
                _logger.LogWarning("{Event} {Provider} {Status} on {Path}. Retry {Attempt}.", AppLog.Error, _providerName, (int)last.StatusCode, path, attempt + 1);
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if (!last.IsSuccessStatusCode)
            {
                var body = await last.Content.ReadAsStringAsync(cancellationToken);
                throw new InvalidOperationException(
                    $"{_providerName} rejected {path} ({(int)last.StatusCode}): {TrimBody(body)}");
            }

            return last;
        }

        last!.EnsureSuccessStatusCode();
        return last;
    }

    private static TimeSpan Jitter(TimeSpan delay)
    {
        var extra = Random.Shared.Next(50, 250);
        return delay + TimeSpan.FromMilliseconds(extra);
    }

    internal static int? ReadQuotaRemaining(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("RateLimit", out var values))
            return null;
        var header = string.Join(",", values);
        var marker = header.IndexOf("r=", StringComparison.Ordinal);
        if (marker < 0)
            return null;
        var start = marker + 2;
        var end = start;
        while (end < header.Length && char.IsDigit(header[end]))
            end++;
        return end > start && int.TryParse(header.AsSpan(start, end - start), out var remaining) ? remaining : null;
    }

    private static string TrimBody(string body)
    {
        var trimmed = body.ReplaceLineEndings(" ").Trim();
        return trimmed.Length <= 280 ? trimmed : trimmed[..280];
    }
}
