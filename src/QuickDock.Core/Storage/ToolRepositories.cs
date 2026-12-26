using System.Text.Json;
using Microsoft.Data.Sqlite;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;

namespace QuickDock.Core.Storage;

public sealed class DocumentRepository(Database db)
{
    private const string Cols = "id,title,path,caret,is_open,updated_at,content";
    private static Document Map(SqliteDataReader r) => new() { Id = r.GetInt64(0), Title = r.GetString(1), Path = r.GetString(2), Caret = r.GetInt32(3), IsOpen = r.GetBoolean(4), UpdatedAt = Database.FromMs(r.GetInt64(5)), Content = r.GetString(6) };
    public List<Document> Open() => db.Query($"SELECT {Cols} FROM documents WHERE is_open=1 ORDER BY id", Map);
    /// <summary>Sin contenido completo: la lista solo necesita el principio.</summary>
    public List<Document> Recent(string search = "", int max = 100) => db.Query("SELECT id,title,path,caret,is_open,updated_at,substr(content,1,160) FROM documents WHERE @s='' OR instr(lower(title||' '||content),lower(@s))>0 ORDER BY opened_at DESC LIMIT @m", Map, ("@s", search.Trim()), ("@m", max));
    public Document? Get(long id) => db.Query($"SELECT {Cols} FROM documents WHERE id=@i", Map, ("@i", id)).FirstOrDefault();
    public Document? ByPath(string path) => db.Query($"SELECT {Cols} FROM documents WHERE path=@p COLLATE NOCASE", Map, ("@p", path)).FirstOrDefault();
    public long Save(Document d)
    {
        var now = Database.Ms(DateTime.Now); d.UpdatedAt = DateTime.Now;
        (string, object?)[] a = [("@t", d.Title), ("@c", d.Content), ("@p", d.Path), ("@k", d.Caret), ("@o", d.IsOpen ? 1 : 0), ("@n", now), ("@i", d.Id)];
        if (d.Id == 0) d.Id = db.Insert("INSERT INTO documents(title,content,path,caret,is_open,created_at,updated_at,opened_at) VALUES(@t,@c,@p,@k,@o,@n,@n,@n)", a);
        else db.Exec("UPDATE documents SET title=@t,content=@c,path=@p,caret=@k,is_open=@o,updated_at=@n WHERE id=@i", a);
        return d.Id;
    }
    public void SetOpen(long id, bool open, int caret = 0) => db.Exec("UPDATE documents SET is_open=@o,caret=@k" + (open ? ",opened_at=@n" : "") + " WHERE id=@i", ("@o", open ? 1 : 0), ("@k", caret), ("@n", Database.Ms(DateTime.Now)), ("@i", id));
    public void Delete(long id) => db.Exec("DELETE FROM documents WHERE id=@i", ("@i", id));
}

public sealed class TemplateRepository(Database db)
{
    public event Action? Changed;
    public List<Template> All() => db.Query("SELECT id,name,description,category,tags,content,trigger,options,created_at,updated_at,use_count,last_used FROM templates ORDER BY category COLLATE NOCASE,name COLLATE NOCASE", r => new Template
    {
        Id = r.GetInt64(0), Name = r.GetString(1), Description = r.GetString(2), Category = r.GetString(3), Tags = r.GetString(4), Content = r.GetString(5), Trigger = r.GetString(6),
        Options = Json.Read<TriggerOptions>(r.GetString(7)) ?? new(), CreatedAt = Database.FromMs(r.GetInt64(8)), UpdatedAt = Database.FromMs(r.GetInt64(9)), UseCount = r.GetInt32(10), LastUsed = r.IsDBNull(11) ? null : Database.FromMs(r.GetInt64(11)),
    });
    public long Save(Template t)
    {
        var now = DateTime.Now; t.UpdatedAt = now; if (t.Id == 0) t.CreatedAt = now;
        (string, object?)[] a = [("@n", t.Name), ("@d", t.Description), ("@g", t.Category), ("@s", t.Tags), ("@c", t.Content), ("@t", t.Trigger), ("@o", Json.Write(t.Options)), ("@w", Database.Ms(now)), ("@i", t.Id)];
        if (t.Id == 0) t.Id = db.Insert("INSERT INTO templates(name,description,category,tags,content,trigger,options,created_at,updated_at) VALUES(@n,@d,@g,@s,@c,@t,@o,@w,@w)", a);
        else db.Exec("UPDATE templates SET name=@n,description=@d,category=@g,tags=@s,content=@c,trigger=@t,options=@o,updated_at=@w WHERE id=@i", a);
        Changed?.Invoke();
        return t.Id;
    }
    public void Delete(long id) { db.Exec("DELETE FROM templates WHERE id=@i", ("@i", id)); db.Exec("DELETE FROM favorites WHERE kind='template' AND ref=@r", ("@r", id.ToString())); Changed?.Invoke(); }
    public void RecordUse(long id) => db.Exec("UPDATE templates SET use_count=use_count+1,last_used=@t WHERE id=@i", ("@t", Database.Ms(DateTime.Now)), ("@i", id));
}

