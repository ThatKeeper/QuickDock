using QuickDock.Core.Automations;
using QuickDock.Core.Clips;
using QuickDock.Core.Expansion;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Text;

namespace QuickDock.Tests;

public class ToolsTests
{
    [Theory]
    [InlineData("upper", "ñandú", "ÑANDÚ")]
    [InlineData("title", "hola MUNDO cruel", "Hola Mundo Cruel")]
    [InlineData("sentence", "HOLA. ¿qué tal? bien", "Hola. ¿Qué tal? Bien")]
    [InlineData("reverse", "añ👋🏽b", "b👋🏽ña")]
    [InlineData("spaces", "a   b \n c", "a b\nc")]
    [InlineData("unwrap", "a\r\nb\n\nc", "a b c")]
    [InlineData("sort", "b\nÁ\nc", "Á\nb\nc")]
    [InlineData("dedupe", "a\nb\na", "a\nb")]
    [InlineData("slug", "¡Hola, Año Nuevo 2026!", "hola-ano-nuevo-2026")]
    [InlineData("urlenc", "a b&ñ", "a%20b%26%C3%B1")]
    [InlineData("urldec", "a%20b+c", "a b c")]
    [InlineData("b64enc", "ñ", "w7E=")]
    [InlineData("b64dec", "w7E", "ñ")]
    [InlineData("jsonmin", "{ \"a\": [1, 2], }", "{\"a\":[1,2]}")]
    [InlineData("plain", "<p>Hola <b>tú</b></p>", "Hola tú")]
    [InlineData("urls", "ve a https://a.com/x. y www.b.es", "https://a.com/x\nwww.b.es")]
    [InlineData("emails", "a@b.com, A@B.com c@d.org.", "a@b.com\nc@d.org")]
    [InlineData("camel", "Nombre de variable", "nombreDeVariable")]
    [InlineData("snake", "nombreDeVariable", "nombre_de_variable")]
    [InlineData("numbase", "0xFF", "255")]
    public void Transforms(string id, string input, string expected) => Assert.Equal(expected, TextTools.Find(id)!.Run(input));

    [Theory]
    [InlineData("json", "{a}")] [InlineData("b64dec", "***")] [InlineData("urls", "nada")] [InlineData("jwt", "x")] [InlineData("epoch", "99999999999999999")]
    public void InvalidInputExplainsItself(string id, string input) => Assert.NotEmpty(Assert.Throws<FormatException>(() => TextTools.Find(id)!.Run(input)).Message);

    [Fact]
    public void EveryToolSurvivesOddInput()
    {
        foreach (var t in TextTools.All)
            foreach (var s in new[] { "", " ", "\n", "🙂", "a\0b", "%", new string('x', 5000) })
                try { t.Run(s); } catch (FormatException) { }
    }

    [Fact]
    public void MarkdownToHtml()
    {
        var h = Markdown.ToHtml("# Título\n\nHola **mundo** y `a<b`\n\n- uno\n- dos\n\n1. x\n\n> cita\n\n```\n<x>\n```\n[l](http://a.b)");
        foreach (var x in new[] { "<h1>Título</h1>", "<strong>mundo</strong>", "<code>a&lt;b</code>", "<ul>\n<li>uno</li>\n<li>dos</li>\n</ul>", "<ol>", "<blockquote>\n<p>cita</p>", "<pre><code>&lt;x&gt;\n</code></pre>", "<a href=\"http://a.b\">l</a>" })
            Assert.Contains(x, h);
        Assert.Contains("snake_case_name", Markdown.ToHtml("snake_case_name"));
    }

    [Theory]
    [InlineData("25*4", 100)] [InlineData("2+3*4", 14)] [InlineData("-2^2", -4)] [InlineData("2^3^2", 512)] [InlineData("(1+2)/4", 0.75)]
    [InlineData("15% de 200", 30)] [InlineData("200+10%", 220)] [InlineData("1,5*2", 3)] [InlineData("1.234,5+0", 1234.5)] [InlineData("sqrt(16)+pi*0", 4)] [InlineData("10 mod 3", 1)]
    public void Calculates(string e, double v) { Assert.True(Calculator.TryEvaluate(e, out var r)); Assert.Equal(v, r, 9); }

