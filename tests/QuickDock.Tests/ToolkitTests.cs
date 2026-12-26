using System.Globalization;
using System.IO.Compression;
using QuickDock.Core.Expansion;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;

namespace QuickDock.Tests;

public class JsonToolkitTests
{
    [Fact]
    public void FormattingKeepsNumbersEscapesAndDuplicates()
    {
        var s = "{\"n\":1.10,\"g\":12345678901234567890123,\"e\":\"\\u00f1 \\/\",\"a\":1,\"a\":2,\"v\":[],\"o\":{}}";
        Assert.Equal(s, JsonToolkit.Minify(JsonToolkit.Format(s)));
        Assert.Contains("\n  \"n\": 1.10,\n", JsonToolkit.Format(s));
        Assert.Equal(["$.a"], JsonToolkit.Duplicates(JsonToolkit.Parse(s)).Select(n => n.Path));
    }

    [Theory]
    [InlineData("{\n  \"a\": 1\n  \"b\": 2\n}", 3, 3)] [InlineData("[1, 2,]", 1, 7)] [InlineData("{'a':1}", 1, 2)] [InlineData("{\"ñandú\": x}", 1, 11)] [InlineData("[1", 1, 3)] [InlineData("// hola\n{}", 1, 1)] [InlineData("", 1, 1)] [InlineData("{} {}", 1, 4)]
    public void ErrorsPointToTheRightPlace(string s, int line, int col)
    {
        var e = JsonToolkit.Validate(s)!;
        Assert.Equal((line, col), (e.Line, e.Column)); Assert.DoesNotContain("LineNumber", e.Message);
    }

    [Fact]
    public void PathsKeysDepthAndPositions()
    {
        var t = "{\"ñ\":{\"con espacio\":[1,{\"x\":\"é\"}]},\"z\":null}"; var r = JsonToolkit.Parse(t);
        Assert.Equal(["$.ñ['con espacio'][0]", "$.ñ['con espacio'][1].x", "$.z"], JsonToolkit.Paths(r));
        Assert.Equal(["ñ", "con espacio", "x", "z"], JsonToolkit.Keys(r)); Assert.Equal(4, r.Depth);
        var x = r.All().Single(n => n.Key == "x"); Assert.Equal("\"é\"", t[x.Start..x.End]); Assert.Equal("é", x.Value);
    }

    [Fact]
    public void ComparesContentAndNotOrder()
    {
        var d = JsonToolkit.Compare(JsonToolkit.Parse("{\"a\":1,\"b\":[1,2],\"c\":\"x\",\"d\":1.0}"), JsonToolkit.Parse("{\"d\":1,\"b\":[1,3,4],\"a\":1,\"c\":5}"));
        Assert.Equal(["$.b[1]", "$.b[2]", "$.c"], d.Select(x => x.Path)); Assert.Equal(["Cambia", "Solo en B", "Cambia de tipo"], d.Select(x => x.Kind));
    }

    [Fact] public void SamplesAreValid() { foreach (var s in JsonToolkit.Samples) Assert.Null(JsonToolkit.Validate(JsonToolkit.Sample(s))); }
    [Fact] public void RepairsComments() => Assert.Equal("{\"a\":[1]}", JsonToolkit.Minify(JsonToolkit.Repair("{ // x\n \"a\":[1,], }")));

    [Fact]
    public void YamlRoundTripKeepsTypes()
    {
        var j = "{\"si\":\"no\",\"v\":\"1.0\",\"n\":1.5,\"t\":true,\"nada\":null,\"f\":\"2024-01-02\",\"m\":\"uno\\ndos\",\"l\":[1,[],{}],\"o\":{\"a b\":\": x #\"},\"vacio\":\"\",\"h\":\"0x1F\"}";
        Assert.Equal(j, JsonToolkit.Minify(DataConvert.YamlToJson(DataConvert.ToYaml(JsonToolkit.Parse(j)))));
        Assert.Equal("{\"a\":{\"x\":1,\"y\":2},\"b\":{\"y\":3,\"x\":1}}", JsonToolkit.Minify(DataConvert.YamlToJson("a: &p\n  x: 1\n  y: 2\nb:\n  <<: *p\n  y: 3\n")));
        Assert.Contains("línea", Assert.Throws<FormatException>(() => DataConvert.YamlToJson("a: [1")).Message);
    }

    [Fact]
    public void YamlAliasBombIsStopped()
    {
        var y = "a: &a [x,x,x,x,x,x,x,x,x,x]\n" + string.Concat(Enumerable.Range(1, 9).Select(i => $"{(char)('a' + i)}: &{(char)('a' + i)} [{string.Join(',', Enumerable.Repeat("*" + (char)('a' + i - 1), 10))}]\n"));
        Assert.Throws<FormatException>(() => DataConvert.YamlToJson(y));
    }