public sealed class ReminderRepository(Database db)
{
    public event Action? Changed;
    private const string Cols = "id,title,description,category,priority,start_at,due_at,repeat,sound,notify,snoozed_until,notified,done_at";
    private static Reminder Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0), Title = r.GetString(1), Description = r.GetString(2), Category = r.GetString(3), Priority = (Priority)r.GetInt32(4), Start = Database.FromMs(r.GetInt64(5)), Due = Database.FromMs(r.GetInt64(6)),
        Repeat = Json.Read<Repeat>(r.GetString(7)) ?? Repeat.Never, Sound = r.GetBoolean(8), Notify = r.GetBoolean(9), SnoozedUntil = r.IsDBNull(10) ? null : Database.FromMs(r.GetInt64(10)), Notified = r.GetBoolean(11), DoneAt = r.IsDBNull(12) ? null : Database.FromMs(r.GetInt64(12)),
    };
    public List<Reminder> All() => db.Query($"SELECT {Cols} FROM reminders ORDER BY done_at IS NOT NULL, CASE WHEN done_at IS NULL THEN COALESCE(snoozed_until,due_at) ELSE -done_at END", Map);
    public Reminder? Get(long id) => db.Query($"SELECT {Cols} FROM reminders WHERE id=@i", Map, ("@i", id)).FirstOrDefault();
    public long Save(Reminder r)
    {
        (string, object?)[] a = [("@t", r.Title), ("@d", r.Description), ("@c", r.Category), ("@p", (int)r.Priority), ("@s", Database.Ms(r.Start)), ("@u", Database.Ms(r.Due)), ("@r", Json.Write(r.Repeat)), ("@o", r.Sound ? 1 : 0), ("@n", r.Notify ? 1 : 0),
            ("@z", r.SnoozedUntil is { } z ? Database.Ms(z) : null), ("@f", r.Notified ? 1 : 0), ("@x", r.DoneAt is { } x ? Database.Ms(x) : null), ("@w", Database.Ms(DateTime.Now)), ("@i", r.Id)];
        if (r.Id == 0) r.Id = db.Insert("INSERT INTO reminders(title,description,category,priority,start_at,due_at,repeat,sound,notify,snoozed_until,notified,done_at,created_at) VALUES(@t,@d,@c,@p,@s,@u,@r,@o,@n,@z,@f,@x,@w)", a);
        else db.Exec("UPDATE reminders SET title=@t,description=@d,category=@c,priority=@p,start_at=@s,due_at=@u,repeat=@r,sound=@o,notify=@n,snoozed_until=@z,notified=@f,done_at=@x WHERE id=@i", a);
        Changed?.Invoke();
        return r.Id;
    }
    public void Delete(long id) { db.Exec("DELETE FROM reminders WHERE id=@i", ("@i", id)); Changed?.Invoke(); }

    /// <summary>Uno que se repite pasa a su próxima fecha; uno único queda hecho.</summary>
    public void Complete(Reminder r, DateTime? at = null)
    {
        var now = at ?? DateTime.Now; r.SnoozedUntil = null; r.Notified = false;
        // Completar por adelantado también avanza: la fecha pendiente cuenta como hecha
        if (r.Repeat.Next(r.Start, r.Due > now ? r.Due : now) is { } next && r.Repeats) r.Due = next; else r.DoneAt = now;
        Save(r);
    }
    public void Reopen(Reminder r) { r.DoneAt = null; r.Notified = r.Due <= DateTime.Now; Save(r); }
    public void Snooze(Reminder r, DateTime until) { r.SnoozedUntil = until; r.Notified = false; Save(r); }

    public List<Reminder> ToNotify(DateTime now) => db.Query($"SELECT {Cols} FROM reminders WHERE done_at IS NULL AND notified=0 AND COALESCE(snoozed_until,due_at)<=@n ORDER BY COALESCE(snoozed_until,due_at)", Map, ("@n", Database.Ms(now)));
    public void MarkNotified(long id) { db.Exec("UPDATE reminders SET notified=1 WHERE id=@i", ("@i", id)); Changed?.Invoke(); }
    public DateTime? NextDue() => db.Scalar<long?>("SELECT MIN(COALESCE(snoozed_until,due_at)) FROM reminders WHERE done_at IS NULL AND notified=0") is { } ms ? Database.FromMs(ms) : null;
}

