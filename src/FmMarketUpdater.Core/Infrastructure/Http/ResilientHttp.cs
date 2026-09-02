using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FmMarketUpdater.Core.Infrastructure.Http;

internal sealed class ResilientHttp
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate;
    private readonly string _providerName;

    public ResilientHttp(HttpClient http, ILogger logger, string providerName, int maxConcurrency)
    {
        _http = http;
        _logger = logger;
        _providerName = providerName;
        _gate = new SemaphoreSlim(Math.Max(1, maxConcurrency));
    }

    public async Task<JsonDocument> GetJsonAsync(string relative, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var response = await SendWithRetryAsync(relative, cancellationToken);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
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
                var delay = last.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                _logger.LogWarning("{Provider} 429 on {Path}. Waiting {Delay}.", _providerName, path, delay);
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if ((int)last.StatusCode >= 500)
            {
                _logger.LogWarning("{Provider} {Status} on {Path}. Retry {Attempt}.", _providerName, (int)last.StatusCode, path, attempt + 1);
                await Task.Delay(TimeSpan.FromMilliseconds(400 * (attempt + 1)), cancellationToken);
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

    private static string TrimBody(string body)
    {
        var trimmed = body.ReplaceLineEndings(" ").Trim();
        return trimmed.Length <= 280 ? trimmed : trimmed[..280];
    }
}