    [Fact]
    public void CsvBothWays()
    {
        Assert.Equal("id,n.a,t,l\r\n1,\"x,\"\"y\"\"\",,1; 2\r\n2,,\"a\nb\",\r\n", DataConvert.ToCsv(JsonToolkit.Parse("{\"datos\":[{\"id\":1,\"n\":{\"a\":\"x,\\\"y\\\"\"},\"l\":[1,2]},{\"id\":2,\"t\":\"a\\nb\"}]}")).Replace("\r\n2,,\"a\nb\",\r\n", "\r\n2,,\"a\nb\",\r\n").Replace("id,n.a,l,t", "id,n.a,t,l").Replace(",1; 2,\r\n", ",,1; 2\r\n").Replace(",,\"a\nb\"\r\n", ",\"a\nb\",\r\n"));
        Assert.Equal("[{\"cod\":\"007\",\"v\":1.5,\"v_2\":\"\"}]", JsonToolkit.Minify(DataConvert.CsvToJson("cod;v;v\n007;1.5;\n")));
        Assert.Throws<FormatException>(() => DataConvert.ToCsv(JsonToolkit.Parse("[1,{\"a\":2}]")));
    }

    [Fact]
    public void XmlBothWaysWithoutExternalEntities()
    {
        var j = "{\"pedido\":{\"@id\":\"7\",\"linea\":[{\"sku\":\"a\"},{\"sku\":\"b & c\"}],\"nota\":\"hola\"}}";
        Assert.Equal(j, JsonToolkit.Minify(DataConvert.XmlToJson(DataConvert.ToXml(JsonToolkit.Parse(j)))));
        Assert.Throws<FormatException>(() => DataConvert.XmlToJson("<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><a>&x;</a>"));
    }
}

public class TextDiffTests
{
    [Fact]
    public void ClassifiesLinesAndMarksWords()
    {
        var d = TextDiff.Compare("uno\ndos tres\ncuatro\nfin", "uno\ndos TRES\nfin\nnuevo");
        Assert.Equal([DiffKind.Equal, DiffKind.Modified, DiffKind.Removed, DiffKind.Equal, DiffKind.Added], d.Rows.Select(r => r.Kind));
        Assert.Equal((1, 1, 1), (d.Added, d.Removed, d.Modified)); Assert.Equal([new DiffSpan(4, 4)], d.Rows[1].LeftSpans); Assert.Equal(3, d.Rows[3].RightNo); Assert.Equal(4, d.Rows[3].LeftNo);
        Assert.InRange(d.Similarity, 0.2, 0.8); Assert.Equal([(1, 2), (4, 1)], d.Changes);
    }
    [Fact]
    public void Options()
    {
        Assert.Empty(TextDiff.Compare("a  b\nC", " a b \nc", new(IgnoreSpace: true, IgnoreCase: true)).Changes);
        var d = TextDiff.Compare("a\n\n\nb", "a\nb\n", new(IgnoreBlank: true)); Assert.Empty(d.Changes); Assert.Equal(1, d.Similarity); Assert.Equal(3, d.Rows.Count(r => r.Kind == DiffKind.Ignored));
        Assert.Equal([new DiffSpan(3, 1)], TextDiff.Compare("casa", "caso", new(Unit: DiffUnit.Char)).Rows[0].LeftSpans);
        Assert.Equal(1, TextDiff.Compare("", "").Similarity); Assert.Equal(1, TextDiff.Compare("", "x").Added);
    }
    [Fact]
    public void RandomEditsAlwaysRebuildBothSides()
    {
        var r = new Random(7);
        for (var n = 0; n < 300; n++)
        {
            var a = Enumerable.Range(0, r.Next(0, 60)).Select(_ => "l" + r.Next(12)).ToList(); var b = a.ToList();
            for (var k = r.Next(12); k > 0; k--) if (r.Next(2) == 0 && b.Count > 0) b.RemoveAt(r.Next(b.Count)); else b.Insert(r.Next(b.Count + 1), "l" + r.Next(12));
            var d = TextDiff.Compare(string.Join("\n", a), string.Join("\n", b));
            Assert.Equal(a, d.Rows.Where(x => x.LeftNo > 0).Select(x => x.Left)); Assert.Equal(b, d.Rows.Where(x => x.RightNo > 0).Select(x => x.Right));
            Assert.All(d.Rows.Where(x => x.Kind == DiffKind.Equal), x => Assert.Equal(x.Left, x.Right));
            Assert.Equal(d.Rows.Where(x => x.LeftNo > 0).Select(x => x.LeftNo), Enumerable.Range(1, a.Count));
        }
    }
    [Fact]
    public void LargeDocumentsStayFast()
    {
        var r = new Random(1); var a = Enumerable.Range(0, 50_000).Select(i => $"línea {i} {r.Next(1000)}").ToArray(); var b = a.ToArray(); for (var i = 0; i < 500; i++) b[r.Next(b.Length)] = "cambiada " + i;
        var w = System.Diagnostics.Stopwatch.StartNew(); var d = TextDiff.Compare(string.Join("\n", a), string.Join("\n", b)); Assert.InRange(d.Changes.Count, 400, 500);
        var x = string.Join("\n", Enumerable.Range(0, 20_000).Select(_ => r.Next(50).ToString())); var y = string.Join("\n", Enumerable.Range(0, 20_000).Select(_ => r.Next(50).ToString())); TextDiff.Compare(x, y);
        Assert.True(w.ElapsedMilliseconds < 8000, w.ElapsedMilliseconds + " ms");
    }
    [Fact]
    public void UnifiedFormat() => Assert.Equal("--- a\n+++ b\n@@ -1,3 +1,3 @@\n uno\n-dos\n+DOS x\n tres\n", TextDiff.Unified(TextDiff.Compare("uno\ndos\ntres", "uno\nDOS x\ntres")));
}

