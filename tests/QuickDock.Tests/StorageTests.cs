using System.Text;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.Tests;

public abstract class DbTest : IDisposable
{
    protected sealed class XorCipher : ICipher
    {
        public byte[] Encrypt(byte[] p) => [.. p.Select(b => (byte)(b ^ 0x5A))];
        public byte[] Decrypt(byte[] c) => Encrypt(c);
    }
    protected readonly string _dir = Directory.CreateTempSubdirectory("qd-test").FullName;
    protected readonly Database _db;
    protected readonly ClipRepository _clips;
    protected readonly FavoriteRepository _fav;
    protected DbTest() { _db = new Database(Path.Combine(_dir, "t.db")); _clips = new(_db, new XorCipher()); _fav = new(_db); }
    public void Dispose() { _db.Dispose(); Directory.Delete(_dir, true); }
    protected long Add(string t, DateTime? at = null, string app = "Code") => _clips.Add(new ClipCapture { Text = t, SourceApp = app }, now: at);
}

public sealed class ClipListTests : DbTest
{
    [Fact]
    public void DuplicateMovesToTop()
    {
        var a = Add("uno", DateTime.Now.AddMinutes(-3)); Add("dos", DateTime.Now.AddMinutes(-2));
        Assert.Equal(a, Add("uno"));
        var l = _clips.List(new());
        Assert.Equal(2, l.Count); Assert.Equal("uno", l[0].Text); Assert.Equal(2, l[0].CopyCount);
    }

    [Fact]
    public void SearchIgnoresAccentsAndEscapesWildcards()
    {
        Add("Reunión de Programación"); Add("100% seguro"); Add("100 euros");
        Assert.Single(_clips.List(new() { Search = "programacion reunion" }));
        Assert.Single(_clips.List(new() { Search = "100%" }));
    }

    [Fact]
    public void SimilarItemsFold()
    {
        Add("Hola, mundo", DateTime.Now.AddMinutes(-2)); Add("hola   mundo!"); Add("otro texto");
        var l = _clips.List(new() { GroupSimilar = true });
        Assert.Equal(2, l.Count);
        var g = l.Single(c => c.SimilarCount == 2);
        Assert.Equal("hola   mundo!", g.Text);
        Assert.Equal(2, _clips.List(new() { SimilarTo = g.SimilarKey, GroupSimilar = true }).Count);
    }

    [Fact]
    public void FiltersCombine()
    {
        var a = Add("https://a.com"); var b = Add("texto normal");
        var f = _clips.AddFolder("Trabajo");
        _clips.SetFolder(a, f); _clips.SetTags(b, ["#casa", "casa", " "]); _fav.Set("clip", b.ToString(), true); _clips.SetPinned(a, true);
        Assert.Equal(a, _clips.List(new() { Kind = ClipKind.Url }).Single().Id);
        Assert.Equal(a, _clips.List(new() { FolderId = f }).Single().Id);
        Assert.Equal(b, _clips.List(new() { FavoritesOnly = true }).Single().Id);
        Assert.Equal(["casa"], _clips.List(new() { Search = "casa" }).Single().Tags);
        Assert.Equal(a, _clips.List(new())[0].Id);
        _clips.DeleteFolder(f);
        Assert.Null(_clips.Get(a)!.FolderId);
    }
}

