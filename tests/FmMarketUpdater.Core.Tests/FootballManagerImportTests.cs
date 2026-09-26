using System.Net;
using System.Text;
using System.Text.Json;
using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.FootballManager;
using FmMarketUpdater.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Tests;

public sealed class GenieScoutFileParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void Csv_ReadsPlayersAndSkipsInvalidUid()
    {
        var records = GenieScoutFileParser.Parse(Fixture("genie-scout-players.csv"), FmEntityType.Player, "players.csv", "text/csv", 100);
        records.Should().HaveCount(3);
        records[0].FmUid.Should().Be(19302146);
        records[0].Name.Should().Be("Vinícius Júnior");
        records[0].ClubFmUid.Should().Be(1736);
        records[0].DateOfBirth.Should().Be(new DateOnly(2000, 7, 12));
        records.Should().Contain(row => row.FmUid == 85139014 && row.Name == "Kylian Mbappé");
    }

    [Fact]
    public void TxtAndHtml_ReadUniqueId()
    {
        var txt = GenieScoutFileParser.Parse(Fixture("genie-scout-players.txt"), FmEntityType.Player, "players.txt", "text/plain", 100);
        txt.Should().ContainSingle(row => row.FmUid == 28049320 && row.Name == "Harry Kane");

        var html = GenieScoutFileParser.Parse(Fixture("genie-scout-players.html"), FmEntityType.Player, "players.html", "text/html", 100);
        html.Should().ContainSingle(row => row.FmUid == 29179241 && row.ClubFmUid == 679);
    }

    [Fact]
    public void Csv_ReadsClubs()
    {
        var clubs = GenieScoutFileParser.Parse(Fixture("genie-scout-clubs.csv"), FmEntityType.Club, "clubs.csv", "text/csv", 100);
        clubs.Should().Contain(row => row.FmUid == 679 && row.Name == "Manchester City" && row.Country == "England");
    }

    [Fact]
    public void EmptyFile_Throws()
    {
        var act = () => GenieScoutFileParser.Parse("   ", FmEntityType.Player, "players.csv", "text/csv", 100);
        act.Should().Throw<InvalidOperationException>().WithMessage("*vazio*");
    }

    [Fact]
    public void MissingUniqueIdColumn_Throws()
    {
        var act = () => GenieScoutFileParser.Parse("Name,Club\nA,B\n", FmEntityType.Player, "players.csv", "text/csv", 100);
        act.Should().Throw<InvalidOperationException>().WithMessage("*Unique ID*");
    }

    [Fact]
    public void UnknownFormat_Throws()
    {
        var act = () => GenieScoutFileParser.DetectFormat("players.xlsx", "application/vnd.ms-excel", "PK");
        act.Should().Throw<InvalidOperationException>().WithMessage("*CSV, TXT, HTML*");
    }

    [Fact]
    public void HtmlContent_IsDetectedEvenWithCsvExtension()
    {
        GenieScoutFileParser.DetectFormat("players.csv", "text/csv", "<html><table>").Should().Be("html");
    }
}

public sealed class CatalogMergeTests
{
    [Fact]
    public void Merge_DoesNotOverwriteFmUidOrWeakerSourceFields()
    {
        var precedence = new[] { FootballSources.GenieScout26, FootballSources.FootballManagerBlog };
        var now = DateTimeOffset.Parse("2026-09-09T12:00:00Z");
        var first = CatalogMerge.MergePlayer(
            null,
            new IncomingFmRecord(FmEntityType.Player, 19302146, "Vinícius Júnior", new DateOnly(2000, 7, 12), "Brazil", "AML", "Real Madrid", 1736),
            FootballSources.GenieScout26,
            precedence,
            Guid.NewGuid(),
            now);

        var weaker = CatalogMerge.MergePlayer(
            first,
            new IncomingFmRecord(FmEntityType.Player, 19302146, "Vini Jr", Nationality: "Brasil", Position: "ST", ClubName: "Madrid"),
            FootballSources.FootballManagerBlog,
            precedence,
            Guid.NewGuid(),
            now.AddHours(1));

        weaker.FmUid.Should().Be(19302146);
        weaker.Name.Should().Be("Vinícius Júnior");
        weaker.DateOfBirth.Should().Be(new DateOnly(2000, 7, 12));
        weaker.Position.Should().Be("AML");
        weaker.Source.Should().Be(FootballSources.GenieScout26);
        weaker.LastSeenAt.Should().Be(now.AddHours(1));
    }
}

public sealed class FootballManagerBlogClientTests
{
    [Fact]
    public void Parse_PlayerAndClubJson()
    {
        using var players = JsonDocument.Parse(
            """{"results":[{"fm_uid":85139014,"name":"Kylian Mbappé","club_name":"Real Madrid","nation":"France","position_summary":"AML, ST"}]}""");
        var parsed = FootballManagerBlogClient.Parse(players.RootElement, FmEntityType.Player);
        parsed.Should().ContainSingle();
        parsed[0].FmUid.Should().Be(85139014);
        parsed[0].ClubName.Should().Be("Real Madrid");

        using var clubs = JsonDocument.Parse(
            """{"results":[{"fm_uid":679,"name":"Man City","competition_uid":1,"competition_name":"Premier League"}]}""");
        FootballManagerBlogClient.Parse(clubs.RootElement, FmEntityType.Club)[0].FmUid.Should().Be(679);
    }