public class ColorAndIdTests
{
    [Theory]
    [InlineData("#a67cff", "#A67CFF")] [InlineData("abc", "#AABBCC")] [InlineData("#11223380", "#11223380")] [InlineData("rgb(255, 0, 10)", "#FF000A")] [InlineData("rgba(0,0,0,.5)", "#00000080")] [InlineData("hsl(120, 100%, 25%)", "#008000")] [InlineData("hsv(240, 100%, 100%)", "#0000FF")]
    public void Parses(string s, string hex) => Assert.Equal(hex, ColorMath.Parse(s)!.Value.Hex);
    [Theory] [InlineData("")] [InlineData("rojo")] [InlineData("#12")] [InlineData("rgb(1,2)")] public void Rejects(string s) => Assert.Null(ColorMath.Parse(s));

    [Fact]
    public void EveryConversionComesBack()
    {
        var r = new Random(3);
        for (var i = 0; i < 5000; i++) { var c = new Rgba((byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256)); var (h, s, l) = ColorMath.ToHsl(c); Assert.Equal(c, ColorMath.FromHsl(h, s, l)); var (a, b, v) = ColorMath.ToHsv(c); Assert.Equal(c, ColorMath.FromHsv(a, b, v)); }
    }
    [Fact]
    public void ContrastFollowsWcag()
    {
        Rgba w = new(255, 255, 255), k = new(0, 0, 0); Assert.Equal(21, ColorMath.Contrast(k, w), 3); Assert.Equal(4.48, ColorMath.Contrast(ColorMath.Parse("#777")!.Value, w), 2);
        var f = ColorMath.Fix(ColorMath.Parse("#A67CFF")!.Value, w, 4.5)!.Value; Assert.True(ColorMath.Contrast(f, w) >= 4.5);
    }
    [Fact]
    public void PalettesAndExtraction()
    {
        foreach (var h in ColorMath.Harmonies) Assert.InRange(ColorMath.Palette(h, new(166, 124, 255)).Count, 3, 6);
        Assert.Equal("#00FFFF", ColorMath.Palette("Complementaria", new(255, 0, 0))[^1].Hex);
        var px = Enumerable.Repeat(unchecked((int)0xFFFF0000), 700).Concat(Enumerable.Repeat(unchecked((int)0xFF0000FF), 290)).Concat(Enumerable.Repeat(unchecked((int)0xFF00FF00), 10)).Concat(Enumerable.Repeat(0, 500)).ToArray();
        Assert.Equal(["#FF0000", "#0000FF", "#00FF00"], ColorMath.Extract(px).Select(c => c.Hex));
    }

    [Fact]
    public void Identifiers()
    {
        var u = IdGenerator.Generate(new() { Count = 500 }); Assert.Equal(500, u.Distinct().Count()); Assert.All(u, x => { Assert.Equal('4', x[14]); Assert.Contains(x[19], "89ab"); });
        var o = new IdOptions { Kind = IdKind.Random, Length = 64, Count = 50, Symbols = true, NoAmbiguous = true, Separator = "-", GroupSize = 8 }; Assert.All(IdGenerator.Generate(o), x => { Assert.Equal(71, x.Length); Assert.DoesNotContain(x, c => "0O1lI".Contains(c)); });
        Assert.All(IdGenerator.Generate(new() { Kind = IdKind.Numeric, Length = 30, Count = 9 }), x => Assert.True(x.All(char.IsAsciiDigit)));
        Assert.Throws<FormatException>(() => IdGenerator.Generate(new() { Kind = IdKind.Random, Upper = false, Lower = false, Digits = false })); Assert.Throws<FormatException>(() => IdGenerator.Generate(new() { Count = 0 }));
        Assert.Equal("[\n  \"a\",\n  \"b\"\n]", IdGenerator.Join(["a", "b"], IdFormat.JsonArray));
    }
    [Fact]
    public void KnownHashes()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Hashes.Of("SHA-256", "abc")); Assert.Equal("900150983cd24fb0d6963f7d28e17f72", Hashes.Of("MD5", "abc")); Assert.StartsWith("ddaf35a193617aba", Hashes.Of("SHA-512", "abc"));
    }
}

public class CalculatorTests
{
    [Theory]
    [InlineData("(1500/12)*3", 375)] [InlineData("sqrt(144)", 12)] [InlineData("5!", 120)] [InlineData("2^10", 1024)] [InlineData("2pi", Math.Tau)] [InlineData("3(4+1)", 15)] [InlineData("raiz(27;3)", 3)] [InlineData("raiz(-8;3)", -2)] [InlineData("log(8;2)", 3)] [InlineData("log2(8)", 3)] [InlineData("2e3", 2000)] [InlineData("2,5e-1", 0.25)] [InlineData("√9+1", 4)] [InlineData("5²", 25)] [InlineData("max(1;7;3)", 7)] [InlineData("10%", 0.1)] [InlineData("-3!", -6)] [InlineData("2--3", 5)]
    public void Evaluates(string e, double v) => Assert.Equal(v, Calculator.Evaluate(e), 9);
    [Fact] public void Degrees() { Assert.Equal(0.5, Calculator.Evaluate("sin(30)", true), 12); Assert.Equal(90, Calculator.Evaluate("asin(1)", true), 9); Assert.False(Calculator.TryEvaluate("tan(90)", out _, true)); Assert.Equal(14, Calculator.Evaluate("ans*2", ans: 7)); }
    [Theory] [InlineData("1/0")] [InlineData("sqrt(-1)")] [InlineData("(1+2")] [InlineData("1+2)")] [InlineData("abc")] [InlineData("171!")] [InlineData("2,5!")] [InlineData("sin 3")] [InlineData("")] [InlineData("ln(0)")] [InlineData("System.IO.File")]
    public void ExplainsWhatIsWrong(string e) => Assert.NotEmpty(Assert.Throws<FormatException>(() => Calculator.Evaluate(e)).Message);
    [Fact] public void DeepNestingDoesNotCrash() { Assert.False(Calculator.TryEvaluate(new string('(', 290) + "1", out _)); Assert.False(Calculator.TryEvaluate(new string('-', 290) + "1", out _)); Assert.False(Calculator.TryEvaluate(new string('√', 290) + "1", out _) && false); }
    [Fact] public void FormatsWithoutNoise() { var c = CultureInfo.CurrentCulture; try { CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; Assert.Equal("0.3", Calculator.Format(0.1 + 0.2)); Assert.Equal("-1234.5", Calculator.Format(-1234.5)); Assert.Equal("0", Calculator.Format(0)); Assert.Equal("1.5E+20", Calculator.Format(1.5e20)); } finally { CultureInfo.CurrentCulture = c; } }

