using System.Text.Json;

namespace PhoneBox.Agent;

public sealed record TokenModel(string Name, long Tokens);
public sealed record TokenPeriod(long Tokens, double Cost, IReadOnlyList<TokenModel> Models);
public sealed record TokenWindow(string Label, int? Left, double? Money, string? ResetsAt);
public sealed record TokenProvider(string Id, string Name, string Plan, IReadOnlyList<TokenWindow> Windows);
public sealed record TokenSummary(long At, TokenPeriod Day, TokenPeriod Month, TokenPeriod Total, IReadOnlyList<TokenProvider> Limits);

/// <summary>
/// The Token Monitor widget: reads the data file of the Token Monitor desktop app (github.com/Javis603/token-monitor),
/// only when a phone asks. Only the fields of <see cref="TokenSummary"/> are taken from it: no account names, e-mails,
/// keys, projects or session titles. The file is the app's own, so a new version of the app may change its shape.
/// </summary>
public sealed class TokenMonitor(string path)
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["claude"] = "Claude", ["codex"] = "Codex", ["antigravity"] = "Antigravity", ["opencode"] = "OpenCode",
        ["copilot"] = "Copilot", ["cursor"] = "Cursor", ["deepseek"] = "DeepSeek",
    };

    public TokenMonitor() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Token Monitor", "hub-devices.json")) { }

    public TokenSummary? Read(DateTimeOffset now)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(file);
            return Summarize(json.RootElement, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null; // not installed, mid-write, or a shape this build does not know
        }
    }

    internal static TokenSummary Summarize(JsonElement root, DateTimeOffset now)
    {
        var devices = Prop(root, "devices") is { } d
            ? d.ValueKind == JsonValueKind.Array ? d.EnumerateArray().ToList()
                : d.ValueKind == JsonValueKind.Object ? d.EnumerateObject().Select(p => p.Value).ToList() : []
            : [];
        var seen = devices.Select(x => (Device: x, At: Time(Prop(x, "receivedAt")) ?? Time(Prop(x, "updatedAt")))).ToList();
        var today = now.Date;
        DateTime? LocalDay(DateTimeOffset? at) => at?.ToOffset(now.Offset).Date;
        TokenPeriod Sum(string period, Func<DateTimeOffset?, bool> counts) => Add(
            seen.Where(x => counts(x.At)).Select(x => Prop(x.Device, "periods") is { } p ? Prop(p, period) : null));

        // one entry per account: several devices can report the same one, the newest reading wins
        var accounts = new Dictionary<string, JsonElement>();
        foreach (var device in devices)
        {
            if (Prop(device, "limits") is not { } limits || Prop(limits, "providers") is not { ValueKind: JsonValueKind.Array } list) continue;
            foreach (var p in list.EnumerateArray())
            {
                if (Text(p, "status") != "ok") continue;
                var key = Text(p, "provider") + "|" + Text(p, "accountKey");
                if (!accounts.TryGetValue(key, out var old) || string.CompareOrdinal(Text(p, "updatedAt"), Text(old, "updatedAt")) > 0)
                    accounts[key] = p;
            }
        }
        var providers = accounts.Values.Select(p =>
        {
            var id = Text(p, "provider");
            var windows = Prop(p, "windows") is { ValueKind: JsonValueKind.Array } w
                ? w.EnumerateArray().Select(Window).OfType<TokenWindow>().ToList() : [];
            return new TokenProvider(id, Names.GetValueOrDefault(id, id), Text(p, "planLabel"), windows);
        }).Where(p => p.Windows.Count > 0).ToList();

        return new TokenSummary(
            seen.Max(x => x.At)?.ToUnixTimeMilliseconds() ?? 0,
            Sum("today", at => LocalDay(at) == today),
            Sum("month", at => LocalDay(at) is { } day && day.Year == today.Year && day.Month == today.Month),
            Sum("allTime", _ => true),
            providers);
    }

    private static TokenPeriod Add(IEnumerable<JsonElement?> periods)
    {
        double tokens = 0, cost = 0;
        var models = new Dictionary<string, double>();
        foreach (var period in periods)
        {
            if (period is not { } p) continue;
            tokens += Number(p, "totalTokens") ?? 0;
            cost += Number(p, "costUsd") ?? 0;
            if (Prop(p, "models") is not { ValueKind: JsonValueKind.Object } m) continue;
            foreach (var model in m.EnumerateObject())
                if (model.Value.ValueKind == JsonValueKind.Number)
                    models[model.Name] = models.GetValueOrDefault(model.Name) + model.Value.GetDouble();
        }
        return new TokenPeriod((long)tokens, Math.Round(cost, 2),
            models.Where(m => m.Value > 0).OrderByDescending(m => m.Value).Take(5).Select(m => new TokenModel(m.Key, (long)m.Value)).ToList());
    }

    private static TokenWindow? Window(JsonElement w)
    {
        var label = Text(w, "label");
        if (label.Length == 0)
        {
            var kind = Text(w, "kind");
            label = kind.Length > 0 ? char.ToUpperInvariant(kind[0]) + kind[1..] : "Limit";
        }
        if (Number(w, "usedPercent") is { } used)
            return new TokenWindow(label, (int)Math.Clamp(Math.Round(100 - used), 0, 100), null,
                Prop(w, "resetsAt") is { ValueKind: JsonValueKind.String } r ? r.GetString() : null);
        return Number(w, "remaining") is > 0 and { } money ? new TokenWindow(label, null, Math.Round(money, 2), null) : null;
    }

    private static JsonElement? Prop(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : null;
    private static string Text(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : "";
    private static double? Number(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    private static DateTimeOffset? Time(JsonElement? e) =>
        e is { ValueKind: JsonValueKind.String } v && v.TryGetDateTimeOffset(out var at) ? at : null;
}
