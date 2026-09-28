using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.ApiFootball;
using FmMarketUpdater.Core.Infrastructure.Bzzoiro;
using FmMarketUpdater.Core.Infrastructure.FmXml;
using FmMarketUpdater.Core.Infrastructure.Mapping;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using FmMarketUpdater.Core.Infrastructure.FootballManager;
using FmMarketUpdater.Core.Infrastructure.Http;
using FmMarketUpdater.Core.Infrastructure.FmMemory;
using FmMarketUpdater.Core.Infrastructure.Paths;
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
        services.Configure<MatchingOptions>(configuration.GetSection(MatchingOptions.SectionName));
        services.Configure<HttpCacheOptions>(configuration.GetSection(HttpCacheOptions.SectionName));
        services.AddSingleton(sp => MatchScorer.FromOptions(sp.GetRequiredService<IOptions<MatchingOptions>>().Value));
        services.AddSingleton(sp => new HttpCachePolicy(sp.GetRequiredService<IOptions<HttpCacheOptions>>().Value));
        services.AddSingleton<IAppMetrics, MemoryAppMetrics>();
        services.AddSingleton<IEditorPathLocator, EditorDataPathLocator>();
        services.AddSingleton<IChangeSetValidator, ChangeSetValidator>();
        services.Configure<ApiFootballOptions>(configuration.GetSection(ApiFootballOptions.SectionName));
        services.Configure<BzzoiroOptions>(configuration.GetSection(BzzoiroOptions.SectionName));
        services.Configure<TransfermarktOptions>(configuration.GetSection(TransfermarktOptions.SectionName));
        services.Configure<FootballManagerImportOptions>(configuration.GetSection(FootballManagerImportOptions.SectionName));
        services.Configure<FootballManagerBlogOptions>(configuration.GetSection(FootballManagerBlogOptions.SectionName));

        var dbPath = configuration["Sqlite:DataSource"];
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FmMarketUpdater",
                "app.db");
        }

        var directory = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
        services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
        services.AddScoped<IPlayerIdentityStore, SqlitePlayerIdentityStore>();
        services.AddScoped<SqliteFmPlayerCatalog>();
        services.AddScoped<IFmPlayerCatalog>(sp => sp.GetRequiredService<SqliteFmPlayerCatalog>());
        services.AddScoped<IFmCatalogPlayerStore>(sp => sp.GetRequiredService<SqliteFmPlayerCatalog>());
        services.AddScoped<IFmClubStore, SqliteFmClubStore>();
        services.AddScoped<IFmImportBatchStore, SqliteFmImportBatchStore>();
        services.AddScoped<IPlayerMatchStore, SqlitePlayerMatchStore>();
        services.AddScoped<IHttpResponseCache, SqliteHttpCache>();
        services.AddScoped<ISyncCursorStore, SqliteSyncCursorStore>();
        services.AddScoped<ITransferSnapshotStore, SqliteTransferSnapshotStore>();
        services.AddScoped<IPublishedWindowStore, SqlitePublishedWindowStore>();
        services.AddScoped<IPublishedWindowService, PublishedWindowService>();
        services.AddScoped<IReviewStore, SqliteReviewStore>();
        services.AddScoped<IReviewArchive, ReviewArchive>();
        services.AddScoped<ISavedDatabaseStore, SqliteSavedDatabaseStore>();
        services.AddScoped<ISavedDatabaseArchive, SavedDatabaseArchive>();
        services.AddSingleton<IWindowClock, SystemWindowClock>();
        services.AddScoped<IHttpCacheContext, HttpCacheContext>();
        services.AddScoped<IPlayerMatchService, PlayerMatchService>();
        services.AddScoped<ITransferFetchNotice, TransferFetchNotice>();
        services.AddScoped<ITransferSearchService, TransferSearchService>();
        services.AddScoped<ITransferExportService, TransferExportService>();
        services.AddSingleton<IFmLiveDatabase, FmLiveDatabaseReader>();
        services.AddSingleton<IFmLiveEditor, FmLiveEditor>();
        services.AddScoped<IDatabaseMapService, DatabaseMapService>();
        services.AddScoped<IFootballDataRouter, FootballDataRouter>();

        services.AddHttpClient<ApiFootballProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<ApiFootballOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", options.ApiKey);
        });
        services.AddHttpClient<BzzoiroProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<BzzoiroOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
            client.Timeout = TimeSpan.FromMinutes(2);
            if (!string.IsNullOrWhiteSpace(options.ApiToken))
                client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Token {options.ApiToken}");
        });
        services.AddScoped<IBzzoiroWindowFeed>(sp => sp.GetRequiredService<BzzoiroProvider>());
        services.AddHttpClient<TransfermarktProvider>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<TransfermarktOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", options.ApiKey);
        });

        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<ApiFootballProvider>());
        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<BzzoiroProvider>());
        services.AddTransient<IFootballDataProvider>(sp => sp.GetRequiredService<TransfermarktProvider>());

        services.AddHttpClient<FootballManagerBlogClient>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<FootballManagerBlogOptions>>().Value;
            ApplyHttpDefaults(client, options.BaseUrl);
        });
        services.AddTransient<IFootballManagerDataImporter, FootballManagerBlogImporter>();
        services.AddTransient<IFootballManagerDataImporter, GenieScoutFileImporter>();
        services.AddTransient<IFootballManagerDataImporter, FmmeClubImporter>();
        services.AddScoped<IFootballManagerImportService, FootballManagerImportService>();

        return services;
    }

    private static void ApplyHttpDefaults(HttpClient client, string baseUrl)
    {
        client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }
}