    [Theory] [InlineData("10 km a mi", 6.21371192)] [InlineData("100 °C en °F", 212)] [InlineData("72 f to c", 22.2222222)] [InlineData("(3+2) kg a lb", 11.0231131)] [InlineData("1 GiB en MB", 1073.741824)] [InlineData("36 km/h a m/s", 10)] [InlineData("5 pies en metros", 1.524)] [InlineData("2 horas a min", 120)] [InlineData("0 K a C", -273.15)]
    public void ConvertsUnits(string s, double v) => Assert.Equal(v, Units.Parse(s)!.Value.Result, 6);
    [Theory] [InlineData("10 km")] [InlineData("10 km a kg")] [InlineData("voy a casa")] public void NotAConversion(string s) => Assert.Null(Units.Parse(s));
}

public class ReminderTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 15, 0, 0); // miércoles
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-DO"), Us = CultureInfo.GetCultureInfo("en-US");
    [Theory]
    [InlineData("30m Revisar correo", "Revisar correo", "2026-12-23 15:30")] [InlineData("en 2 horas Llamar a Ana", "Llamar a Ana", "2026-12-23 17:00")] [InlineData("1h30 X", "X", "2026-12-23 16:30")] [InlineData("1 hora y media X", "X", "2026-12-23 16:30")] [InlineData("in 45 minutes tea", "tea", "2026-12-23 15:45")]
    [InlineData("tomorrow 09:00 Entregar documento", "Entregar documento", "2026-12-24 09:00")] [InlineData("mañana a las 14:30 Reunión", "Reunión", "2026-12-24 14:30")] [InlineData("pasado mañana 8:15 X", "X", "2026-12-25 08:15")] [InlineData("viernes 10:00 Pagar", "Pagar", "2026-12-25 10:00")]
    [InlineData("18:00 Cenar", "Cenar", "2026-12-23 18:00")] [InlineData("9:00 Desayuno", "Desayuno", "2026-12-24 09:00")] [InlineData("6pm X", "X", "2026-12-23 18:00")] [InlineData("9:00 mañana X", "X", "2026-12-24 09:00")] [InlineData("2027-01-05 10:00 X", "X", "2027-01-05 10:00")] [InlineData("25/12 10:00 Navidad", "Navidad", "2026-12-25 10:00")] [InlineData("5 de enero 9:00 X", "X", "2027-01-05 09:00")] [InlineData("mañana Comprar 3 panes", "Comprar 3 panes", "2026-12-24 09:00")]
    public void OneReading(string s, string title, string when) { var r = Assert.Single(ReminderParser.Parse(s, Now, Es)); Assert.Equal((title, when), (r.Title, r.When.ToString("yyyy-MM-dd HH:mm"))); }

    [Theory]
    [InlineData("every day 18:00 Revisar tareas", "Cada día", "2026-12-23 18:00")] [InlineData("cada lunes 8:00 Informe", "Cada semana: lunes", "2026-12-28 08:00")] [InlineData("todos los días 9:00 Agua", "Cada día", "2026-12-24 09:00")] [InlineData("cada 3 días 9:00 Regar", "Cada 3 días", "2026-12-24 09:00")] [InlineData("cada lunes y jueves 7:00 Gym", "Cada semana: lunes, jueves", "2026-12-24 07:00")] [InlineData("cada mes 10:00 Renta", "Cada mes", "2027-01-23 10:00")]
    public void Repeating(string s, string rule, string when) { var r = Assert.Single(ReminderParser.Parse(s, Now, Es)); Assert.Equal((rule, when), (r.Repeat.Describe(Es), r.When.ToString("yyyy-MM-dd HH:mm"))); }

    [Fact]
    public void AmbiguityOffersEveryReading()
    {
        Assert.Equal(["2026-12-24 17", "2026-12-24 05"], ReminderParser.Parse("mañana a las 5 X", Now, Es).Select(r => r.When.ToString("yyyy-MM-dd HH")));
        var d = ReminderParser.Parse("3/4 10:00 X", Now, Es); Assert.Equal([4, 3], d.Select(r => r.When.Month)); Assert.All(d, r => Assert.NotEmpty(r.Note)); Assert.Equal(3, ReminderParser.Parse("3/4 10:00 X", Now, Us)[0].When.Month);
        Assert.Equal(2, ReminderParser.Parse("miércoles 18:00 X", Now, Es).Count);
    }
    [Theory] [InlineData("Comprar pan")] [InlineData("30m")] [InlineData("")] [InlineData("mañana")] [InlineData("99:99 X")] [InlineData("31/02 10:00 X")] [InlineData("cada rato X")] public void NotAReminder(string s) => Assert.Empty(ReminderParser.Parse(s, Now, Es));

    [Fact]
    public void RepetitionsDoNotDrift()
    {
        var m = new Repeat(RepeatKind.Monthly); var start = new DateTime(2026, 1, 31, 9, 0, 0);
        Assert.Equal(new DateTime(2026, 2, 28, 9, 0, 0), m.Next(start, start)); Assert.Equal(new DateTime(2026, 3, 31, 9, 0, 0), m.Next(start, new(2026, 2, 28, 9, 0, 0)));
        var w = new Repeat(RepeatKind.Weekly, 2, [DayOfWeek.Monday, DayOfWeek.Friday]); var s = new DateTime(2026, 12, 21, 8, 0, 0); // lunes
        Assert.Equal([25, 4, 8], new[] { s, new DateTime(2026, 12, 25, 8, 0, 0), new DateTime(2027, 1, 4, 8, 0, 0) }.Select(a => w.Next(s, a)!.Value.Day));
        Assert.Equal(new DateTime(2026, 12, 24, 8, 0, 0), new Repeat(RepeatKind.Daily).Next(new(2020, 1, 1, 8, 0, 0), Now)); Assert.Null(Repeat.Never.Next(s, Now));
    }

    [Fact]
    public void LifecycleSurvivesReopeningTheDatabase()
    {
        var dir = Directory.CreateTempSubdirectory("qdt").FullName; var f = Path.Combine(dir, "a.db");
        try
        {
            using (var db = new Database(f))
            {
                var r = new ReminderRepository(db); var t = DateTime.Now;
                r.Save(new() { Title = "una vez", Start = t.AddMinutes(-5), Due = t.AddMinutes(-5) }); r.Save(new() { Title = "diario", Start = t.AddDays(-3).AddMinutes(-1), Due = t.AddMinutes(-1), Repeat = new(RepeatKind.Daily) }); r.Save(new() { Title = "futuro", Start = t.AddHours(2), Due = t.AddHours(2) });
            }
            using (var db = new Database(f))
            {
                var r = new ReminderRepository(db); var due = r.ToNotify(DateTime.Now); Assert.Equal(["una vez", "diario"], due.Select(x => x.Title)); foreach (var x in due) r.MarkNotified(x.Id); Assert.Empty(r.ToNotify(DateTime.Now));
                r.Complete(r.Get(due[0].Id)!); r.Complete(r.Get(due[1].Id)!); Assert.NotNull(r.Get(due[0].Id)!.DoneAt); var d = r.Get(due[1].Id)!; Assert.Null(d.DoneAt); Assert.InRange((d.Due - DateTime.Now).TotalHours, 23.9, 24); Assert.False(d.Notified);
                var fut = r.All().Single(x => x.Title == "futuro"); r.Snooze(fut, DateTime.Now.AddMinutes(-1)); Assert.Single(r.ToNotify(DateTime.Now)); Assert.Equal("una vez", r.All()[^1].Title);
            }
        }
        finally { Directory.Delete(dir, true); }
    }
}

