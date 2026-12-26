using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using QuickDock.Core.Clips;
using QuickDock.Core.Models;
using QuickDock.Core.Text;

namespace QuickDock.Core.Storage;

/// <summary>Cifrado en reposo. La implementación de Windows protege la clave con DPAPI.</summary>
public interface ICipher
{
    byte[] Encrypt(byte[] plain);
    byte[] Decrypt(byte[] cipher);
}

public sealed class ClipFilter
{
    public string Search { get; set; } = "";
    public ClipKind? Kind { get; set; }
    public bool RichOnly { get; set; }
    public bool FavoritesOnly { get; set; }
    public bool PinnedOnly { get; set; }
    public long? FolderId { get; set; }
    public string? Tag { get; set; }
    public string? SimilarTo { get; set; }
    public bool GroupSimilar { get; set; }
    /// <summary>false ordena solo por fecha.</summary>
    public bool PinnedFirst { get; set; } = true;
    public int Limit { get; set; } = 200;
    public int Offset { get; set; }
}

public sealed class ClipRepository(Database db, ICipher cipher)
{
    private const int PreviewChars = 600;
    private const string Protected = """
        (pinned=1 OR folder_id IS NOT NULL OR EXISTS(SELECT 1 FROM favorites f WHERE f.kind='clip' AND f.ref=CAST(clips.id AS TEXT))
         OR EXISTS(SELECT 1 FROM sequence_items s WHERE s.clip_id=clips.id))
        """;