public sealed class ClipLifecycleTests : DbTest
{
    [Fact]
    public void SensitiveIsEncryptedUnsearchableAndExpires()
    {
        var id = _clips.Add(new ClipCapture { Text = "S3creto!valor", Html = "<b>S3creto!valor</b>" }, sensitive: true, expiresAt: DateTime.Now.AddMinutes(5));
        Assert.Equal("S3creto!valor", _clips.Get(id)!.Text);
        Assert.Equal("", _clips.List(new())[0].Text);
        Assert.Empty(_clips.List(new() { Search = "secreto" }));
        Assert.Null(_clips.Data(id, "html"));
        _db.Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        using (var fs = new FileStream(_db.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var bytes = new byte[fs.Length]; fs.ReadExactly(bytes);
            Assert.DoesNotContain("S3creto", Encoding.UTF8.GetString(bytes));
        }
        Assert.Equal(1, _clips.Cleanup(0, 0, DateTime.Now.AddMinutes(6)));
    }

    [Fact]
    public void CleanupKeepsWhatTheUserSaved()
    {
        var old = DateTime.Now.AddDays(-90);
        var pin = Add("p", old); _clips.SetPinned(pin, true);
        var fav = Add("f", old); _fav.Set("clip", fav.ToString(), true);
        var seq = Add("s", old); _clips.SaveSequence("sec", [seq]);
        Add("viejo", old);
        for (var i = 0; i < 10; i++) Add("nuevo " + i, DateTime.Now.AddSeconds(i));
        _clips.Cleanup(5, 60);
        var left = _clips.List(new()).Select(c => c.Id).ToHashSet();
        Assert.Equal(8, left.Count); Assert.Superset(new HashSet<long> { pin, fav, seq }, left);
        _clips.Clear(keepSaved: true); Assert.Equal(3, _clips.Count());
        _clips.Clear(keepSaved: false); Assert.Equal(0, _clips.Count());
        Assert.Empty(_fav.All()); Assert.Empty(_clips.Sequences());
    }

    [Fact]
    public void SequenceKeepsOrder()
    {
        var ids = new[] { Add("c"), Add("a"), Add("b") };
        var s = _clips.SaveSequence("x", ids);
        Assert.Equal(ids, _clips.SequenceItems(s)); Assert.Equal(3, _clips.Sequences()[0].Count);
    }
}

public sealed class ClipContentTests : DbTest
{
    [Fact]
    public void EditingDropsRichFormatAndMergesDuplicates()
    {
        var id = _clips.Add(new ClipCapture { Text = "hola", Html = "<b>hola</b>" }); Add("adios");
        Assert.NotNull(_clips.Data(id, "html"));
        _clips.UpdateText(id, "adios");
        Assert.Single(_clips.List(new())); Assert.Null(_clips.Data(id, "html"));
    }

    [Fact]
    public void SuggestsWhatIsPastedOftenInThatApp()
    {
        var a = Add("saludo"); var b = Add("otro");
        _clips.RecordPaste(a, "Outlook"); _clips.RecordPaste(a, "outlook"); _clips.RecordPaste(b, "Outlook");
        Assert.Equal([a], _clips.SuggestFor("OUTLOOK")); Assert.Empty(_clips.SuggestFor("Code"));
    }

    [Fact]
    public void ImagesAndFiles()
    {
        var img = _clips.Add(new ClipCapture { ImagePng = [1, 2, 3], ThumbnailPng = [1], Width = 10, Height = 5 });
        _clips.Add(new ClipCapture { Files = [@"C:\a.txt", @"C:\b.txt"] });
        Assert.Equal(ClipKind.Image, _clips.Get(img)!.Kind); Assert.Equal([1, 2, 3], _clips.Data(img, "png"));
        Assert.Single(_clips.List(new() { Kind = ClipKind.Files, Search = "b.txt" }));
    }
}

public sealed class MigrationTests : DbTest
{
    [Fact]
    public void MigratesFromV1KeepingDataAndABackup()
    {
        var p = Path.Combine(_dir, "old.db");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={p};Pooling=False"))
        {
            c.Open(); using var cmd = c.CreateCommand();
            cmd.CommandText = Migrations.All[0] + "INSERT INTO clips(kind,text,hash,similar_key,created_at) VALUES(0,'viejo','h','s',1); PRAGMA user_version=1;";
            cmd.ExecuteNonQuery();
        }
        using var db = new Database(p);
        Assert.Equal(Migrations.All.Length, db.Scalar<int>("PRAGMA user_version"));
        Assert.Equal("viejo", new ClipRepository(db, new XorCipher()).List(new())[0].Text);
        Assert.True(File.Exists(p + ".v1.bak"));
    }

