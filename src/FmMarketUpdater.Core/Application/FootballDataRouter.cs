using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class FootballDataRouter : IFootballDataRouter
{
    private static readonly string[] PreferredOrder =
    [
        FootballSources.ApiFootball,
        FootballSources.Bzzoiro,
        FootballSources.Transfermarkt
    ];

    private readonly IReadOnlyDictionary<string, IFootballDataProvider> _providers;

    public FootballDataRouter(IEnumerable<IFootballDataProvider> providers)
    {
        _providers = providers.ToDictionary(p => p.Source, StringComparer.OrdinalIgnoreCase);
    }

    public string DefaultSource
    {
        get
        {
            foreach (var source in PreferredOrder)
            {
                if (_providers.TryGetValue(source, out var provider) && provider.IsConfigured)
                    return source;
            }

            throw new InvalidOperationException(
                "Nenhum provider configurado. Define ApiFootball__ApiKey, Bzzoiro__ApiToken ou Transfermarkt__Enabled=true.");
        }
    }

    public string DefaultLatestSource
    {
        get
        {
            foreach (var source in PreferredOrder)
            {
                if (_providers.TryGetValue(source, out var provider) &&
                    provider.IsConfigured &&
                    provider.SupportsLatestTransfers)
                    return source;
            }

            throw new InvalidOperationException(
                "Nenhum provider com feed global de transferências está configurado. Define Bzzoiro__ApiToken.");
        }
    }

    public IReadOnlyList<FootballProviderInfo> Describe() =>
        PreferredOrder
            .Where(_providers.ContainsKey)
            .Select(source =>
            {
                var provider = _providers[source];
                return new FootballProviderInfo(
                    provider.Source,
                    provider.DisplayName,
                    provider.OfficialApi,
                    provider.IsConfigured,
                    provider.FreeTierNote,
                    provider.Endpoints,
                    provider.SupportsLatestTransfers,
                    provider.SupportsLeagueFilter,
                    provider.SupportsTransferWindow,
                    provider.TransferLookbackDays);
            })
            .ToList();

    public async Task<IReadOnlyList<FootballIntegrationStatus>> ProbeAsync(CancellationToken cancellationToken)
    {
        var described = Describe();
        var probes = await Task.WhenAll(described.Select(info => _providers[info.Source].ProbeAsync(cancellationToken)));
        return described
            .Select((info, index) => new FootballIntegrationStatus(info, probes[index].Status, probes[index].Detail))
            .ToList();
    }

    public IFootballDataProvider Resolve(string? source)
    {
        var key = string.IsNullOrWhiteSpace(source) ? DefaultSource : source.Trim();
        if (!_providers.TryGetValue(key, out var provider))
        {
            throw new InvalidOperationException(
                $"Fonte desconhecida: {key}. Use api-football, bzzoiro ou transfermarkt.");
        }

        if (!provider.IsConfigured)
            throw new InvalidOperationException(provider.MissingConfigMessage);
        return provider;
    }
}
