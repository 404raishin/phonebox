using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class StockExtendedTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("phonebox-extended-").FullName;

    // New York wall-clock time
    private static DateTime Et(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2026-12-10 03:59", "night", "2026-12-09 20:00")] // Thursday, before the pre-market
    [InlineData("2026-12-10 04:00", "pre", "2026-12-10 04:00")]
    [InlineData("2026-12-10 09:29", "pre", "2026-12-10 04:00")]
    [InlineData("2026-12-10 16:00", "post", "2026-12-10 16:00")]
    [InlineData("2026-12-10 19:59", "post", "2026-12-10 16:00")]
    [InlineData("2026-12-10 20:00", "night", "2026-12-10 20:00")]
    [InlineData("2026-12-13 20:00", "night", "2026-12-13 20:00")] // Sunday evening
    public void ExtendedSessionsFollowNewYorkHours(string now, string session, string start)
    {
        var actual = StockService.SessionAt(Et(now));
        Assert.Equal(session, actual?.Session);
        Assert.Equal(Et(start), actual?.Start);
    }

    [Theory]
    [InlineData("2026-12-10 09:30")] // regular trading
    [InlineData("2026-12-10 15:59")]
    [InlineData("2026-12-11 20:00")] // Friday evening
    [InlineData("2026-12-12 12:00")] // Saturday
    [InlineData("2026-12-13 12:00")] // Sunday before the open
    public void NoExtendedSessionInRegularHoursOrAtTheWeekend(string now)
        => Assert.Null(StockService.SessionAt(Et(now)));

    private ConfigStore Watch(string codes)
    {
        var store = new ConfigStore(Path.Combine(_root, "config.json"));
        Assert.Null(store.Save($$"""{"stocks":[{{codes}}]}"""));
        return store;
    }

    private static long Utc(string text) => new DateTimeOffset(Et(text), TimeSpan.Zero).ToUnixTimeSeconds();

    [Fact]
    public async Task PreMarketReadsYahooAndKeepsOnlyTheSession()
    {
        // 12:00 UTC = 07:00 in New York in December
        var times = $"{Utc("2026-12-09 21:00")},{Utc("2026-12-10 09:00")},{Utc("2026-12-10 09:30")},{Utc("2026-12-10 12:00")}";
        var yahoo = """{"chart":{"result":[{"timestamp":[TIMES],"indicators":{"quote":[{"close":[350.0,349.0,null,348.5]}]}}]}}"""
            .Replace("TIMES", times);
        var feed = new Feed(_ => yahoo);
        var stocks = new StockService(Watch("\"usaapl\""), NullLogger<StockService>.Instance, new HttpClient(feed), new Clock("2026-12-10 12:05"));

        var result = await stocks.ExtendedAsync("usaapl");

        Assert.Equal("pre", result.Session);
        Assert.Equal(330, result.Total);
        Assert.Collection(result.Points,
            p => Assert.Equal([0, 349.0], p),
            p => Assert.Equal([180, 348.5], p));
        Assert.Contains("query1.finance.yahoo.com", Assert.Single(feed.Urls));
    }

    [Fact]
    public async Task OvernightReadsNasdaqWallClockAndFallsBackToTheEtfClass()
    {
        // Nasdaq's x is New York wall-clock time written as if it were UTC
        var rows = new[] { ("2026-12-09 19:55", "33.0"), ("2026-12-09 21:00", "34.18"), ("2026-12-10 02:00", "34.25") }
            .Select(r => "{\"x\":" + Utc(r.Item1) * 1000 + ",\"y\":" + r.Item2 + "}");
        var chart = "{\"data\":{\"chart\":[" + string.Join(",", rows) + "]}}";
        var feed = new Feed(url => url.Contains("assetclass=etf") ? chart : """{"data":null}""");
        // 07:30 UTC = 02:30 in New York
        var clock = new Clock("2026-12-10 07:30");
        var stocks = new StockService(Watch("\"usspy\""), NullLogger<StockService>.Instance, new HttpClient(feed), clock);

        var result = await stocks.ExtendedAsync("usspy");

        Assert.Equal("night", result.Session);
        Assert.Equal(480, result.Total);
        Assert.Collection(result.Points,
            p => Assert.Equal([60, 34.18], p),
            p => Assert.Equal([360, 34.25], p));
        Assert.Equal(2, feed.Urls.Count);
        Assert.All(feed.Urls, url => Assert.Contains("api.nasdaq.com/api/quote/SPY/chart", url));

        // the next round asks only for the class that answered
        clock.Utc = "2026-12-10 07:32";
        await stocks.ExtendedAsync("usspy");
        Assert.Equal(3, feed.Urls.Count);
        Assert.Contains("assetclass=etf", feed.Urls[2]);
    }

    [Fact]
    public async Task ASingleTradeIsNotYetASession()
    {
        var chart = "{\"data\":{\"chart\":[{\"x\":" + Utc("2026-12-10 20:00") * 1000 + ",\"y\":348.1}]}}";
        // 01:00 UTC on the 11th = 20:00 in New York on the 10th
        var stocks = new StockService(Watch("\"usaapl\""), NullLogger<StockService>.Instance, new HttpClient(new Feed(_ => chart)), new Clock("2026-12-11 01:00"));

        Assert.Null((await stocks.ExtendedAsync("usaapl")).Session);
    }

    [Fact]
    public async Task OnlyUsSymbolsOnTheWatchlistReachTheFeeds()
    {
        var feed = new Feed(_ => "{}");
        var stocks = new StockService(Watch("\"hk00700\""), NullLogger<StockService>.Instance, new HttpClient(feed), new Clock("2026-12-10 12:05"));

        Assert.Null((await stocks.ExtendedAsync("hk00700")).Session);
        Assert.Null((await stocks.ExtendedAsync("usaapl")).Session);
        Assert.Empty(feed.Urls);
    }

    [Fact]
    public async Task AFailedFeedShowsNoExtendedSession()
    {
        var feed = new Feed(_ => "not json");
        var stocks = new StockService(Watch("\"usaapl\""), NullLogger<StockService>.Instance, new HttpClient(feed), new Clock("2026-12-10 12:05"));

        var result = await stocks.ExtendedAsync("usaapl");

        Assert.Null(result.Session);
        Assert.Empty(result.Points);
    }

    private sealed class Clock(string utc) : TimeProvider
    {
        public string Utc { get; set; } = utc;
        public override DateTimeOffset GetUtcNow() => new(Et(Utc), TimeSpan.Zero);
    }

    private sealed class Feed(Func<string, string> body) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body(Urls[^1])) });
        }
    }

    public void Dispose() => Directory.Delete(_root, true);
}