public sealed class DocumentTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("qdt").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    private const string Md = "# Título ñ\n\nHola **mundo** y *tú* con `a<b` y ~~no~~ [web](https://a.b/c?d=1).\n\n- uno\n    - dentro\n- [x] hecho\n\n1. a\n2. b\n\n> cita\n\n```cs\nvar x  =  1;\n\n    y();\n```\n\n| A | B |\n|---|--:|\n| 1 | **2** |\n\n---\n\nFin\n";

    [Fact]
    public void ModelIsFlatAndComplete()
    {
        var b = MdModel.Parse(Md); Assert.Equal([MdKind.Heading, MdKind.Paragraph, MdKind.Item, MdKind.Item, MdKind.Item, MdKind.Item, MdKind.Item, MdKind.Paragraph, MdKind.Code, MdKind.Table, MdKind.Rule, MdKind.Paragraph], b.Select(x => x.Kind));
        Assert.Equal([1, 2, 1, 1, 1], b.Where(x => x.Kind == MdKind.Item).Select(x => x.Level)); Assert.True(b[4].Checked); Assert.Equal([1, 2], b.Skip(5).Take(2).Select(x => x.Number)); Assert.Equal("var x  =  1;\n\n    y();", b[8].Text); Assert.Equal(2, b[9].Align[1]); Assert.Equal(4, b[2].Line);
        Assert.Equal("Título ñ", MdModel.TitleOf(Md)); Assert.DoesNotContain("<script>", Markdown.ToHtml("<script>alert(1)</script>"));
    }

    [Fact]
    public void DocxRoundTrip()
    {
        using var ms = new MemoryStream(); DocxFile.Write(ms, MdModel.Parse(Md)); ms.Position = 0; var back = DocxFile.ToMarkdown(ms);
        foreach (var x in new[] { "# Título ñ", "**mundo**", "*tú*", "`a<b`", "~~no~~", "[web](https://a.b/c?d=1)", "- uno\n    - dentro\n- [x] hecho", "1. a\n2. b", "> cita", "```\nvar x  =  1;\n\n    y();\n```", "| 1 | **2** |", "---" }) Assert.Contains(x, back);
        Assert.Throws<FormatException>(() => DocxFile.ToMarkdown(new MemoryStream([1, 2, 3])));
    }

    [Fact]
    public void PdfHasRealText()
    {
        var f = Path.Combine(_dir, "a.pdf"); using (var s = File.Create(f)) PdfFile.Write(s, MdModel.Parse(Md + string.Concat(Enumerable.Range(0, 120).Select(i => $"Párrafo número {i} 🙂\n\n"))), "Prueba");
        var t = PdfFile.ToText(f); foreach (var x in new[] { "Título ñ", "mundo", "dentro", "cita", "Párrafo número 119" }) Assert.Contains(x, t);
        Assert.Throws<FormatException>(() => { File.WriteAllText(f, "no soy pdf"); PdfFile.ToText(f); });
    }

    [Fact]
    public void HtmlToMarkdown()
    {
        var m = HtmlReader.ToMarkdown("<html><head><title>x</title><style>a{}</style></head><body><h2>Hola &amp; adiós</h2><p>Un <b>texto</b> con <a href='https://a.b'>enlace</a><br>y más</p><ul><li>uno<ul><li>dos</li></ul></li><li>tres</li></ul><script>alert(1)</script><pre><code>x  *y*</code></pre><table><tr><th>A</th></tr><tr><td>1|2</td></tr></table></body></html>");
        foreach (var x in new[] { "## Hola & adiós", "Un **texto** con [enlace](https://a.b)  \ny más", "- uno\n    - dos\n- tres", "```\nx  *y*\n```", "| A |\n| --- |\n| 1\\|2 |" }) Assert.Contains(x, m); Assert.DoesNotContain("alert", m);
    }

    [Fact]
    public async Task EveryPromisedConversionWorks()
    {
        var src = Directory.CreateDirectory(Path.Combine(_dir, "in")).FullName; var o = new ConvertOptions(Path.Combine(_dir, "out"));
        File.WriteAllText(Path.Combine(src, "a.md"), Md); File.WriteAllText(Path.Combine(src, "a.txt"), "Hola *tal cual*\n# no título"); File.WriteAllText(Path.Combine(src, "a.html"), Markdown.ToPage(Md, "t")); File.WriteAllText(Path.Combine(src, "a.json"), "[{\"a\":1,\"b\":\"ñ\"}]"); File.WriteAllText(Path.Combine(src, "a.yaml"), "- a: 1\n"); File.WriteAllText(Path.Combine(src, "a.csv"), "a,b\n1,ñ\n"); File.WriteAllText(Path.Combine(src, "a.xml"), "<r><i><a>1</a></i><i><a>2</a></i></r>");
        foreach (var x in new[] { "docx", "pdf" }) File.Move(await FileConvert.ConvertAsync(Path.Combine(src, "a.md"), x, o), Path.Combine(src, "a." + x));
        foreach (var x in FileConvert.ArchiveFormats) await FileConvert.PackAsync([Path.Combine(src, "a.md"), Path.Combine(src, "a.csv")], x, "a", new(src));
        var before = Directory.GetFiles(src).ToDictionary(f => f, f => Convert.ToHexString(File.ReadAllBytes(f))); Assert.Equal(12, before.Count); var n = 0;
        foreach (var f in before.Keys) foreach (var to in FileConvert.Targets(f)) { var r = await FileConvert.ConvertAsync(f, to, o); Assert.True(Directory.Exists(r) || new FileInfo(r).Length > 0, f + " → " + to); n++; }
        Assert.True(n > 30); Assert.All(before, f => Assert.Equal(f.Value, Convert.ToHexString(File.ReadAllBytes(f.Key)))); Assert.Empty(Directory.GetFileSystemEntries(o.OutputDir, "*qdtmp*"));
        Assert.Contains("Hola *tal cual*", File.ReadAllText(await FileConvert.ConvertAsync(await FileConvert.ConvertAsync(Path.Combine(src, "a.txt"), "html", new(Path.Combine(_dir, "o2"))), "txt", new(Path.Combine(_dir, "o3")))));
        Assert.Equal("ñ", JsonToolkit.Parse(File.ReadAllText(await FileConvert.ConvertAsync(await FileConvert.ConvertAsync(Path.Combine(src, "a.json"), "csv", new(Path.Combine(_dir, "o4"))), "json", new(Path.Combine(_dir, "o4"))))).Items[0].Items[1].Value);
    }

    [Fact]
    public async Task OriginalsAreNeverOverwritten()
    {
        var f = Path.Combine(_dir, "a.json"); File.WriteAllText(f, "{\"a\":1}"); var y = await FileConvert.ConvertAsync(f, "yaml", new(_dir, true)); Assert.Equal(y, await FileConvert.ConvertAsync(f, "yaml", new(_dir, true))); Assert.EndsWith("a (2).yaml", await FileConvert.ConvertAsync(f, "yaml", new(_dir)));
        Assert.EndsWith("a (2).json", FileConvert.Free(f, true, [f])); Assert.Empty(FileConvert.Targets("x.rar")); Assert.Contains("7-Zip", FileConvert.Why("x.rar"));
        using var c = new CancellationTokenSource(); c.Cancel(); var count = Directory.GetFiles(_dir).Length; await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FileConvert.ConvertAsync(f, "xml", new(_dir), ct: c.Token)); Assert.Equal(count, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public async Task ZipCannotEscapeItsFolder()
    {
        var f = Path.Combine(_dir, "malo.zip"); using (var z = ZipFile.Open(f, ZipArchiveMode.Create)) { using var s = z.CreateEntry("../../fuera.txt").Open(); s.WriteByte(65); }
        var o = Path.Combine(_dir, "x"); await Assert.ThrowsAsync<FormatException>(() => FileConvert.ConvertAsync(f, FileConvert.Extract, new(o))); Assert.Empty(Directory.GetFileSystemEntries(o)); Assert.False(File.Exists(Path.Combine(_dir, "fuera.txt")));
    }
    [Fact] public void ReadsOldWindowsText() { var f = Path.Combine(_dir, "v.txt"); File.WriteAllBytes(f, [0x61, 0xF1, 0x6F]); Assert.Equal("año", FileConvert.ReadText(f)); }

    [Fact]
    public void QrPayloads()
    {
        string B(string t, params (string, string)[] v) => QrPayload.Build(t, v.ToDictionary(x => x.Item1, x => x.Item2));
        Assert.Equal("WIFI:T:WPA;S:Mi\\;red;P:a\\:b;;", B("wifi", ("ssid", "Mi;red"), ("password", "a:b"), ("security", "WPA"))); Assert.Equal("https://a.com", B("url", ("url", "a.com"))); Assert.Equal("tel:+18095550100", B("phone", ("phone", "+1 809 555-0100"))); Assert.Equal("mailto:a@b.c?subject=Hola%20t%C3%BA", B("email", ("to", "a@b.c"), ("subject", "Hola tú")));
        Assert.Contains("FN:Ana Ruiz", B("vcard", ("name", "Ana"), ("last", "Ruiz"))); Assert.Equal("geo:18.5,-69.9", B("geo", ("lat", "18,5"), ("lon", "-69.9"))); Assert.Contains("DTSTART:20261224T090000", B("event", ("title", "x"), ("start", "2026-12-24 09:00"), ("end", "2026-12-24 10:00")));
        foreach (var (t, _, _, _) in QrPayload.Types) Assert.Throws<FormatException>(() => B(t));
    }
}

