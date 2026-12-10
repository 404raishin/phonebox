using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>US extended-hours prices for the Stocks widget, on New York time:
/// pre-market 04:00-09:30 and post-market 16:00-20:00 from Yahoo Finance,
/// overnight 20:00-04:00 from Nasdaq. Regular hours and weekends have none.</summary>
public sealed partial class StockService
{
    public sealed record ExtendedResult(string? Session, List<object[]> Points, int Total);

    private static readonly ExtendedResult NoSession = new(null, [], 0);

    private static readonly HttpClient ExtendedHttp = new(new HttpClientHandler
        { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All })
        { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 2 * 1024 * 1024 };

    // Windows without ICU only knows the zone by its Windows name; failing here would take the regular quotes down too
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.TryFindSystemTimeZoneById("America/New_York", out var zone)
        ? zone : TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");

    private readonly HttpClient _extendedHttp = ExtendedHttp;
    private readonly TimeProvider _clock = TimeProvider.System;
    private readonly Lock _extendedGate = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _assetClass = new();
    private readonly Dictionary<string, (long Attempted, DateTime Start, Task<ExtendedResult> Request)> _extended = [];

    internal StockService(ConfigStore config, ILogger<StockService> log, HttpClient http, TimeProvider clock) : this(config, log, http)
        => _clock = clock;

    /// <summary>The extended session running at a New York wall-clock time, or null.</summary>
    internal static (string Session, DateTime Start, DateTime End)? SessionAt(DateTime et)
    {
        var day = et.Date;
        var time = et.TimeOfDay;
        var weekday = et.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        if (time < TimeSpan.FromHours(4))
            return weekday ? ("night", day.AddHours(-4), day.AddHours(4)) : null;
        if (time >= TimeSpan.FromHours(20))
            // the overnight session opens on Sunday to Thursday evenings
            return et.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday) ? ("night", day.AddHours(20), day.AddHours(28)) : null;
        if (!weekday) return null;
        if (time < new TimeSpan(9, 30, 0)) return ("pre", day.AddHours(4), day.AddHours(9.5));
        if (time >= TimeSpan.FromHours(16)) return ("post", day.AddHours(16), day.AddHours(20));
        return null;
    }

    public Task<ExtendedResult> ExtendedAsync(string code)
    {
        var selected = NormalizeCode(code);
        var watchlist = config.Get().Stocks;
        var utc = _clock.GetUtcNow();
        var session = SessionAt(TimeZoneInfo.ConvertTime(utc, NewYork).DateTime);
        if (selected is null || !selected.StartsWith("us") || session is null || !watchlist.Contains(selected, StringComparer.Ordinal))
            return Task.FromResult(NoSession);

        var (name, start, end) = session.Value;
        lock (_extendedGate)
        {
            var now = utc.ToUnixTimeMilliseconds();
            foreach (var stale in _extended.Keys.Except(watchlist).ToList()) _extended.Remove(stale);
            var cached = _extended.TryGetValue(selected, out var entry) && entry.Start == start;
            if (cached && (now - entry.Attempted < 60_000 || !entry.Request.IsCompleted))
                return entry.Request;
            var previous = cached && entry.Request.IsCompletedSuccessfully ? entry.Request.Result : null;
            var fetch = FetchExtendedAsync(selected[2..].ToUpperInvariant(), name, start, end, previous);
            _extended[selected] = (now, start, fetch);
            return fetch;
        }
    }

    private async Task<ExtendedResult> FetchExtendedAsync(string symbol, string session, DateTime start, DateTime end, ExtendedResult? previous)
    {
        try
        {
            var points = session == "night"
                ? await NasdaqAsync(symbol, start, end)
                : await YahooAsync(symbol, start, end);
            // one point draws no line (and can be the last session's closing print): show the regular day until there are two
            return points.Count < 2 ? NoSession : new ExtendedResult(session, points, (int)(end - start).TotalMinutes);
        }
        catch (Exception ex)
        {
            log.LogDebug("extended hours fetch failed: {Error}", ex.GetType().Name);
            return previous ?? NoSession;
        }
    }

    private async Task<string> GetJsonAsync(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var response = await _extendedHttp.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<List<object[]>> YahooAsync(string symbol, DateTime start, DateTime end)
    {
        using var doc = JsonDocument.Parse(await GetJsonAsync(
            $"https://query1.finance.yahoo.com/v8/finance/chart/{symbol}?interval=2m&range=1d&includePrePost=true"));
        var result = doc.RootElement.GetProperty("chart").GetProperty("result")[0];
        var points = new List<object[]>();
        if (!result.TryGetProperty("timestamp", out var times)) return points;
        var closes = result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close");
        for (var i = 0; i < times.GetArrayLength() && i < closes.GetArrayLength(); i++)
        {
            if (closes[i].ValueKind != JsonValueKind.Number) continue;
            var et = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(times[i].GetInt64()), NewYork).DateTime;
            Add(points, et, start, end, closes[i].GetDouble());
        }
        return points;
    }

    private async Task<List<object[]>> NasdaqAsync(string symbol, DateTime start, DateTime end)
    {
        // the chart is asked for by asset class: stocks first, then ETFs; the one that answered is remembered
        foreach (var assetClass in _assetClass.TryGetValue(symbol, out var known) ? [known] : (string[])["stocks", "etf"])
        {
            using var doc = JsonDocument.Parse(await GetJsonAsync(
                $"https://api.nasdaq.com/api/quote/{symbol}/chart?assetclass={assetClass}"));
            var data = doc.RootElement.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("chart", out var chart)
                || chart.ValueKind != JsonValueKind.Array) continue;
            _assetClass[symbol] = assetClass;
            var points = new List<object[]>();
            foreach (var row in chart.EnumerateArray())
                // x is New York wall-clock time written as if it were UTC: it must not be converted again
                Add(points, DateTimeOffset.FromUnixTimeMilliseconds(row.GetProperty("x").GetInt64()).DateTime,
                    start, end, row.GetProperty("y").GetDouble());
            return points;
        }
        return [];
    }

    private static void Add(List<object[]> points, DateTime et, DateTime start, DateTime end, double price)
    {
        if (et >= start && et < end && double.IsFinite(price) && price > 0)
            points.Add([(int)(et - start).TotalMinutes, price]);
    }
}
