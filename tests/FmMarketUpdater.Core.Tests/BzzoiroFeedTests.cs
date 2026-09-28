using System.Net;
using System.Net.Http;
using System.Text;
using FmMarketUpdater.Core.Domain;
using FmMarketUpdater.Core.Infrastructure.Bzzoiro;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FmMarketUpdater.Core.Tests;

public class BzzoiroFeedTests
{
    [Fact]
    public void Quota_RefusesWhenRemainingPagesExceedFreeTier()
    {
        BzzoiroQuota.PagesFor(19658, 100).Should().Be(197);
        BzzoiroQuota.WouldExceed(197, 50).Should().BeTrue();
        BzzoiroQuota.WouldExceed(197, 196).Should().BeFalse();
        BzzoiroQuota.Describe("1", "-").Should().Be("Empréstimo");
        BzzoiroQuota.Describe("3", "Free").Should().Be("Transferência sem custo");
        BzzoiroQuota.Describe("3", "87.7M €").Should().Be("Venda");
    }

    [Fact]
    public async Task GetLatestTransfers_StopsAtLastPageTheQuotaAllows()
    {
        var handler = new PagedTransferHandler(total: 7, apiPageSize: 2) { Remaining = 1 };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var notice = new TransferFetchNotice();
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions { ApiToken = "x", TransferPageSize = 2, MaxTransferPages = 20 }),
            NullLogger<BzzoiroProvider>.Instance,
            notice: notice);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().HaveCount(4);
        handler.TransferRequests.Should().Be(2);
        notice.Warning.Should().Contain("última página");
    }

    [Fact]
    public async Task GetLatestTransfers_DrainsEveryPageFromCount()
    {
        var handler = new PagedTransferHandler(total: 7, apiPageSize: 2);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions
            {
                ApiToken = "x",
                TransferPageSize = 2,
                MaxTransferPages = 20
            }),
            NullLogger<BzzoiroProvider>.Instance);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().HaveCount(7);
        handler.TransferRequests.Should().Be(4);
        transfers[6].PlayerName.Should().Be("P6");
    }

    [Fact]
    public async Task GetLatestTransfers_KeepsDrainingWhenApiPageIsSmallerThanLimit()
    {
        var handler = new PagedTransferHandler(total: 7, apiPageSize: 2);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions
            {
                ApiToken = "x",
                TransferPageSize = 200,
                MaxTransferPages = 20
            }),
            NullLogger<BzzoiroProvider>.Instance);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().HaveCount(7);
        handler.TransferRequests.Should().Be(4);
    }

    [Fact]
    public async Task GetLatestTransfers_StopsAtMaxPages()
    {
        var handler = new PagedTransferHandler(total: 20, apiPageSize: 2);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions
            {
                ApiToken = "x",
                TransferPageSize = 2,
                MaxTransferPages = 3
            }),
            NullLogger<BzzoiroProvider>.Instance);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().HaveCount(6);
        handler.TransferRequests.Should().Be(3);
    }

    [Fact]
    public async Task GetLatestTransfers_StampsLeagueFromTeamIndex()
    {
        var handler = new LeagueStampHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions { ApiToken = "x", MaxTransferPages = 5 }),
            NullLogger<BzzoiroProvider>.Instance);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().ContainSingle();
        transfers[0].LeagueId.Should().Be("17");
        transfers[0].LeagueName.Should().Be("Premier League");
    }

    [Fact]
    public async Task GetLatestTransfers_SendsRequestedDateWindow()
    {
        var handler = new PagedTransferHandler(total: 1, apiPageSize: 1);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions { ApiToken = "x", MaxTransferPages = 5 }),
            NullLogger<BzzoiroProvider>.Instance);

        await provider.GetLatestTransfersAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), CancellationToken.None);

        handler.LastTransferQuery.Should().Contain("date_from=2026-07-01");
        handler.LastTransferQuery.Should().Contain("date_to=2026-07-31");
    }

    [Fact]
    public async Task GetLatestTransfers_WithoutWindow_UsesLookbackDays()
    {
        var handler = new PagedTransferHandler(total: 1, apiPageSize: 1);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions { ApiToken = "x", TransferLookbackDays = 12, MaxTransferPages = 5 }),
            NullLogger<BzzoiroProvider>.Instance);

        await provider.GetLatestTransfersAsync(CancellationToken.None);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        handler.LastTransferQuery.Should().Contain($"date_from={today.AddDays(-12):yyyy-MM-dd}");
        handler.LastTransferQuery.Should().Contain($"date_to={today:yyyy-MM-dd}");
    }

    [Fact]
    public async Task GetLatestTransfers_FetchesLaterPagesTogether()
    {
        var handler = new PagedTransferHandler(total: 7, apiPageSize: 2) { Delay = TimeSpan.FromMilliseconds(40) };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://sports.bzzoiro.com/api/v2/") };
        var provider = new BzzoiroProvider(
            http,
            Options.Create(new BzzoiroOptions
            {
                ApiToken = "x",
                TransferPageSize = 2,
                MaxTransferPages = 20,
                TransferFetchConcurrency = 4
            }),
            NullLogger<BzzoiroProvider>.Instance);

        var transfers = await provider.GetLatestTransfersAsync(CancellationToken.None);

        transfers.Should().HaveCount(7);
        transfers[6].PlayerName.Should().Be("P6");
        handler.TransferRequests.Should().Be(4);
        handler.MaxInFlight.Should().BeGreaterThan(1);
    }

    private sealed class PagedTransferHandler : HttpMessageHandler
    {
        private readonly int _total;
        private readonly int _apiPageSize;

        public PagedTransferHandler(int total, int apiPageSize)
        {
            _total = total;
            _apiPageSize = apiPageSize;
        }

        private int _transferRequests;
        private int _inFlight;
        private int _maxInFlight;

        public int TransferRequests => _transferRequests;
        public int MaxInFlight => _maxInFlight;
        public string? LastTransferQuery { get; private set; }
        public int? Remaining { get; init; }
        public TimeSpan Delay { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var now = Interlocked.Increment(ref _inFlight);
            int seen;
            do
            {
                seen = _maxInFlight;
                if (now <= seen)
                    break;
            }
            while (Interlocked.CompareExchange(ref _maxInFlight, now, seen) != seen);

            try
            {
                if (Delay > TimeSpan.Zero)
                    await Task.Delay(Delay, cancellationToken);

                var path = request.RequestUri?.AbsolutePath ?? "";
                if (path.Contains("/leagues", StringComparison.OrdinalIgnoreCase) ||
                    path.Contains("/teams", StringComparison.OrdinalIgnoreCase))
                    return await Json("{\"count\":0,\"next\":null,\"results\":[]}");

                Interlocked.Increment(ref _transferRequests);
                LastTransferQuery = request.RequestUri?.Query;
                var offset = ReadInt(request.RequestUri, "offset");
                var take = Math.Min(_apiPageSize, Math.Max(0, _total - offset));
                var nextOffset = offset + take;
                var next = nextOffset < _total
                    ? "\"https://sports.bzzoiro.com/api/v2/transfers/?offset=" + nextOffset + "\""
                    : "null";
                var rows = Enumerable.Range(offset, take).Select(i =>
                    "{\"date\":\"2026-09-01\",\"type\":\"permanent\",\"player\":{\"id\":" + i +
                    ",\"name\":\"P" + i + "\"},\"from_team\":{\"id\":1,\"name\":\"A\"},\"to_team\":{\"id\":2,\"name\":\"B\"},\"league\":{\"id\":8,\"name\":\"MLS\"}}");
                var response = await Json("{\"count\":" + _total + ",\"next\":" + next + ",\"results\":[" + string.Join(",", rows) + "]}");
                if (Remaining is int left)
                    response.Headers.TryAddWithoutValidation("RateLimit", $"\"football\";r={left};t=1000");
                return response;
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    private sealed class LeagueStampHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("/leagues", StringComparison.OrdinalIgnoreCase))
                return Json("{\"count\":1,\"next\":null,\"results\":[{\"id\":17,\"name\":\"Premier League\"}]}");
            if (path.Contains("/teams", StringComparison.OrdinalIgnoreCase))
                return Json("{\"count\":1,\"next\":null,\"results\":[{\"id\":50,\"name\":\"Arsenal\"}]}");

            return Json("""
                {"count":1,"next":null,"results":[{
                  "transfer_date":"2026-09-01",
                  "transfer_type":2,
                  "player":{"id":9,"name":"Bukayo Saka"},
                  "from_team_id":null,
                  "from_team_name":"",
                  "to_team_id":50,
                  "to_team_name":"Arsenal",
                  "fee_eur":0
                }]}
                """);
        }
    }

    private static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });

    private static int ReadInt(Uri? uri, string name)
    {
        if (uri is null)
            return 0;
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0 || !part[..eq].Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(part[(eq + 1)..], out var value))
                return value;
        }

        return 0;
    }
}