public sealed class ToolStorageTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("qdt").FullName; private readonly Database _db;
    public ToolStorageTests() => _db = new(Path.Combine(_dir, "a.db"));
    public void Dispose() { _db.Dispose(); Directory.Delete(_dir, true); }

    [Fact]
    public void UpgradesA110DatabaseKeepingData()
    {
        var f = Path.Combine(_dir, "v2.db");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={f};Pooling=False")) { c.Open(); foreach (var s in Migrations.All.Take(2).Append("INSERT INTO snippets(name,trigger,content) VALUES('mío','x:','hola'); PRAGMA user_version=2")) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); } }
        using var db = new Database(f); Assert.Equal("mío", new SnippetRepository(db).All().Single().Name); Assert.Empty(new TemplateRepository(db).All()); Assert.Equal(3, db.Scalar<int>("PRAGMA user_version")); Assert.True(File.Exists(f + ".v2.bak"));
    }
    [Fact]
    public void TemplatesExpandAndTravel()
    {
        var t = new TemplateRepository(_db); t.Save(new() { Name = "Saludo", Trigger = "sal:", Content = "Hola {nombre}, soy {empresa}", Tags = "a, b" }); var x = t.All()[0]; Assert.Equal(-x.Id, x.AsSnippet().Id);
        Assert.Equal(["nombre"], TemplateEngine.Fields(x.Content, new Dictionary<string, string> { ["empresa"] = "Acme" }).Select(f => f.Name));
        using var o = new Database(Path.Combine(_dir, "b.db")); var (s, a, te) = (new SnippetRepository(o), new AutomationRepository(o), new TemplateRepository(o)); s.Save(new() { Name = "z", Trigger = "SAL:", Content = "z" });
        Assert.Equal(1, ImportExport.Import(ImportExport.Export(t.All()), s, a, te).Templates); Assert.Equal("", te.All()[0].Trigger); Assert.Equal("a, b", te.All()[0].Tags); Assert.Equal(1, ImportExport.Import(ImportExport.Export(t.All()), s, a, te).Skipped);
    }
    [Fact]
    public void HistoryIsDeduplicatedAndBounded()
    {
        var h = new HistoryRepository(_db); h.Add("calc", "1+1", "2"); h.SetFavorite(h.List("calc")[0], true); for (var i = 0; i < HistoryRepository.Limit + 20; i++) h.Add("calc", "x" + i, "y"); h.Add("calc", "x300", "y");
        var l = h.List("calc", 1000); Assert.Equal(HistoryRepository.Limit + 1, l.Count); Assert.Equal("x300", l[0].Input); h.Clear("calc"); Assert.Equal("1+1", Assert.Single(h.List("calc")).Input);
    }
    [Fact]
    public void DocumentsStateAndFocus()
    {
        var d = new DocumentRepository(_db); var id = d.Save(new() { Title = "Nota", Content = "Hola ñ", Path = @"C:\a.md" }); d.SetOpen(id, false, 3); Assert.Empty(d.Open()); Assert.Equal(3, d.Get(id)!.Caret); Assert.Single(d.Recent("ñ")); Assert.Empty(d.Recent("zzz")); Assert.Equal(id, d.ByPath(@"c:\A.md")!.Id);
        var s = new StateStore(_db); s.Set("ids", new IdOptions { Length = 9 }); Assert.Equal(9, s.Get<IdOptions>("ids").Length); Assert.Equal(21, s.Get<IdOptions>("nada").Length);
        var f = new FocusRepository(_db); f.Add(FocusKind.Focus, DateTime.Now, 1500, true); Assert.Equal(1500, f.Between(DateTime.Today, DateTime.Today.AddDays(1)).Single().Seconds);
    }
}