    [Fact]
    public void RefusesNewerDatabase()
    {
        var p = Path.Combine(_dir, "new.db");
        using (var d = new Database(p)) d.Exec("PRAGMA user_version=999");
        Assert.Throws<InvalidOperationException>(() => new Database(p));
    }
}

public sealed class StoreTests : DbTest
{
    [Fact]
    public void SampleFileImports()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "QuickDock.sln"))) dir = Path.GetDirectoryName(dir)!;
        var sn = new SnippetRepository(_db); var au = new AutomationRepository(_db);
        var r = ImportExport.Import(File.ReadAllText(Path.Combine(dir, "ejemplos", "quickdock-ejemplo.json")), sn, au);
        Assert.Equal(Seeds.Snippets().Count() + Seeds.DeveloperSnippets().Count(), r.Snippets);
        Assert.Equal(Seeds.Automations().Count(), r.Automations);
        Assert.NotNull(r.Settings);
        Assert.All(r.Settings!.Profile.Values, v => Assert.Equal("", v));
        Assert.All(au.All(), a => Assert.False(a.Enabled));
    }

    [Fact]
    public void ExportImportRoundTrip()
    {
        var sn = new SnippetRepository(_db); var au = new AutomationRepository(_db);
        foreach (var s in Seeds.Snippets()) sn.Save(s);
        foreach (var a in Seeds.Automations()) au.Save(a);
        var set = new AppSettings { Accent = "#123456", Profile = { ["mi_correo"] = "privado@x.y" } };
        var json = ImportExport.Export(sn, au, set, includeProfile: false);
        Assert.DoesNotContain("privado@x.y", json);
        var again = ImportExport.Import(json, sn, au);
        Assert.Equal(0, again.Snippets + again.Automations);
        using var other = new Database(Path.Combine(_dir, "b.db"));
        var sn2 = new SnippetRepository(other); var au2 = new AutomationRepository(other);
        var r = ImportExport.Import(json, sn2, au2);
        Assert.Equal((Seeds.Snippets().Count, Seeds.Automations().Count, 0), (r.Snippets, r.Automations, r.Skipped));
        Assert.Equal("#123456", r.Settings!.Accent);
        Assert.All(au2.All(), a => Assert.False(a.Enabled));
        Assert.Equal(sn.All().Select(s => s.Content), sn2.All().Select(s => s.Content));
        Assert.Throws<FormatException>(() => ImportExport.Import("{\"a\":1", sn, au));
    }

    [Theory]
    [InlineData("""{"accent":"#FF8552"}""", "#A67CFF")]
    [InlineData("""{"accent":"#3FBFAE"}""", "#3FBFAE")]
    [InlineData("""{"accent":"#FF8552","lookVersion":1}""", "#FF8552")]
    public void OldDefaultAccentBecomesBrandOnce(string saved, string expected)
    {
        _db.Exec("INSERT INTO settings(key,value) VALUES('app',@v)", ("@v", saved));
        var st = new SettingsStore(_db);
        var s = st.Load();
        Assert.Equal(expected, s.Accent);
        st.Save(s);
        Assert.Equal(expected, st.Load().Accent);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var st = new SettingsStore(_db);
        st.Save(new AppSettings { Radius = 3, Hotkeys = new() { ["clipboard"] = "Ctrl+Alt+B" } });
        var s = st.Load();
        Assert.Equal(3, s.Radius); Assert.Equal("Ctrl+Alt+B", s.Hotkeys["clipboard"]); Assert.Equal("Alt+Space", s.Hotkeys["launcher"]);
        Assert.True(double.IsNaN(s.LastX));
    }

    [Fact]
    public void StatsAreTransparent()
    {
        var st = new StatsRepository(_db); var d = new DateTime(2026, 5, 4);
        st.Record(Metrics.Snippet, "mail:", 100, d); st.Record(Metrics.Snippet, "mail:", 100, d); st.Record(Metrics.Paste, "", 0, d.AddDays(1));
        Assert.Equal(2, st.Daily(Metrics.Snippet, d, d)[d]);
        Assert.Equal(("mail:", 2), st.Top(Metrics.Snippet, d, d.AddDays(2))[0]);
        Assert.Equal(62, st.SavedSeconds(d, d.AddDays(6), 200, 2));
        st.Enabled = () => false; st.Record(Metrics.Copy, "", 0, d); Assert.Equal(0, st.Total(Metrics.Copy, d, d).Count);
    }

    [Fact]
    public void SearchStaysFastWithFiveThousandItems()
    {
        _db.Transaction(() => { for (var i = 0; i < 5000; i++) Add($"elemento {i} " + new string((char)('a' + i % 26), 200)); });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 5; i++) Assert.NotEmpty(_clips.List(new() { Search = "elemento 49", GroupSimilar = true }));
        Assert.True(sw.ElapsedMilliseconds / 5 < 150, $"{sw.ElapsedMilliseconds / 5} ms por búsqueda");
    }
}
