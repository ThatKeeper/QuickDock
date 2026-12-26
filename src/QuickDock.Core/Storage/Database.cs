using Microsoft.Data.Sqlite;

namespace QuickDock.Core.Storage;

/// <summary>Una conexión compartida y serializada. Las operaciones son cortas; WAL evita esperas de disco.</summary>
public sealed class Database : IDisposable
{
    private readonly SqliteConnection _con;
    private readonly Lock _gate = new();
    private bool _inTransaction;
    public string Path { get; }

    public Database(string path)
    {
        Path = path;
        var dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _con.Open();
        Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON; PRAGMA secure_delete=ON; PRAGMA cache_size=-2000;");
        try { Migrations.Apply(this); }
        catch { _con.Dispose(); throw; }
    }

    public int Exec(string sql, params (string, object?)[] args)
    {
        lock (_gate) { using var c = Command(sql, args); return c.ExecuteNonQuery(); }
    }

    public T Scalar<T>(string sql, params (string, object?)[] args)
    {
        lock (_gate)
        {
            using var c = Command(sql, args);
            var v = c.ExecuteScalar();
            return v is null or DBNull ? default! : (T)Convert.ChangeType(v, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        }
    }

    public byte[]? Blob(string sql, params (string, object?)[] args)
    {
        lock (_gate) { using var c = Command(sql, args); return c.ExecuteScalar() as byte[]; }
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        lock (_gate)
        {
            using var c = Command(sql, args);
            using var r = c.ExecuteReader();
            var list = new List<T>();
            while (r.Read()) list.Add(map(r));
            return list;
        }
    }

    public long Insert(string sql, params (string, object?)[] args)
    {
        lock (_gate)
        {
            using (var c = Command(sql, args)) c.ExecuteNonQuery();
            using var id = Command("SELECT last_insert_rowid()", []);
            return (long)id.ExecuteScalar()!;
        }
    }

    /// <summary>Lock es reentrante, así que <paramref name="work"/> puede usar los métodos normales.</summary>
    public void Transaction(Action work)
    {
        lock (_gate)
        {
            if (_inTransaction) { work(); return; } // se suma a la transacción abierta
            Exec("BEGIN IMMEDIATE");
            _inTransaction = true;
            try { work(); Exec("COMMIT"); }
            catch { Exec("ROLLBACK"); throw; }
            finally { _inTransaction = false; }
        }
    }

    private SqliteCommand Command(string sql, (string, object?)[] args)
    {
        var c = _con.CreateCommand();
        c.CommandText = sql;
        foreach (var (n, v) in args) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return c;
    }

    public static long Ms(DateTime d) => new DateTimeOffset(d).ToUnixTimeMilliseconds();
    public static DateTime FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;

    public void Dispose()
    {
        lock (_gate) _con.Dispose();
    }
}