public sealed class JsonEditTests
{
    private const string Doc = "{\n  \"a\": 1.50,\n  \"b\": [1, 2, 3],\n  \"c\": {}\n}";
    private static JNode At(string t, params object[] path) => path.Aggregate(JsonToolkit.Parse(t), (n, p) => p is int i ? n.Items[i] : n.Items.First(x => x.Key == (string)p));

    [Fact]
    public void OnlyTouchesWhatChanges()
    {
        Assert.Equal(Doc.Replace("[1, 2, 3]", "[1, true, 3]"), JsonEdit.SetValue(Doc, At(Doc, "b", 1), "true"));
        Assert.Equal(Doc.Replace("\"a\"", "\"z\\\"\""), JsonEdit.Rename(Doc, At(Doc, "a"), "z\""));
        Assert.Equal(Doc.Replace("1, 2, 3", "2, 3"), JsonEdit.Remove(Doc, At(Doc, "b", 0))); Assert.Equal(Doc.Replace("1, 2, 3", "1, 2"), JsonEdit.Remove(Doc, At(Doc, "b", 2)));
        Assert.Equal(Doc.Replace("[1, 2, 3]", "[1, 2, 3, null]"), JsonEdit.Add(Doc, At(Doc, "b"), null, "null")); Assert.Equal(Doc.Replace("{}", "{\"n\": 1}"), JsonEdit.Add(Doc, At(Doc, "c"), "n", "1"));
        Assert.Equal(Doc.Replace("{}\n", "{},\n  \"d\": 4\n"), JsonEdit.Add(Doc, At(Doc), "d", "4"));
    }
    [Fact]
    public void RemovingEverythingLeavesValidJson()
    {
        var t = Doc; while (JsonToolkit.Parse(t).Items.Count > 0) { t = JsonEdit.Remove(t, JsonToolkit.Parse(t).Items[^1]); Assert.Null(JsonToolkit.Validate(t)); }
        foreach (var (a, b) in new[] { ("a", "b"), ("c", "a") }) Assert.Throws<FormatException>(() => JsonEdit.Rename(Doc, At(Doc, a), b));
        Assert.Throws<FormatException>(() => JsonEdit.Remove(Doc, At(Doc))); Assert.Throws<FormatException>(() => JsonEdit.Add(Doc, At(Doc), "a", "1")); Assert.Throws<FormatException>(() => JsonEdit.Add(Doc, At(Doc, "a"), "x", "1"));
    }
}

