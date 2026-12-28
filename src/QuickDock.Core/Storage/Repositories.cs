using System.Text.Json;
using System.Text.Json.Serialization;
using QuickDock.Core.Models;

namespace QuickDock.Core.Storage;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() },
    };
    public static readonly JsonSerializerOptions Compact = new(Options) { WriteIndented = false };
    public static string Write<T>(T v) => JsonSerializer.Serialize(v, Compact);
    public static T? Read<T>(string s) => JsonSerializer.Deserialize<T>(s, Compact);
}

public sealed class SettingsStore(Database db)
{
    public AppSettings Load()
    {
        var raw = db.Scalar<string?>("SELECT value FROM settings WHERE key='app'");
        if (raw is null) return new AppSettings().Upgrade();
        AppSettings s;
        try { s = Json.Read<AppSettings>(raw) ?? new AppSettings(); }
        catch (JsonException) { return new AppSettings().Upgrade(); }
        foreach (var (k, v) in AppSettings.DefaultHotkeys()) s.Hotkeys.TryAdd(k, v); // atajos añadidos en versiones nuevas
        return s.Upgrade();
    }

    public void Save(AppSettings s) =>
        db.Exec("INSERT INTO settings(key,value) VALUES('app',@v) ON CONFLICT(key) DO UPDATE SET value=@v", ("@v", Json.Write(s)));
}

public sealed class SnippetRepository(Database db)
{
    public event Action? Changed;
    internal Database Db => db;

    public List<Snippet> All() => db.Query(
        "SELECT id,name,trigger,content,category,description,hotkey,enabled,literal,options,image,use_count,last_used FROM snippets ORDER BY category COLLATE NOCASE,name COLLATE NOCASE",
        r => new Snippet
        {
            Id = r.GetInt64(0), Name = r.GetString(1), Trigger = r.GetString(2), Content = r.GetString(3), Category = r.GetString(4),
            Description = r.GetString(5), Hotkey = r.GetString(6), Enabled = r.GetBoolean(7), Literal = r.GetBoolean(8),
            Options = Json.Read<TriggerOptions>(r.GetString(9)) ?? new(), Image = r.IsDBNull(10) ? null : (byte[])r.GetValue(10),
            UseCount = r.GetInt32(11), LastUsed = r.IsDBNull(12) ? null : Database.FromMs(r.GetInt64(12)),
        });

    public long Save(Snippet s)
    {
        (string, object?)[] a =
        [
            ("@n", s.Name), ("@t", s.Trigger), ("@c", s.Content), ("@g", s.Category), ("@d", s.Description), ("@h", s.Hotkey),
            ("@e", s.Enabled ? 1 : 0), ("@l", s.Literal ? 1 : 0), ("@o", Json.Write(s.Options)), ("@m", s.Image), ("@i", s.Id),
        ];
        if (s.Id == 0)
            s.Id = db.Insert("INSERT INTO snippets(name,trigger,content,category,description,hotkey,enabled,literal,options,image) VALUES(@n,@t,@c,@g,@d,@h,@e,@l,@o,@m)", a);
        else
            db.Exec("UPDATE snippets SET name=@n,trigger=@t,content=@c,category=@g,description=@d,hotkey=@h,enabled=@e,literal=@l,options=@o,image=@m WHERE id=@i", a);
        Changed?.Invoke();
        return s.Id;
    }

    public void Delete(long id)
    {
        db.Exec("DELETE FROM snippets WHERE id=@i", ("@i", id));
        db.Exec("DELETE FROM favorites WHERE kind='snippet' AND ref=@r", ("@r", id.ToString()));
        Changed?.Invoke();
    }

    /// <summary>No avisa de cambio: las reglas siguen igual y reconstruirlas en cada uso sería trabajo inútil.</summary>
    public void RecordUse(long id) =>
        db.Exec("UPDATE snippets SET use_count=use_count+1,last_used=@t WHERE id=@i", ("@t", Database.Ms(DateTime.Now)), ("@i", id));
}

public sealed class AutomationRepository(Database db)
{
    public event Action? Changed;