    [Theory] [InlineData("1/0")] [InlineData("2+")] [InlineData("hola")] [InlineData("(1")] [InlineData("")]
    public void RejectsBadMath(string e) => Assert.False(Calculator.TryEvaluate(e, out _));

    [Fact] public void DeepNestingDoesNotCrash() => Assert.False(Calculator.TryEvaluate(new string('(', 299), out _));

    [Theory]
    [InlineData("https://a.com/x?y=1", ClipKind.Url)] [InlineData("a@b.com", ClipKind.Email)] [InlineData("#FF8552", ClipKind.Color)]
    [InlineData("1.234,50 €", ClipKind.Number)] [InlineData("+34 600 123 456", ClipKind.Number)] [InlineData("Hola, ¿cómo estás?", ClipKind.Text)]
    [InlineData("public class A { }\nreturn x;", ClipKind.Code)] [InlineData("{\"a\": 1}", ClipKind.Code)] [InlineData("SELECT a FROM b", ClipKind.Code)]
    [InlineData("<div class=\"a\"><b>x</b></div>", ClipKind.Code)] [InlineData("Compra pan; leche y huevos (dos docenas).", ClipKind.Text)]
    public void Classifies(string t, ClipKind k) => Assert.Equal(k, ContentClassifier.Classify(t));

    [Theory]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789", true)] [InlineData("4111 1111 1111 1111", true)] [InlineData("4111 1111 1111 1112", false)]
    [InlineData("Tr0ub4dor&3x", true)] [InlineData("password: hunter2x", true)] [InlineData("-----BEGIN RSA PRIVATE KEY-----\nabc", true)]
    [InlineData("Hola, nos vemos a las 10!", false)] [InlineData("https://a.com/?q=A1b", false)] [InlineData("MiVariable123", false)] [InlineData("Array<int>(3)!", false)]
    public void DetectsSecrets(string t, bool secret) => Assert.Equal(secret, SensitiveDetector.Detect(t) is not null);

    [Fact]
    public void FuzzyOrdersByQuality()
    {
        double S(string q, string t) => Fuzzy.Score(q, t);
        Assert.True(S("code", "Code") > S("code", "Code Runner"));
        Assert.True(S("code", "Code Runner") > S("code", "Visual Studio Code"));
        Assert.True(S("vsc", "Visual Studio Code") > 60);
        Assert.True(S("configuracion", "Configuración") == 100);
        Assert.Equal(0, S("xyz", "Notepad")); Assert.Equal(0, S("ab", "a very big thing about"[..5]));
    }

    private sealed class FakeProvider(params string[] titles) : ILauncherProvider
    {
        public IEnumerable<LauncherItem> Query(string q, CancellationToken ct) => titles.Select(t => new LauncherItem { Key = t, Title = t, Score = Fuzzy.Score(q, t) });
    }
    [Fact]
    public void UsageAndFavoritesLift()
    {
        var e = new LauncherEngine([new FakeProvider("Nota A", "Nota B", "Otra cosa")]);
        e.Usage = () => new() { ["Nota B"] = (8, DateTime.Now) };
        Assert.Equal("Nota B", e.Search("nota")[0].Key); Assert.Equal(2, e.Search("nota").Count);
        e.Usage = () => []; e.Favorites = () => ["Nota B"]; Assert.Equal("Nota B", e.Search("nota")[0].Key);
        Assert.True(LauncherEngine.Frecency(8, DateTime.Now.AddDays(-28), DateTime.Now) < 6);
    }

