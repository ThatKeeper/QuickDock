namespace QuickDock.Core.Storage;

/// <summary>Migraciones en orden. Nunca se edita una publicada: se añade otra al final.</summary>
public static class Migrations
{
    public static readonly string[] All =
    [
        // 1: esquema inicial
        """
        CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE folders(id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE, color TEXT NOT NULL DEFAULT '');
        CREATE TABLE clips(
            id INTEGER PRIMARY KEY, kind INTEGER NOT NULL, text TEXT, secret BLOB, length INTEGER NOT NULL DEFAULT 0,
            search TEXT NOT NULL DEFAULT '', hash TEXT NOT NULL UNIQUE, similar_key TEXT NOT NULL,
            source_app TEXT NOT NULL DEFAULT '', created_at INTEGER NOT NULL, copy_count INTEGER NOT NULL DEFAULT 1,
            pinned INTEGER NOT NULL DEFAULT 0, folder_id INTEGER REFERENCES folders(id) ON DELETE SET NULL,
            sensitive INTEGER NOT NULL DEFAULT 0, has_rich INTEGER NOT NULL DEFAULT 0,
            width INTEGER NOT NULL DEFAULT 0, height INTEGER NOT NULL DEFAULT 0, expires_at INTEGER);
        CREATE INDEX ix_clips_created ON clips(created_at DESC);
        CREATE INDEX ix_clips_similar ON clips(similar_key);
        CREATE TABLE clip_data(clip_id INTEGER NOT NULL REFERENCES clips(id) ON DELETE CASCADE, format TEXT NOT NULL, data BLOB NOT NULL, PRIMARY KEY(clip_id, format));
        CREATE TABLE clip_tags(clip_id INTEGER NOT NULL REFERENCES clips(id) ON DELETE CASCADE, tag TEXT NOT NULL COLLATE NOCASE, PRIMARY KEY(clip_id, tag));
        CREATE TABLE sequences(id INTEGER PRIMARY KEY, name TEXT NOT NULL, created_at INTEGER NOT NULL);
        CREATE TABLE sequence_items(sequence_id INTEGER NOT NULL REFERENCES sequences(id) ON DELETE CASCADE, position INTEGER NOT NULL,
            clip_id INTEGER NOT NULL REFERENCES clips(id) ON DELETE CASCADE, PRIMARY KEY(sequence_id, position));
        CREATE TABLE snippets(id INTEGER PRIMARY KEY, name TEXT NOT NULL, trigger TEXT NOT NULL DEFAULT '', content TEXT NOT NULL DEFAULT '',
            category TEXT NOT NULL DEFAULT 'General', description TEXT NOT NULL DEFAULT '', hotkey TEXT NOT NULL DEFAULT '',
            enabled INTEGER NOT NULL DEFAULT 1, literal INTEGER NOT NULL DEFAULT 0, options TEXT NOT NULL DEFAULT '{}', image BLOB,
            use_count INTEGER NOT NULL DEFAULT 0, last_used INTEGER);
        CREATE TABLE automations(id INTEGER PRIMARY KEY, name TEXT NOT NULL, description TEXT NOT NULL DEFAULT '', trigger TEXT NOT NULL DEFAULT '',
            hotkey TEXT NOT NULL DEFAULT '', enabled INTEGER NOT NULL DEFAULT 1, options TEXT NOT NULL DEFAULT '{}', steps TEXT NOT NULL DEFAULT '[]',
            run_count INTEGER NOT NULL DEFAULT 0, last_run INTEGER);
        CREATE TABLE automation_log(id INTEGER PRIMARY KEY, name TEXT NOT NULL, at INTEGER NOT NULL, ok INTEGER NOT NULL, message TEXT NOT NULL, duration_ms INTEGER NOT NULL);
        CREATE TABLE favorites(kind TEXT NOT NULL, ref TEXT NOT NULL, added_at INTEGER NOT NULL, PRIMARY KEY(kind, ref));
        CREATE TABLE usage_daily(day TEXT NOT NULL, metric TEXT NOT NULL, key TEXT NOT NULL, count INTEGER NOT NULL, chars INTEGER NOT NULL, PRIMARY KEY(day, metric, key));
        CREATE TABLE launcher_usage(key TEXT PRIMARY KEY, count INTEGER NOT NULL, last_used INTEGER NOT NULL);
        CREATE TABLE launcher_history(query TEXT PRIMARY KEY, at INTEGER NOT NULL);
        """,
        // 2: sugerencias según la app en la que se pega
        """
        CREATE TABLE clip_pastes(clip_id INTEGER NOT NULL REFERENCES clips(id) ON DELETE CASCADE, app TEXT NOT NULL COLLATE NOCASE,
            count INTEGER NOT NULL, last_at INTEGER NOT NULL, PRIMARY KEY(clip_id, app));
        CREATE INDEX ix_pastes_app ON clip_pastes(app);
        """,
        // 3: documentos, plantillas, recordatorios, concentración e historial de herramientas
        """
        CREATE TABLE documents(id INTEGER PRIMARY KEY, title TEXT NOT NULL DEFAULT '', content TEXT NOT NULL DEFAULT '', path TEXT NOT NULL DEFAULT '',
            caret INTEGER NOT NULL DEFAULT 0, is_open INTEGER NOT NULL DEFAULT 1, created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL, opened_at INTEGER NOT NULL);
        CREATE TABLE templates(id INTEGER PRIMARY KEY, name TEXT NOT NULL, description TEXT NOT NULL DEFAULT '', category TEXT NOT NULL DEFAULT 'Personal', tags TEXT NOT NULL DEFAULT '',
            content TEXT NOT NULL DEFAULT '', trigger TEXT NOT NULL DEFAULT '', options TEXT NOT NULL DEFAULT '{}', created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL,
            use_count INTEGER NOT NULL DEFAULT 0, last_used INTEGER);
        CREATE TABLE reminders(id INTEGER PRIMARY KEY, title TEXT NOT NULL, description TEXT NOT NULL DEFAULT '', category TEXT NOT NULL DEFAULT '', priority INTEGER NOT NULL DEFAULT 1,
            start_at INTEGER NOT NULL, due_at INTEGER NOT NULL, repeat TEXT NOT NULL DEFAULT '{}', sound INTEGER NOT NULL DEFAULT 1, notify INTEGER NOT NULL DEFAULT 1,
            snoozed_until INTEGER, notified INTEGER NOT NULL DEFAULT 0, done_at INTEGER, created_at INTEGER NOT NULL);
        CREATE INDEX ix_reminders_due ON reminders(done_at, due_at);
        CREATE TABLE focus_log(id INTEGER PRIMARY KEY, kind INTEGER NOT NULL, started_at INTEGER NOT NULL, seconds INTEGER NOT NULL, completed INTEGER NOT NULL);
        CREATE INDEX ix_focus_started ON focus_log(started_at);
        CREATE TABLE tool_history(id INTEGER PRIMARY KEY, tool TEXT NOT NULL, input TEXT NOT NULL, output TEXT NOT NULL, detail TEXT NOT NULL DEFAULT '', at INTEGER NOT NULL, favorite INTEGER NOT NULL DEFAULT 0);
        CREATE INDEX ix_history_tool ON tool_history(tool, at DESC);
        CREATE TABLE tool_state(key TEXT PRIMARY KEY, value TEXT NOT NULL);
        """,
    ];

    public static void Apply(Database db)
    {
        var version = db.Scalar<int>("PRAGMA user_version");
        if (version > All.Length)
            throw new InvalidOperationException("La base de datos pertenece a una versión más nueva de QuickDock. Actualiza la aplicación.");
        if (version == All.Length) return;
        if (version > 0)
        {
            var backup = $"{db.Path}.v{version}.bak";
            File.Delete(backup);
            db.Exec("VACUUM INTO @p", ("@p", backup));
        }
        for (var i = version; i < All.Length; i++)
        {
            var n = i;
            db.Transaction(() => { db.Exec(All[n]); db.Exec($"PRAGMA user_version={n + 1}"); });
        }
    }
}
