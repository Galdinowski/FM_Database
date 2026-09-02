using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Infrastructure.ApiFootball;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Mapping;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FmMarketUpdater",
            "app.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
        services.AddScoped<IPlayerIdentityStore, SqlitePlayerIdentityStore>();
        services.AddScoped<ITransferExportService, TransferExportService>();

        services.AddHttpClient<IFootballDataProvider, ApiFootballProvider>((provider, client) =>
        {
            var options = configuration.GetSection(ApiFootballOptions.SectionName).Get<ApiFootballOptions>()
                          ?? new ApiFootballOptions();
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.Add("x-apisports-key", options.ApiKey);
        });

        return services;
    }
}