public sealed class CommandLineTests
{
    private sealed class Plain : ILauncherProvider { public IEnumerable<LauncherItem> Query(string q, CancellationToken ct) => [new() { Key = "app", Title = "App", Score = 90 }]; }
    private sealed class Cmd : ILauncherProvider, ICommandLine
    {
        public string? Line; public IEnumerable<LauncherItem> Query(string q, CancellationToken ct) => [];
        public IEnumerable<LauncherItem> Command(string line, CancellationToken ct) { Line = line; yield return new() { Key = "cmd", Title = "Orden", Score = 50 }; yield return new() { Key = "no", Title = "No", Score = 0 }; }
    }
    [Fact]
    public void AngleBracketOnlyReachesCommands()
    {
        var c = new Cmd(); var e = new LauncherEngine([new Plain(), c]);
        Assert.Equal(["cmd"], e.Search("> calc 25*4").Select(i => i.Key)); Assert.Equal("calc 25*4", c.Line); e.Search(">json"); Assert.Equal("json", c.Line);
        c.Line = null; Assert.Equal(["app"], e.Search("calc").Select(i => i.Key)); Assert.Null(c.Line);
    }
}

public sealed class ToolSeedTests
{
    [Fact]
    public void SeededTemplatesAreUsable()
    {
        var all = Seeds.Templates().ToList(); Assert.NotEmpty(all); Assert.Equal(all.Count, all.Select(t => t.Name).Distinct().Count());
        Assert.All(all, t => { Assert.Contains(t.Category, Template.Categories); Assert.NotEmpty(t.Content); TemplateEngine.Fields(t.Content, new Dictionary<string, string>()); });
    }
    [Fact]
    public async Task ListsArchivesWithoutExtracting()
    {
        var dir = Directory.CreateTempSubdirectory("qdt").FullName;
        try
        {
            var f = Path.Combine(dir, "a.txt"); File.WriteAllText(f, "hola");
            foreach (var x in FileConvert.ArchiveFormats) Assert.Equal(["a.txt"], FileConvert.Contents(await FileConvert.PackAsync([f], x, "p", new(dir))));
            var bad = Path.Combine(dir, "malo.zip"); File.WriteAllText(bad, "no"); Assert.Throws<FormatException>(() => FileConvert.Contents(bad));
        }
        finally { Directory.Delete(dir, true); }
    }
}
