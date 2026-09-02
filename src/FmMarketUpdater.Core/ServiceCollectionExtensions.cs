using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Infrastructure.ApiFootball;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.ISports;
using FmMarketUpdater.Core.Infrastructure.Mapping;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using FmMarketUpdater.Core.Infrastructure.Sportmonks;
using FmMarketUpdater.Core.Infrastructure.Transfermarkt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFmMarketUpdater(this IServiceCollection services, IConfiguration configuration)
    {
        var mappingDir = JsonNameMapCatalog.ResolveMappingDirectory();
        var clubs = new JsonNameMapCatalog("club", Path.Combine(mappingDir, "club.json"));
        var nations = new JsonNameMapCatalog("nation", Path.Combine(mappingDir, "nation.json"));
        var competitions = new JsonNameMapCatalog("competition", Path.Combine(mappingDir, "competition.json"));

        services.AddSingleton<IClubCatalog>(clubs);
        services.AddSingleton<INationCatalog>(nations);
        services.AddSingleton<ICompetitionCatalog>(competitions);
        services.AddSingleton<IEditorXmlExporter, EditorXmlExporter>();
        services.AddSingleton<MatchScorer>();
        services.Configure<ApiFootballOptions>(configuration.GetSection(ApiFootballOptions.SectionName));
        services.Configure<SportmonksOptions>(configuration.GetSection(SportmonksOptions.SectionName));
        services.Configure<ISportsOptions>(configuration.GetSection(ISportsOptions.SectionName));
        services.Configure<TransfermarktOptions>(configuration.GetSection(TransfermarktOptions.SectionName));

        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FmMarketUpdater",
            "app.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
        services.AddScoped<IPlayerIdentityStore, SqlitePlayerIdentityStore>();
        services.AddScoped<ITransferExportService, TransferExportService>();
        services.AddScoped<IFootballDataRouter, FootballDataRouter>();

        services.AddHttpClient<ApiFootballProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<ApiFootballOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", options.ApiKey);
        });
        services.AddHttpClient<SportmonksProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<SportmonksOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
        });
        services.AddHttpClient<ISportsProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<ISportsOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
        });
        services.AddHttpClient<TransfermarktProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<TransfermarktOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", options.ApiKey);
        });

        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<ApiFootballProvider>());
        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<SportmonksProvider>());
        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<ISportsProvider>());
        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<TransfermarktProvider>());

        return services;
    }

    private static void ApplyHttpDefaults(HttpClient client, string baseUrl)
    {
        client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }
}