public sealed class FocusRepository(Database db)
{
    public void Add(FocusKind kind, DateTime started, int seconds, bool completed) => db.Exec("INSERT INTO focus_log(kind,started_at,seconds,completed) VALUES(@k,@s,@n,@c)", ("@k", (int)kind), ("@s", Database.Ms(started)), ("@n", seconds), ("@c", completed ? 1 : 0));
    public List<FocusEntry> Between(DateTime from, DateTime to) => db.Query("SELECT kind,started_at,seconds,completed FROM focus_log WHERE started_at>=@a AND started_at<@b ORDER BY started_at DESC", r => new FocusEntry((FocusKind)r.GetInt32(0), Database.FromMs(r.GetInt64(1)), r.GetInt32(2), r.GetBoolean(3)), ("@a", Database.Ms(from)), ("@b", Database.Ms(to)));
    public void Clear() => db.Exec("DELETE FROM focus_log");
}

/// <summary>Resultados recientes de cálculos, colores, identificadores y conversiones.</summary>
public sealed class HistoryRepository(Database db)
{
    public const int Limit = 300;
    public event Action<string>? Changed;
    /// <summary>Repetir lo mismo lo sube al principio en vez de duplicarlo.</summary>
    public long Add(string tool, string input, string output, string detail = "")
    {
        long id = 0; var now = Database.Ms(DateTime.Now);
        db.Transaction(() =>
        {
            now = Math.Max(now, db.Scalar<long>("SELECT COALESCE(MAX(at),0)+1 FROM tool_history WHERE tool=@t", ("@t", tool))); // orden estable dentro del mismo milisegundo
            id = db.Scalar<long>("SELECT id FROM tool_history WHERE tool=@t AND input=@i AND output=@o", ("@t", tool), ("@i", input), ("@o", output));
            if (id > 0) db.Exec("UPDATE tool_history SET at=@n WHERE id=@d", ("@n", now), ("@d", id));
            else id = db.Insert("INSERT INTO tool_history(tool,input,output,detail,at) VALUES(@t,@i,@o,@x,@n)", ("@t", tool), ("@i", input), ("@o", output), ("@x", detail), ("@n", now));
            db.Exec("DELETE FROM tool_history WHERE tool=@t AND favorite=0 AND id NOT IN (SELECT id FROM tool_history WHERE tool=@t AND favorite=0 ORDER BY at DESC,id DESC LIMIT @l)", ("@t", tool), ("@l", Limit));
        });
        Changed?.Invoke(tool);
        return id;
    }
    public List<HistoryEntry> List(string tool, int max = 100, bool favorites = false) => db.Query("SELECT id,tool,input,output,detail,at,favorite FROM tool_history WHERE tool=@t" + (favorites ? " AND favorite=1" : "") + " ORDER BY at DESC,id DESC LIMIT @m",
        r => new HistoryEntry(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), Database.FromMs(r.GetInt64(5)), r.GetBoolean(6)), ("@t", tool), ("@m", max));
    public void SetFavorite(HistoryEntry e, bool on) { db.Exec("UPDATE tool_history SET favorite=@f WHERE id=@i", ("@f", on ? 1 : 0), ("@i", e.Id)); Changed?.Invoke(e.Tool); }
    public void Delete(HistoryEntry e) { db.Exec("DELETE FROM tool_history WHERE id=@i", ("@i", e.Id)); Changed?.Invoke(e.Tool); }
    /// <summary>Los favoritos se conservan.</summary>
    public void Clear(string tool) { db.Exec("DELETE FROM tool_history WHERE tool=@t AND favorite=0", ("@t", tool)); Changed?.Invoke(tool); }
}

/// <summary>Preferencias y último estado de cada herramienta.</summary>
public sealed class StateStore(Database db)
{
    public T Get<T>(string key) where T : new()
    {
        try { return db.Scalar<string?>("SELECT value FROM tool_state WHERE key=@k", ("@k", key)) is { } s ? Json.Read<T>(s) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }
    public void Set<T>(string key, T value) => db.Exec("INSERT INTO tool_state(key,value) VALUES(@k,@v) ON CONFLICT(key) DO UPDATE SET value=@v", ("@k", key), ("@v", Json.Write(value)));
}
