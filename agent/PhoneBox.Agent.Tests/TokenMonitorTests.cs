using Xunit;
using System.Text.Json;

namespace PhoneBox.Agent.Tests;

/// <summary>The Token Monitor widget: what is summed from the app's data file, and what never leaves it.</summary>
public sealed class TokenMonitorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 1, 0, 0, TimeSpan.FromHours(8));

    private const string Data = """
    {"devices":{
      "pc":{"receivedAt":"2026-12-11T16:30:00Z","periods":{
          "today":{"totalTokens":100,"costUsd":1.5,"models":{"claude-a":100}},
          "month":{"totalTokens":1000,"costUsd":10,"models":{"claude-a":900,"gem":100}},
          "allTime":{"totalTokens":5000,"costUsd":50,"models":{"claude-a":5000}}},
        "limits":{"providers":[
          {"provider":"claude","status":"ok","accountKey":"k","accountEmail":"someone@example.com","updatedAt":"2026-12-11T16:20:00Z",
           "windows":[{"kind":"session","usedPercent":16,"resetsAt":"2026-12-11T19:50:00Z"},{"kind":"weekly","usedPercent":3.6}]},
          {"provider":"opencode","status":"ok","windows":[{"kind":"billing","label":"Balance","usedPercent":null,"remaining":0}]},
          {"provider":"copilot","status":"notConfigured","windows":[]}]}},
      "old":{"receivedAt":"2026-12-10T05:00:00Z","periods":{
          "today":{"totalTokens":7,"costUsd":0.1,"models":{"x":7}},
          "month":{"totalTokens":200,"costUsd":2,"models":{"gem":200}},
          "allTime":{"totalTokens":300,"costUsd":3,"models":{"gem":300}}},
        "limits":{"providers":[
          {"provider":"claude","status":"ok","accountKey":"k","updatedAt":"2026-12-10T05:00:00Z","windows":[{"kind":"session","usedPercent":99}]}]}}
    }}
    """;

    private static JsonElement Summary() =>
        JsonSerializer.SerializeToElement(TokenMonitor.Summarize(JsonDocument.Parse(Data).RootElement, Now), JsonSerializerOptions.Web);

    [Fact]
    public void Totals_add_the_devices_but_a_stale_device_does_not_count_as_today()
    {
        var s = Summary();
        Assert.Equal(100, s.GetProperty("day").GetProperty("tokens").GetInt64());
        Assert.Equal(1200, s.GetProperty("month").GetProperty("tokens").GetInt64());
        Assert.Equal(12, s.GetProperty("month").GetProperty("cost").GetDouble());
        Assert.Equal(5300, s.GetProperty("total").GetProperty("tokens").GetInt64());
        var models = s.GetProperty("month").GetProperty("models").EnumerateArray()
            .Select(m => (m.GetProperty("name").GetString(), m.GetProperty("tokens").GetInt64()));
        Assert.Equal([("claude-a", 900L), ("gem", 300L)], models);
    }

    [Fact]
    public void Limits_take_the_freshest_reading_and_show_what_is_left()
    {
        var provider = Assert.Single(Summary().GetProperty("limits").EnumerateArray());
        Assert.Equal("Claude", provider.GetProperty("name").GetString());
        var windows = provider.GetProperty("windows").EnumerateArray().ToList();
        Assert.Equal("Session", windows[0].GetProperty("label").GetString());
        Assert.Equal(84, windows[0].GetProperty("left").GetInt32());
        Assert.Equal(96, windows[1].GetProperty("left").GetInt32());
    }

    [Fact]
    public void Account_details_never_leave_the_file()
    {
        var text = Summary().GetRawText();
        Assert.DoesNotContain("example.com", text);
        Assert.DoesNotContain("account", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_file_that_is_missing_or_damaged_gives_nothing()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("pb-tm-").FullName, "hub-devices.json");
        var monitor = new TokenMonitor(path);
        Assert.Null(monitor.Read(Now));
        File.WriteAllText(path, "{not json");
        Assert.Null(monitor.Read(Now));
        File.WriteAllText(path, Data);
        Assert.NotNull(monitor.Read(Now));
    }

    [Fact]
    public void Sqlite_sharded_store_is_read_when_json_has_migrated()
    {
        var api = TokenMonitor.SqliteApi.Instance;
        Assert.NotNull(api);

        var dir = Directory.CreateTempSubdirectory("pb-tm-sql-").FullName;
        var jsonPath = Path.Combine(dir, "hub-devices.json");
        var sqlitePath = Path.Combine(dir, "hub-devices.sqlite");

        Assert.Equal(0, api!.OpenReadWriteCreate(sqlitePath, out var db));
        try
        {
            Assert.Equal(0, api.Exec(db, "CREATE TABLE hub_records(name TEXT NOT NULL, part TEXT NOT NULL, value TEXT NOT NULL, PRIMARY KEY(name, part));"));
            void Insert(string name, string part, string value)
            {
                var esc = value.Replace("'", "''");
                Assert.Equal(0, api.Exec(db, $"INSERT INTO hub_records(name, part, value) VALUES ('{name.Replace("'", "''")}', '{part.Replace("'", "''")}', '{esc}');"));
            }

            Insert("""["devices","pc"]""", "[]", """
                {"receivedAt":"2026-12-11T16:30:00Z","periods":{},"limits":{"providers":[
                  {"provider":"claude","status":"ok","accountKey":"k","accountEmail":"someone@example.com","updatedAt":"2026-12-11T16:20:00Z",
                   "windows":[{"kind":"session","usedPercent":16,"resetsAt":"2026-12-11T19:50:00Z"},{"kind":"weekly","usedPercent":3.6}]},
                  {"provider":"opencode","status":"ok","windows":[{"kind":"billing","label":"Balance","usedPercent":null,"remaining":0}]},
                  {"provider":"copilot","status":"notConfigured","windows":[]}]}}
                """);
            Insert("""["devices","pc"]""", """["periods","today"]""", """{"totalTokens":100,"costUsd":1.5,"models":{"claude-a":100}}""");
            Insert("""["devices","pc"]""", """["periods","month"]""", """{"totalTokens":1000,"costUsd":10,"models":{"claude-a":900,"gem":100}}""");
            Insert("""["devices","pc"]""", """["periods","allTime"]""", """{"totalTokens":5000,"costUsd":50,"models":{"claude-a":5000}}""");

            Insert("""["devices","old"]""", "[]", """
                {"receivedAt":"2026-12-10T05:00:00Z","periods":{},"limits":{"providers":[
                  {"provider":"claude","status":"ok","accountKey":"k","updatedAt":"2026-12-10T05:00:00Z","windows":[{"kind":"session","usedPercent":99}]}]}}
                """);
            Insert("""["devices","old"]""", """["periods","today"]""", """{"totalTokens":7,"costUsd":0.1,"models":{"x":7}}""");
            Insert("""["devices","old"]""", """["periods","month"]""", """{"totalTokens":200,"costUsd":2,"models":{"gem":200}}""");
            Insert("""["devices","old"]""", """["periods","allTime"]""", """{"totalTokens":300,"costUsd":3,"models":{"gem":300}}""");
        }
        finally
        {
            api.Close(db);
        }

        // Token Monitor migrates hub-devices.json -> hub-devices.sqlite; pointing at the legacy .json path must find .sqlite
        var summary = new TokenMonitor(jsonPath).Read(Now);
        Assert.NotNull(summary);
        var s = JsonSerializer.SerializeToElement(summary!, JsonSerializerOptions.Web);

        Assert.Equal(100, s.GetProperty("day").GetProperty("tokens").GetInt64());
        Assert.Equal(1200, s.GetProperty("month").GetProperty("tokens").GetInt64());
        Assert.Equal(12, s.GetProperty("month").GetProperty("cost").GetDouble());
        Assert.Equal(5300, s.GetProperty("total").GetProperty("tokens").GetInt64());
        var models = s.GetProperty("month").GetProperty("models").EnumerateArray()
            .Select(m => (m.GetProperty("name").GetString(), m.GetProperty("tokens").GetInt64()));
        Assert.Equal([("claude-a", 900L), ("gem", 300L)], models);

        var provider = Assert.Single(s.GetProperty("limits").EnumerateArray());
        Assert.Equal("Claude", provider.GetProperty("name").GetString());
        Assert.Equal(84, provider.GetProperty("windows")[0].GetProperty("left").GetInt32());

        var text = s.GetRawText();
        Assert.DoesNotContain("example.com", text);
        Assert.DoesNotContain("account", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_damaged_sqlite_file_gives_nothing()
    {
        var dir = Directory.CreateTempSubdirectory("pb-tm-bad-sql-").FullName;
        var jsonPath = Path.Combine(dir, "hub-devices.json");
        var sqlitePath = Path.Combine(dir, "hub-devices.sqlite");
        File.WriteAllText(sqlitePath, "not a sqlite database");
        Assert.Null(new TokenMonitor(jsonPath).Read(Now));
    }
}
