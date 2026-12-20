using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed record TokenModel(string Name, long Tokens);
public sealed record TokenPeriod(long Tokens, double Cost, IReadOnlyList<TokenModel> Models);
public sealed record TokenWindow(string Label, int? Left, double? Money, string? ResetsAt);
public sealed record TokenProvider(string Id, string Name, string Plan, IReadOnlyList<TokenWindow> Windows);
public sealed record TokenSummary(long At, TokenPeriod Day, TokenPeriod Month, TokenPeriod Total, IReadOnlyList<TokenProvider> Limits);

/// <summary>
/// The Token Monitor widget: reads the data file of the Token Monitor desktop app (github.com/Javis603/token-monitor),
/// supporting both the legacy <c>hub-devices.json</c> and the migrated sharded <c>hub-devices.sqlite</c> store,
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

    private sealed record DeviceData(
        DateTimeOffset? At,
        JsonElement? Today,
        JsonElement? Month,
        JsonElement? AllTime,
        JsonElement? Limits);

    public TokenMonitor() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Token Monitor", "hub-devices.json")) { }

    public TokenSummary? Read(DateTimeOffset now)
    {
        if (path.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            return ReadSqlite(path, now);

        var sqlitePath = Path.ChangeExtension(path, ".sqlite");
        var jsonExists = File.Exists(path);
        var sqliteExists = File.Exists(sqlitePath);

        if (sqliteExists && (!jsonExists || LatestWriteUtc(sqlitePath) >= File.GetLastWriteTimeUtc(path)))
        {
            var summary = ReadSqlite(sqlitePath, now);
            if (summary is not null || !jsonExists) return summary;
        }

        return jsonExists ? ReadJson(path, now) : null;
    }

    private static DateTime LatestWriteUtc(string sqlitePath)
    {
        var main = File.GetLastWriteTimeUtc(sqlitePath);
        var walPath = sqlitePath + "-wal";
        if (!File.Exists(walPath)) return main;
        var wal = File.GetLastWriteTimeUtc(walPath);
        return wal > main ? wal : main;
    }

    private static TokenSummary? ReadJson(string jsonPath, DateTimeOffset now)
    {
        try
        {
            using var file = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(file);
            return Summarize(json.RootElement, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null; // not installed, mid-write, or a shape this build does not know
        }
    }

    private static TokenSummary? ReadSqlite(string sqlitePath, DateTimeOffset now)
    {
        var api = SqliteApi.Instance;
        if (api is null || !File.Exists(sqlitePath)) return null;

        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        var docs = new List<JsonDocument>();
        try
        {
            if (api.OpenReadOnly(sqlitePath, out db) != 0 || db == IntPtr.Zero) return null;
            api.BusyTimeout(db, 200);

            const string sql = """
                SELECT name, part, value
                FROM hub_records
                WHERE name LIKE '["devices",%'
                  AND part IN ('[]', '["periods","today"]', '["periods","month"]', '["periods","allTime"]')
                """;
            if (api.Prepare(db, sql, out stmt) != 0 || stmt == IntPtr.Zero) return null;

            var byDevice = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.Ordinal);
            while (true)
            {
                var rc = api.Step(stmt);
                if (rc == SqliteApi.Done) break;
                if (rc != SqliteApi.Row) return null;

                var name = api.ColumnText(stmt, 0);
                var part = api.ColumnText(stmt, 1);
                var value = api.ColumnText(stmt, 2);
                if (name is null || part is null || value is null) continue;

                var doc = JsonDocument.Parse(value);
                docs.Add(doc);
                if (!byDevice.TryGetValue(name, out var parts))
                    byDevice[name] = parts = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                parts[part] = doc.RootElement;
            }

            var devices = new List<DeviceData>(byDevice.Count);
            foreach (var parts in byDevice.Values)
            {
                if (!parts.TryGetValue("[]", out var root)) continue;
                var periods = Prop(root, "periods");
                JsonElement? Period(string key, string periodName) =>
                    parts.TryGetValue(key, out var p) ? p : periods is { } ps ? Prop(ps, periodName) : null;

                devices.Add(new DeviceData(
                    Time(Prop(root, "receivedAt")) ?? Time(Prop(root, "updatedAt")),
                    Period("""["periods","today"]""", "today"),
                    Period("""["periods","month"]""", "month"),
                    Period("""["periods","allTime"]""", "allTime"),
                    Prop(root, "limits")));
            }
            return SummarizeDevices(devices, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (stmt != IntPtr.Zero) api.Finalize(stmt);
            if (db != IntPtr.Zero) api.Close(db);
            foreach (var doc in docs) doc.Dispose();
        }
    }

    internal static TokenSummary Summarize(JsonElement root, DateTimeOffset now)
    {
        var raw = Prop(root, "devices") is { } d
            ? d.ValueKind == JsonValueKind.Array ? d.EnumerateArray().ToList()
                : d.ValueKind == JsonValueKind.Object ? d.EnumerateObject().Select(p => p.Value).ToList() : []
            : [];
        var devices = raw.Select(x =>
        {
            var periods = Prop(x, "periods");
            return new DeviceData(
                Time(Prop(x, "receivedAt")) ?? Time(Prop(x, "updatedAt")),
                periods is { } p1 ? Prop(p1, "today") : null,
                periods is { } p2 ? Prop(p2, "month") : null,
                periods is { } p3 ? Prop(p3, "allTime") : null,
                Prop(x, "limits"));
        }).ToList();
        return SummarizeDevices(devices, now);
    }

    private static TokenSummary SummarizeDevices(List<DeviceData> devices, DateTimeOffset now)
    {
        var today = now.Date;
        DateTime? LocalDay(DateTimeOffset? at) => at?.ToOffset(now.Offset).Date;
        TokenPeriod Sum(Func<DeviceData, JsonElement?> pick, Func<DateTimeOffset?, bool> counts) => Add(
            devices.Where(x => counts(x.At)).Select(pick));

        // one entry per account: several devices can report the same one, the newest reading wins
        var accounts = new Dictionary<string, JsonElement>();
        foreach (var device in devices)
        {
            if (device.Limits is not { } limits || Prop(limits, "providers") is not { ValueKind: JsonValueKind.Array } list) continue;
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
            devices.Count > 0 ? devices.Max(x => x.At)?.ToUnixTimeMilliseconds() ?? 0 : 0,
            Sum(x => x.Today, at => LocalDay(at) == today),
            Sum(x => x.Month, at => LocalDay(at) is { } day && day.Year == today.Year && day.Month == today.Month),
            Sum(x => x.AllTime, _ => true),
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

    /// <summary>Minimal read-only binding to the OS-provided SQLite library so the single-file agent ships no extra native DLLs.</summary>
    internal sealed class SqliteApi
    {
        internal const int Row = 100;
        internal const int Done = 101;
        private const int OpenReadOnlyFlag = 1;
        internal const int OpenReadWriteCreateFlags = 2 | 4;

        private static readonly Lazy<SqliteApi?> LazyInstance = new(TryLoad);
        internal static SqliteApi? Instance => LazyInstance.Value;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int OpenV2Fn(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int BusyTimeoutFn(IntPtr db, int ms);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int PrepareV2Fn(IntPtr db, byte[] zSql, int nByte, out IntPtr stmt, IntPtr pzTail);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int StepFn(IntPtr stmt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ColumnTextFn(IntPtr stmt, int iCol);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ColumnBytesFn(IntPtr stmt, int iCol);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FinalizeFn(IntPtr stmt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CloseV2Fn(IntPtr db);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ExecFn(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, IntPtr errMsg);

        private readonly OpenV2Fn _openV2;
        private readonly BusyTimeoutFn _busyTimeout;
        private readonly PrepareV2Fn _prepareV2;
        private readonly StepFn _step;
        private readonly ColumnTextFn _columnText;
        private readonly ColumnBytesFn _columnBytes;
        private readonly FinalizeFn _finalize;
        private readonly CloseV2Fn _closeV2;
        private readonly ExecFn _exec;

        private SqliteApi(IntPtr handle)
        {
            T Bind<T>(string name) where T : Delegate =>
                Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(handle, name));
            _openV2 = Bind<OpenV2Fn>("sqlite3_open_v2");
            _busyTimeout = Bind<BusyTimeoutFn>("sqlite3_busy_timeout");
            _prepareV2 = Bind<PrepareV2Fn>("sqlite3_prepare_v2");
            _step = Bind<StepFn>("sqlite3_step");
            _columnText = Bind<ColumnTextFn>("sqlite3_column_text");
            _columnBytes = Bind<ColumnBytesFn>("sqlite3_column_bytes");
            _finalize = Bind<FinalizeFn>("sqlite3_finalize");
            _closeV2 = Bind<CloseV2Fn>("sqlite3_close_v2");
            _exec = Bind<ExecFn>("sqlite3_exec");
        }

        private static SqliteApi? TryLoad()
        {
            string[] candidates = OperatingSystem.IsWindows()
                ? ["winsqlite3.dll", "sqlite3.dll"]
                : OperatingSystem.IsMacOS()
                    ? ["libsqlite3.dylib", "/usr/lib/libsqlite3.dylib"]
                    : ["libsqlite3.so.0", "libsqlite3.so"];
            foreach (var name in candidates)
            {
                if (!NativeLibrary.TryLoad(name, out var handle)) continue;
                try { return new SqliteApi(handle); }
                catch (EntryPointNotFoundException) { NativeLibrary.Free(handle); }
            }
            return null;
        }

        private static byte[] Utf8Z(string s)
        {
            var len = Encoding.UTF8.GetByteCount(s);
            var buf = new byte[len + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, buf, 0);
            return buf;
        }

        internal int OpenReadOnly(string path, out IntPtr db) => _openV2(Utf8Z(path), out db, OpenReadOnlyFlag, IntPtr.Zero);
        internal int OpenReadWriteCreate(string path, out IntPtr db) => _openV2(Utf8Z(path), out db, OpenReadWriteCreateFlags, IntPtr.Zero);
        internal int BusyTimeout(IntPtr db, int ms) => _busyTimeout(db, ms);
        internal int Prepare(IntPtr db, string sql, out IntPtr stmt)
        {
            var bytes = Utf8Z(sql);
            return _prepareV2(db, bytes, bytes.Length - 1, out stmt, IntPtr.Zero);
        }
        internal int Step(IntPtr stmt) => _step(stmt);
        internal string? ColumnText(IntPtr stmt, int iCol)
        {
            var ptr = _columnText(stmt, iCol);
            if (ptr == IntPtr.Zero) return null;
            var len = _columnBytes(stmt, iCol);
            return Marshal.PtrToStringUTF8(ptr, len);
        }
        internal int Finalize(IntPtr stmt) => _finalize(stmt);
        internal int Close(IntPtr db) => _closeV2(db);
        internal int Exec(IntPtr db, string sql) => _exec(db, Utf8Z(sql), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }
}