    public event Action? Changed;
    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>Guarda o, si ya existía, lo sube al principio y suma una copia.</summary>
    public long Add(ClipCapture cap, bool sensitive = false, DateTime? expiresAt = null, DateTime? now = null)
    {
        var at = Database.Ms(now ?? DateTime.Now);
        var isImage = cap.ImagePng is not null;
        var isFiles = cap.Files is { Count: > 0 };
        var text = isFiles ? string.Join('\n', cap.Files!) : cap.Text ?? "";
        var kind = isImage ? ClipKind.Image : isFiles ? ClipKind.Files : ContentClassifier.Classify(text);
        var hash = isImage ? Hash(cap.ImagePng!) : Hash(Encoding.UTF8.GetBytes((isFiles ? "F:" : "T:") + text));
        if (sensitive) hash = "S:" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)); // una huella permitiría adivinar el secreto
        long id = 0;
        db.Transaction(() =>
        {
            id = db.Scalar<long>("SELECT id FROM clips WHERE hash=@h", ("@h", hash));
            if (id != 0)
            {
                db.Exec("UPDATE clips SET created_at=@t, copy_count=copy_count+1, source_app=CASE WHEN @a='' THEN source_app ELSE @a END WHERE id=@i",
                    ("@t", at), ("@a", cap.SourceApp), ("@i", id));
                return;
            }
            var rich = !sensitive && (cap.Html is not null || cap.Rtf is not null);
            id = db.Insert("""
                INSERT INTO clips(kind,text,secret,length,search,hash,similar_key,source_app,created_at,sensitive,has_rich,width,height,expires_at)
                VALUES(@k,@x,@s,@l,@q,@h,@m,@a,@t,@n,@r,@w,@g,@e)
                """,
                ("@k", (int)kind), ("@x", sensitive ? null : text), ("@s", sensitive ? cipher.Encrypt(Encoding.UTF8.GetBytes(text)) : null),
                ("@l", text.Length), ("@q", sensitive ? "" : SearchText(text, cap.SourceApp)), ("@h", hash),
                ("@m", isImage || sensitive ? hash : SimilarKey(text, hash)), ("@a", cap.SourceApp), ("@t", at),
                ("@n", sensitive ? 1 : 0), ("@r", rich ? 1 : 0), ("@w", cap.Width), ("@g", cap.Height),
                ("@e", expiresAt is { } e ? Database.Ms(e) : null));
            if (isImage) AddData(id, "png", cap.ImagePng!);
            if (cap.ThumbnailPng is not null) AddData(id, "thumb", cap.ThumbnailPng);
            if (rich && cap.Html is not null) AddData(id, "html", Encoding.UTF8.GetBytes(cap.Html));
            if (rich && cap.Rtf is not null) AddData(id, "rtf", cap.Rtf);
        });
        Changed?.Invoke();
        return id;
    }

    private void AddData(long id, string format, byte[] data) =>
        db.Exec("INSERT INTO clip_data(clip_id,format,data) VALUES(@i,@f,@d)", ("@i", id), ("@f", format), ("@d", data));

    public List<Clip> List(ClipFilter f)
    {
        var where = new List<string>();
        var args = new List<(string, object?)>();
        var n = 0;
        foreach (var word in TextNormalizer.Fold(f.Search).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = $"@w{n++}";
            where.Add($"(c.search LIKE {p} ESCAPE '\\' OR EXISTS(SELECT 1 FROM clip_tags t WHERE t.clip_id=c.id AND t.tag LIKE {p} ESCAPE '\\'))");
            args.Add((p, "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        }
        if (f.Kind is { } k) { where.Add("c.kind=@kind"); args.Add(("@kind", (int)k)); }
        if (f.RichOnly) where.Add("c.has_rich=1");
        if (f.PinnedOnly) where.Add("c.pinned=1");
        if (f.FavoritesOnly) where.Add("fav.ref IS NOT NULL");
        if (f.FolderId is { } fo) { where.Add("c.folder_id=@folder"); args.Add(("@folder", fo)); }
        if (f.Tag is { } tag) { where.Add("EXISTS(SELECT 1 FROM clip_tags t WHERE t.clip_id=c.id AND t.tag=@tag)"); args.Add(("@tag", tag)); }
        if (f.SimilarTo is { } sim) { where.Add("c.similar_key=@sim"); args.Add(("@sim", sim)); }
        var filter = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";
        var group = f.GroupSimilar && f.SimilarTo is null;
        args.Add(("@limit", f.Limit)); args.Add(("@offset", f.Offset));
        var order = f.PinnedFirst ? "c.pinned DESC, c.created_at DESC" : "c.created_at DESC";
        string sql;
        if (group)
            sql = $"""
                WITH m AS (SELECT c.id, ROW_NUMBER() OVER (PARTITION BY c.similar_key ORDER BY c.pinned DESC, c.created_at DESC) rn,
                             COUNT(*) OVER (PARTITION BY c.similar_key) cnt
                           FROM clips c LEFT JOIN favorites fav ON fav.kind='clip' AND fav.ref=CAST(c.id AS TEXT) {filter})
                SELECT {Columns}, m.cnt FROM m JOIN clips c ON c.id=m.id LEFT JOIN favorites fav ON fav.kind='clip' AND fav.ref=CAST(c.id AS TEXT)
                WHERE m.rn=1 ORDER BY {order} LIMIT @limit OFFSET @offset
                """;
        else
            sql = $"""
                SELECT {Columns}, 1 FROM clips c LEFT JOIN favorites fav ON fav.kind='clip' AND fav.ref=CAST(c.id AS TEXT)
                {filter} ORDER BY {order} LIMIT @limit OFFSET @offset
                """;
        var list = db.Query(sql, Map, [.. args]);
        AttachTags(list);
        return list;
    }

    private static readonly string Columns =
        $"c.id,c.kind,substr(c.text,1,{PreviewChars}),c.length,c.source_app,c.created_at,c.copy_count,c.pinned,fav.ref IS NOT NULL,c.folder_id,c.sensitive,c.has_rich,c.width,c.height,c.expires_at,c.similar_key";

    private static Clip Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0), Kind = (ClipKind)r.GetInt32(1), Text = r.IsDBNull(2) ? "" : r.GetString(2), Length = r.GetInt32(3),
        SourceApp = r.GetString(4), CreatedAt = Database.FromMs(r.GetInt64(5)), CopyCount = r.GetInt32(6), Pinned = r.GetBoolean(7),
        Favorite = r.GetBoolean(8), FolderId = r.IsDBNull(9) ? null : r.GetInt64(9), Sensitive = r.GetBoolean(10), HasRich = r.GetBoolean(11),
        Width = r.GetInt32(12), Height = r.GetInt32(13), ExpiresAt = r.IsDBNull(14) ? null : Database.FromMs(r.GetInt64(14)),
        SimilarKey = r.GetString(15), SimilarCount = r.GetInt32(16),
    };

    private void AttachTags(List<Clip> list)
    {
        if (list.Count == 0) return;
        var byId = list.ToDictionary(c => c.Id);
        foreach (var (id, tag) in db.Query($"SELECT clip_id, tag FROM clip_tags WHERE clip_id IN ({string.Join(',', byId.Keys)}) ORDER BY tag",
                     r => (r.GetInt64(0), r.GetString(1))))
            byId[id].Tags.Add(tag);
    }

    public Clip? Get(long id)
    {
        var list = db.Query($"SELECT {Columns}, 1 FROM clips c LEFT JOIN favorites fav ON fav.kind='clip' AND fav.ref=CAST(c.id AS TEXT) WHERE c.id=@i", Map, ("@i", id));
        if (list.Count == 0) return null;
        AttachTags(list);
        list[0].Text = FullText(id);
        return list[0];
    }

    public string FullText(long id)
    {
        var secret = db.Blob("SELECT secret FROM clips WHERE id=@i", ("@i", id));
        return secret is not null ? Encoding.UTF8.GetString(cipher.Decrypt(secret)) : db.Scalar<string?>("SELECT text FROM clips WHERE id=@i", ("@i", id)) ?? "";
    }

    public byte[]? Data(long id, string format) =>
        db.Blob("SELECT data FROM clip_data WHERE clip_id=@i AND format=@f", ("@i", id), ("@f", format));

    /// <summary>Editar crea contenido nuevo: el formato original deja de corresponder y se elimina.</summary>
    public void UpdateText(long id, string text)
    {
        var sensitive = db.Scalar<bool>("SELECT sensitive FROM clips WHERE id=@i", ("@i", id));
        var hash = sensitive ? "S:" + Guid.NewGuid().ToString("N") : Hash(Encoding.UTF8.GetBytes("T:" + text));
        db.Transaction(() =>
        {
            db.Exec("DELETE FROM clips WHERE hash=@h AND id<>@i", ("@h", hash), ("@i", id));
            db.Exec("UPDATE clips SET text=@x, secret=@s, length=@l, search=@q, hash=@h, similar_key=@m, kind=@k, has_rich=0 WHERE id=@i",
                ("@x", sensitive ? null : text), ("@s", sensitive ? cipher.Encrypt(Encoding.UTF8.GetBytes(text)) : null), ("@l", text.Length),
                ("@q", sensitive ? "" : SearchText(text, "")), ("@h", hash), ("@m", sensitive ? hash : SimilarKey(text, hash)),
                ("@k", (int)ContentClassifier.Classify(text)), ("@i", id));
            db.Exec("DELETE FROM clip_data WHERE clip_id=@i AND format IN('html','rtf')", ("@i", id));
        });
        Changed?.Invoke();
    }

    public void SetPinned(long id, bool v) { db.Exec("UPDATE clips SET pinned=@v WHERE id=@i", ("@v", v ? 1 : 0), ("@i", id)); Changed?.Invoke(); }
    public void SetFolder(long id, long? folder) { db.Exec("UPDATE clips SET folder_id=@v WHERE id=@i", ("@v", folder), ("@i", id)); Changed?.Invoke(); }

    public void SetTags(long id, IEnumerable<string> tags)
    {
        db.Transaction(() =>
        {
            db.Exec("DELETE FROM clip_tags WHERE clip_id=@i", ("@i", id));
            foreach (var t in tags.Select(t => t.Trim().TrimStart('#')).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                db.Exec("INSERT INTO clip_tags(clip_id,tag) VALUES(@i,@t)", ("@i", id), ("@t", t));
        });
        Changed?.Invoke();
    }

    public List<string> AllTags() => db.Query("SELECT DISTINCT tag FROM clip_tags ORDER BY tag", r => r.GetString(0));

    public void Delete(params long[] ids)
    {
        db.Transaction(() =>
        {
            foreach (var id in ids)
            {
                db.Exec("DELETE FROM clips WHERE id=@i", ("@i", id));
                db.Exec("DELETE FROM favorites WHERE kind='clip' AND ref=@r", ("@r", id.ToString()));
            }
        });
        Changed?.Invoke();
    }

    /// <summary>Con <paramref name="keepSaved"/> se respetan fijados, favoritos, carpetas y secuencias.</summary>
    public int Clear(bool keepSaved)
    {
        var n = db.Exec("DELETE FROM clips" + (keepSaved ? $" WHERE NOT {Protected}" : ""));
        if (!keepSaved) { db.Exec("DELETE FROM sequences"); db.Exec("DELETE FROM favorites WHERE kind='clip'"); }
        db.Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        Changed?.Invoke();
        return n;
    }

    public int Cleanup(int maxClips, int maxDays, DateTime? now = null)
    {
        var t = now ?? DateTime.Now;
        var n = db.Exec("DELETE FROM clips WHERE expires_at IS NOT NULL AND expires_at<=@t", ("@t", Database.Ms(t)));
        if (maxDays > 0) n += db.Exec($"DELETE FROM clips WHERE created_at<@t AND NOT {Protected}", ("@t", Database.Ms(t.AddDays(-maxDays))));
        if (maxClips > 0)
            n += db.Exec($"DELETE FROM clips WHERE id IN (SELECT id FROM clips WHERE NOT {Protected} ORDER BY created_at DESC LIMIT -1 OFFSET @m)", ("@m", maxClips));
        if (n > 0)
        {
            db.Exec("DELETE FROM favorites WHERE kind='clip' AND CAST(ref AS INTEGER) NOT IN (SELECT id FROM clips)");
            Changed?.Invoke();
        }
        return n;
    }

    public DateTime? NextExpiry()
    {
        var ms = db.Scalar<long>("SELECT COALESCE(MIN(expires_at),0) FROM clips");
        return ms == 0 ? null : Database.FromMs(ms);
    }

    public int Count() => db.Scalar<int>("SELECT COUNT(*) FROM clips");

    // Contexto: qué se pega en cada app
    public void RecordPaste(long id, string app)
    {
        if (app.Length == 0) return;
        db.Exec("""
            INSERT INTO clip_pastes(clip_id,app,count,last_at) SELECT id,@a,1,@t FROM clips WHERE id=@i
            ON CONFLICT(clip_id,app) DO UPDATE SET count=count+1, last_at=@t
            """, ("@i", id), ("@a", app), ("@t", Database.Ms(DateTime.Now)));
    }

    public List<long> SuggestFor(string app, int max = 3) => app.Length == 0 ? [] :
        db.Query("SELECT p.clip_id FROM clip_pastes p JOIN clips c ON c.id=p.clip_id WHERE p.app=@a AND p.count>1 AND c.sensitive=0 ORDER BY p.count DESC, p.last_at DESC LIMIT @m",
            r => r.GetInt64(0), ("@a", app), ("@m", max));

    // Carpetas
    public List<Folder> Folders() => db.Query("SELECT id,name,color FROM folders ORDER BY name", r => new Folder(r.GetInt64(0), r.GetString(1), r.GetString(2)));
    public long AddFolder(string name, string color = "")
    {
        db.Exec("INSERT INTO folders(name,color) VALUES(@n,@c) ON CONFLICT(name) DO NOTHING", ("@n", name.Trim()), ("@c", color));
        var id = db.Scalar<long>("SELECT id FROM folders WHERE name=@n", ("@n", name.Trim()));
        Changed?.Invoke();
        return id;
    }
    public void RenameFolder(long id, string name) { db.Exec("UPDATE OR IGNORE folders SET name=@n WHERE id=@i", ("@n", name.Trim()), ("@i", id)); Changed?.Invoke(); }
    public void DeleteFolder(long id) { db.Exec("DELETE FROM folders WHERE id=@i", ("@i", id)); Changed?.Invoke(); }

    // Secuencias
    public long SaveSequence(string name, IReadOnlyList<long> clipIds)
    {
        long id = 0;
        db.Transaction(() =>
        {
            id = db.Insert("INSERT INTO sequences(name,created_at) VALUES(@n,@t)", ("@n", name), ("@t", Database.Ms(DateTime.Now)));
            for (var i = 0; i < clipIds.Count; i++)
                db.Exec("INSERT INTO sequence_items(sequence_id,position,clip_id) VALUES(@s,@p,@c)", ("@s", id), ("@p", i), ("@c", clipIds[i]));
        });
        Changed?.Invoke();
        return id;
    }
    public List<ClipSequence> Sequences() => db.Query(
        "SELECT s.id,s.name,s.created_at,(SELECT COUNT(*) FROM sequence_items i WHERE i.sequence_id=s.id) FROM sequences s ORDER BY s.created_at DESC",
        r => new ClipSequence(r.GetInt64(0), r.GetString(1), Database.FromMs(r.GetInt64(2)), r.GetInt32(3)));
    public List<long> SequenceItems(long id) => db.Query("SELECT clip_id FROM sequence_items WHERE sequence_id=@i ORDER BY position", r => r.GetInt64(0), ("@i", id));
    public void DeleteSequence(long id) { db.Exec("DELETE FROM sequences WHERE id=@i", ("@i", id)); Changed?.Invoke(); }

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    private static string SearchText(string text, string app) => TextNormalizer.Fold(text.Length > 20000 ? text[..20000] : text) + " " + TextNormalizer.Fold(app);

    /// <summary>Dos textos son similares si solo cambian espacios, mayúsculas, tildes o puntuación.</summary>
    private static string SimilarKey(string text, string hash)
    {
        var sb = new StringBuilder();
        foreach (var c in TextNormalizer.Fold(text)) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.Length < 3 ? hash : Hash(Encoding.UTF8.GetBytes(sb.ToString()));
    }
}