    [Fact]
    public async Task Search_ValidJson_ReturnsPlayers()
    {
        var client = CreateClient((_, _) => Json("{\"results\":[{\"fm_uid\":85139014,\"name\":\"Kylian Mbappé\"}]}"));
        var rows = await client.SearchAsync(FmEntityType.Player, "mbappe", CancellationToken.None);
        rows.Should().ContainSingle(row => row.FmUid == 85139014);
    }

    [Fact]
    public async Task Search_404_Throws()
    {
        var client = CreateClient((_, _) => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("missing")
        });
        var act = async () => await client.SearchAsync(FmEntityType.Player, "x", CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*404*");
    }

    [Fact]
    public async Task Search_429ThenSuccess_Retries()
    {
        var calls = 0;
        var client = CreateClient((_, _) =>
        {
            calls++;
            if (calls == 1)
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            return Json("{\"results\":[{\"fm_uid\":1,\"name\":\"A\"}]}");
        });
        var rows = await client.SearchAsync(FmEntityType.Player, "a", CancellationToken.None);
        rows.Should().ContainSingle();
        calls.Should().Be(2);
    }

    [Fact]
    public async Task Search_500ThenSuccess_Retries()
    {
        var calls = 0;
        var client = CreateClient((_, _) =>
        {
            calls++;
            if (calls == 1)
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            return Json("{\"results\":[]}");
        });
        (await client.SearchAsync(FmEntityType.Player, "a", CancellationToken.None)).Should().BeEmpty();
        calls.Should().Be(2);
    }

    [Fact]
    public async Task Search_Timeout_IsCancelled()
    {
        var client = CreateClient(async (request, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return Json("{\"results\":[]}");
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        var act = async () => await client.SearchAsync(FmEntityType.Player, "a", cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private static FootballManagerBlogClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) =>
        new(
            new HttpClient(new StubHandler(handler)) { BaseAddress = new Uri("https://database.footballmanagerblog.org/") },
            Options.Create(new FootballManagerBlogOptions()),
            NullLogger<FootballManagerBlogClient>.Instance);

    private static FootballManagerBlogClient CreateClient(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler) =>
        CreateClient((request, _) => Task.FromResult(handler(request, CancellationToken.None)));

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _send(request, cancellationToken);
    }
}

public sealed class FootballManagerImportServiceTests : IDisposable
{
    private readonly string _path;
    private readonly AppDbContext _db;
    private readonly FootballManagerImportService _service;

    public FootballManagerImportServiceTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"fm-import-{Guid.NewGuid():N}.db");
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);
        AppSchema.Ensure(_db);
        var players = new SqliteFmPlayerCatalog(_db);
        _service = new FootballManagerImportService(
            [new GenieScoutFileImporter(Options.Create(new FootballManagerImportOptions()))],
            players,
            new SqliteFmClubStore(_db),
            new SqliteFmImportBatchStore(_db),
            Options.Create(new FootballManagerImportOptions { ChunkSize = 50 }),
            NullLogger<FootballManagerImportService>.Instance);
    }

    [Fact]
    public async Task Import_InsertUpdateAndIdempotent()
    {
        var csv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "genie-scout-players.csv"));
        var first = await ImportCsv(csv);
        first.Status.Should().Be(FmImportStatus.Completed);
        first.InsertedRecords.Should().Be(2);
        first.UpdatedRecords.Should().Be(0);

        var second = await ImportCsv(csv);
        second.InsertedRecords.Should().Be(0);
        second.UpdatedRecords.Should().Be(2);

        var player = await _service.GetPlayerAsync(19302146, CancellationToken.None);
        player.Should().NotBeNull();
        player!.Name.Should().Be("Vinícius Júnior");
        player.NormalizedName.Should().Be("vinicius junior");
        player.ClubFmUid.Should().Be(1736);
        (await _service.SearchPlayersAsync("Vinícius", 10, CancellationToken.None)).Should().ContainSingle();

        var club = await _service.GetClubAsync(1736, CancellationToken.None);
        club!.Name.Should().Be("Real Madrid");
    }

    [Fact]
    public async Task Import_UnknownFormat_Fails()
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a table"));
        var act = async () => await _service.ImportAsync(
            new ImportRequest(FootballSources.GenieScout26, FmEntityType.Player, File: stream, FileName: "players.bin"),
            CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*CSV, TXT, HTML*");
    }

    private async Task<FmImportResult> ImportCsv(string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        await using var stream = new MemoryStream(bytes);
        return await _service.ImportAsync(
            new ImportRequest(FootballSources.GenieScout26, FmEntityType.Player, File: stream, FileName: "players.csv", ContentType: "text/csv"),
            CancellationToken.None);
    }

    public void Dispose()
    {
        _db.Dispose();
        foreach (var leftover in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { File.Delete(leftover); } catch (IOException) { }
        }
    }
}