    public List<Automation> All() => db.Query(
        "SELECT id,name,description,trigger,hotkey,enabled,options,steps,run_count,last_run FROM automations ORDER BY name COLLATE NOCASE",
        r => new Automation
        {
            Id = r.GetInt64(0), Name = r.GetString(1), Description = r.GetString(2), Trigger = r.GetString(3), Hotkey = r.GetString(4),
            Enabled = r.GetBoolean(5), Options = Json.Read<TriggerOptions>(r.GetString(6)) ?? new(),
            Steps = Json.Read<List<AutomationStep>>(r.GetString(7)) ?? [], RunCount = r.GetInt32(8),
            LastRun = r.IsDBNull(9) ? null : Database.FromMs(r.GetInt64(9)),
        });

    public long Save(Automation a)
    {
        (string, object?)[] p =
        [
            ("@n", a.Name), ("@d", a.Description), ("@t", a.Trigger), ("@h", a.Hotkey), ("@e", a.Enabled ? 1 : 0),
            ("@o", Json.Write(a.Options)), ("@s", Json.Write(a.Steps)), ("@i", a.Id),
        ];
        if (a.Id == 0) a.Id = db.Insert("INSERT INTO automations(name,description,trigger,hotkey,enabled,options,steps) VALUES(@n,@d,@t,@h,@e,@o,@s)", p);
        else db.Exec("UPDATE automations SET name=@n,description=@d,trigger=@t,hotkey=@h,enabled=@e,options=@o,steps=@s WHERE id=@i", p);
        Changed?.Invoke();
        return a.Id;
    }

    public void Delete(long id)
    {
        db.Exec("DELETE FROM automations WHERE id=@i", ("@i", id));
        db.Exec("DELETE FROM favorites WHERE kind='automation' AND ref=@r", ("@r", id.ToString()));
        Changed?.Invoke();
    }

    public void Log(Automation a, bool ok, string message, int ms)
    {
        db.Transaction(() =>
        {
            db.Exec("INSERT INTO automation_log(name,at,ok,message,duration_ms) VALUES(@n,@t,@o,@m,@d)",
                ("@n", a.Name), ("@t", Database.Ms(DateTime.Now)), ("@o", ok ? 1 : 0), ("@m", message), ("@d", ms));
            db.Exec("UPDATE automations SET run_count=run_count+1,last_run=@t WHERE id=@i", ("@t", Database.Ms(DateTime.Now)), ("@i", a.Id));
            db.Exec("DELETE FROM automation_log WHERE id NOT IN (SELECT id FROM automation_log ORDER BY id DESC LIMIT 500)");
        });
    }

    public List<AutomationLogEntry> RecentLog(int max = 50) => db.Query(
        "SELECT id,name,at,ok,message,duration_ms FROM automation_log ORDER BY id DESC LIMIT @m",
        r => new AutomationLogEntry(r.GetInt64(0), r.GetString(1), Database.FromMs(r.GetInt64(2)), r.GetBoolean(3), r.GetString(4), r.GetInt32(5)), ("@m", max));
    public void ClearLog() => db.Exec("DELETE FROM automation_log");
}

public sealed class FavoriteRepository(Database db)
{
    public event Action? Changed;
    public bool Is(string kind, string id) => db.Scalar<int>("SELECT COUNT(*) FROM favorites WHERE kind=@k AND ref=@r", ("@k", kind), ("@r", id)) > 0;
    public void Set(string kind, string id, bool on)
    {
        if (on) db.Exec("INSERT OR IGNORE INTO favorites(kind,ref,added_at) VALUES(@k,@r,@t)", ("@k", kind), ("@r", id), ("@t", Database.Ms(DateTime.Now)));
        else db.Exec("DELETE FROM favorites WHERE kind=@k AND ref=@r", ("@k", kind), ("@r", id));
        Changed?.Invoke();
    }
    public bool Toggle(string kind, string id) { var on = !Is(kind, id); Set(kind, id, on); return on; }
    public List<(string Kind, string Ref)> All() => db.Query("SELECT kind,ref FROM favorites ORDER BY added_at", r => (r.GetString(0), r.GetString(1)));
}

public static class Metrics
{
    public const string Copy = "copy", Paste = "paste", Snippet = "snippet", Automation = "automation", Tool = "tool", Command = "command";
}

public sealed class StatsRepository(Database db)
{
    public Func<bool> Enabled { get; set; } = () => true;