    private sealed class FakeHost : IAutomationHost
    {
        public List<string> Log = []; public string? Clip = "hola"; public Dictionary<string, string>? Answer = []; public string? Selection = "sel";
        public TemplateContext CreateContext() => new() { Clipboard = () => Clip };
        public Task<IReadOnlyDictionary<string, string>?> AskFieldsAsync(string t, IReadOnlyList<FieldSpec> f) { Log.Add("ask:" + string.Join(',', f.Select(x => x.Name))); return Task.FromResult<IReadOnlyDictionary<string, string>?>(Answer); }
        public Task InsertAsync(string t, int c, InsertMethod m) { Log.Add($"insert:{t}:{c}"); return Task.CompletedTask; }
        public Task InsertSnippetAsync(string n, IReadOnlyDictionary<string, string> v) { Log.Add("snippet:" + n); return Task.CompletedTask; }
        public string SnippetTemplate(string n) => "{desde_snippet}";
        public Task PasteClipAsync(int p) { Log.Add("clip:" + p); return Task.CompletedTask; }
        public Task<string?> CopySelectionAsync() { if (Selection is not null) Clip = Selection; return Task.FromResult(Selection); }
        public string? ClipboardText() => Clip;
        public Task SetClipboardAsync(string t) { Clip = t; Log.Add("copy:" + t); return Task.CompletedTask; }
        public Task OpenAsync(string t, string a) { Log.Add($"open:{t}"); return Task.CompletedTask; }
        public Task SendKeysAsync(string k) { Log.Add("keys:" + k); return Task.CompletedTask; }
        public void SaveFavorite(string t) => Log.Add("fav:" + t);
        public void Notify(string t) => Log.Add("notify:" + t);
    }
    private static AutomationStep St(string type, params (string, string)[] p) => new() { Type = type, Params = p.ToDictionary(x => x.Item1, x => x.Item2) };

    [Fact]
    public async Task RunsStepsInOrderAndAsksOnce()
    {
        var h = new FakeHost { Answer = new() { ["quien"] = "Ana" } };
        var r = await new AutomationEngine(h).RunAsync(new Automation { Name = "x", Steps = [St("insert_text", ("text", "A {quien}{cursor}!")), St("transform_selection", ("tool", "upper")), St("open_url", ("url", "a.com/?q={clipboard}&n={quien}")), St("insert_snippet", ("snippet", "S"))] },
            () => { h.Log.Add("borrar"); return Task.CompletedTask; });
        Assert.True(r.Ok, r.Message);
        Assert.Equal(["ask:quien,desde_snippet", "borrar", "insert:A Ana!:1", "insert:SEL:0", "open:https://a.com/?q=sel&n=Ana", "snippet:S"], h.Log);
    }

    [Fact]
    public async Task StopsAtTheFailingStepAndSaysWhich()
    {
        var h = new FakeHost { Selection = null };
        var r = await new AutomationEngine(h).RunAsync(new Automation { Steps = [St("notify", ("text", "a")), St("copy_selection"), St("notify", ("text", "b"))] });
        Assert.False(r.Ok); Assert.StartsWith("Paso 2:", r.Message); Assert.Equal(["notify:a"], h.Log);
    }

    [Fact]
    public async Task UrlsAreEncodedAndRestrictedToWeb()
    {
        var h = new FakeHost { Clip = "a b&c" };
        await new AutomationEngine(h).RunAsync(new Automation { Steps = [St("open_url", ("url", "https://x.com/?q={clipboard}"))] });
        Assert.Equal("open:https://x.com/?q=a%20b%26c", h.Log[0]);
        Assert.False((await new AutomationEngine(h).RunAsync(new Automation { Steps = [St("open_url", ("url", "file://C:/x.exe"))] })).Ok);
    }

    [Fact]
    public async Task CancelledFormDoesNothing()
    {
        var h = new FakeHost { Answer = null };
        var r = await new AutomationEngine(h).RunAsync(new Automation { Steps = [St("insert_text", ("text", "{a}"))] }, () => { h.Log.Add("borrar"); return Task.CompletedTask; });
        Assert.True(r.Cancelled); Assert.Equal(["ask:a"], h.Log);
    }
}
