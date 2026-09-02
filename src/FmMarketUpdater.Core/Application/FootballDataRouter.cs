using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Application;

public sealed class FootballDataRouter : IFootballDataRouter
{
    private static readonly string[] PreferredOrder =
    [
        FootballSources.ApiFootball,
        FootballSources.Sportmonks,
        FootballSources.ISports,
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
                "Nenhum provider configurado. Define ApiFootball__ApiKey, Sportmonks__ApiToken, ISports__ApiKey ou Transfermarkt__Enabled=true.");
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
                    provider.Endpoints);
            })
            .ToList();

    public IFootballDataProvider Resolve(string? source)
    {
        var key = string.IsNullOrWhiteSpace(source) ? DefaultSource : source.Trim();
        if (!_providers.TryGetValue(key, out var provider))
        {
            throw new InvalidOperationException(
                $"Fonte desconhecida: {key}. Use api-football, sportmonks, isports ou transfermarkt.");
        }

        if (!provider.IsConfigured)
            throw new InvalidOperationException(provider.MissingConfigMessage);
        return provider;
    }
}
