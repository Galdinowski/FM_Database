using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FmMarketUpdater.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"fm-api-{Guid.NewGuid():N}.db");
    public IFootballDataProvider? Provider { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Sqlite:DataSource", DbPath);
        builder.UseSetting("ApiFootball:ApiKey", "");
        builder.UseSetting("Bzzoiro:ApiToken", "");
        builder.UseSetting("Transfermarkt:Enabled", "false");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            for (var i = config.Sources.Count - 1; i >= 0; i--)
            {
                if (config.Sources[i].GetType().Name.Contains("UserSecrets", StringComparison.Ordinal))
                    config.Sources.RemoveAt(i);
            }

            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sqlite:DataSource"] = DbPath,
                ["ApiFootball:ApiKey"] = "",
                ["Bzzoiro:ApiToken"] = "",
                ["Transfermarkt:Enabled"] = "false"
            });
        });
        builder.ConfigureTestServices(services =>
        {
            foreach (var descriptor in services
                .Where(d => d.ServiceType == typeof(AppDbContext) || d.ServiceType == typeof(DbContextOptions<AppDbContext>))
                .ToList())
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={DbPath}"));

            if (Provider is null)
                return;

            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IFootballDataProvider)).ToList())
                services.Remove(descriptor);
            services.AddSingleton(Provider);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var leftover in new[] { DbPath, DbPath + "-wal", DbPath + "-shm" })
        {
            try { File.Delete(leftover); } catch (IOException) { }
        }
    }
}

public sealed class StubFootballProvider : IFootballDataProvider
{
    public string Source => FootballSources.ApiFootball;
    public string DisplayName => "API-Football";
    public bool OfficialApi => true;
    public bool IsConfigured => true;
    public bool SupportsLatestTransfers => true;
    public string FreeTierNote => "test stub";
    public IReadOnlyList<string> Endpoints => ["GET /transfers?team="];
    public string MissingConfigMessage => "missing";

    public Task<IReadOnlyList<ExternalClub>> SearchTeamsAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalClub>>(
            [new ExternalClub(Source, "50", "Manchester City")]);

    public Task<IReadOnlyList<ExternalPlayer>> GetPlayersByTeamAsync(string teamId, int? season, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalPlayer>>(
        [
            new ExternalPlayer(Source, "276", "Neymar", new DateOnly(1992, 2, 5), "Brazil", "85", "Paris Saint Germain")
        ]);

    public Task<IReadOnlyList<ExternalPlayer>> SearchPlayersAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalPlayer>>([]);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByTeamAsync(string teamId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalTransfer>>(
        [
            new ExternalTransfer(
                Source, "276", "Neymar", new DateOnly(2017, 8, 3), "Transfer",
                new ExternalClub(Source, "50", "Manchester City"),
                new ExternalClub(Source, "85", "Paris Saint Germain"))
        ]);

    public Task<IReadOnlyList<ExternalTransfer>> GetTransfersByPlayerAsync(string playerId, CancellationToken cancellationToken) =>
        GetTransfersByTeamAsync(playerId, cancellationToken);

    public Task<IReadOnlyList<ExternalTransfer>> GetLatestTransfersAsync(CancellationToken cancellationToken) =>
        GetTransfersByTeamAsync("latest", cancellationToken);
}