    /// <param name="chars">Caracteres que el usuario se ahorró escribir.</param>
    public void Record(string metric, string key = "", int chars = 0, DateTime? day = null)
    {
        if (!Enabled()) return;
        db.Exec("""
            INSERT INTO usage_daily(day,metric,key,count,chars) VALUES(@d,@m,@k,1,@c)
            ON CONFLICT(day,metric,key) DO UPDATE SET count=count+1, chars=chars+@c
            """, ("@d", (day ?? DateTime.Now).ToString("yyyy-MM-dd")), ("@m", metric), ("@k", key), ("@c", Math.Max(0, chars)));
    }

    public Dictionary<DateTime, int> Daily(string metric, DateTime from, DateTime to) => db.Query(
        "SELECT day,SUM(count) FROM usage_daily WHERE metric=@m AND day BETWEEN @a AND @b GROUP BY day",
        r => (DateTime.ParseExact(r.GetString(0), "yyyy-MM-dd", null), r.GetInt32(1)),
        ("@m", metric), ("@a", from.ToString("yyyy-MM-dd")), ("@b", to.ToString("yyyy-MM-dd"))).ToDictionary(x => x.Item1, x => x.Item2);

    public (int Count, long Chars) Total(string metric, DateTime from, DateTime to) => db.Query(
        "SELECT COALESCE(SUM(count),0),COALESCE(SUM(chars),0) FROM usage_daily WHERE metric=@m AND day BETWEEN @a AND @b",
        r => (r.GetInt32(0), r.GetInt64(1)), ("@m", metric), ("@a", from.ToString("yyyy-MM-dd")), ("@b", to.ToString("yyyy-MM-dd")))[0];

    public List<(string Key, int Count)> Top(string metric, DateTime from, DateTime to, int max = 5) => db.Query(
        "SELECT key,SUM(count) n FROM usage_daily WHERE metric=@m AND key<>'' AND day BETWEEN @a AND @b GROUP BY key ORDER BY n DESC,key LIMIT @x",
        r => (r.GetString(0), r.GetInt32(1)), ("@m", metric), ("@a", from.ToString("yyyy-MM-dd")), ("@b", to.ToString("yyyy-MM-dd")), ("@x", max));

    /// <summary>Segundos = caracteres no escritos ÷ velocidad de escritura + pegados desde el panel × segundos por pegado.</summary>
    public double SavedSeconds(DateTime from, DateTime to, int cpm, double perPaste)
    {
        var chars = Total(Metrics.Snippet, from, to).Chars + Total(Metrics.Automation, from, to).Chars;
        return chars * 60.0 / Math.Max(1, cpm) + Total(Metrics.Paste, from, to).Count * perPaste;
    }

    public void Clear() => db.Exec("DELETE FROM usage_daily");
}

public sealed class LauncherRepository(Database db)
{
    public Dictionary<string, (int Count, DateTime Last)> Usage() => db.Query(
        "SELECT key,count,last_used FROM launcher_usage", r => (r.GetString(0), (r.GetInt32(1), Database.FromMs(r.GetInt64(2)))))
        .ToDictionary(x => x.Item1, x => x.Item2);

    public void RecordUse(string key) => db.Exec(
        "INSERT INTO launcher_usage(key,count,last_used) VALUES(@k,1,@t) ON CONFLICT(key) DO UPDATE SET count=count+1,last_used=@t",
        ("@k", key), ("@t", Database.Ms(DateTime.Now)));

    public void AddHistory(string q)
    {
        if (string.IsNullOrWhiteSpace(q)) return;
        db.Exec("INSERT INTO launcher_history(query,at) VALUES(@q,@t) ON CONFLICT(query) DO UPDATE SET at=@t", ("@q", q.Trim()), ("@t", Database.Ms(DateTime.Now)));
        db.Exec("DELETE FROM launcher_history WHERE query NOT IN (SELECT query FROM launcher_history ORDER BY at DESC LIMIT 100)");
    }
    public List<string> History() => db.Query("SELECT query FROM launcher_history ORDER BY at DESC", r => r.GetString(0));
    public void ClearHistory() { db.Exec("DELETE FROM launcher_history"); db.Exec("DELETE FROM launcher_usage"); }
}
