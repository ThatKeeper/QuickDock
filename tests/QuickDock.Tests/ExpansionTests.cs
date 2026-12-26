using System.Globalization;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.Tests;

public class ExpansionTests
{
    private static readonly TemplateContext Ctx = new()
    {
        Now = new DateTime(2026, 3, 5, 9, 7, 3), Clipboard = () => "Ana", App = "notepad", UserName = "yo",
        Culture = CultureInfo.GetCultureInfo("es-ES"), Profile = new Dictionary<string, string> { ["firma"] = "F." },
    };
    private static string R(string t, Dictionary<string, string>? v = null) => TemplateEngine.Render(t, Ctx, v).Text;

    [Theory]
    [InlineData("{date}", "05/03/2026")]
    [InlineData("{date:DD/MM/YYYY}", "05/03/2026")]
    [InlineData("{date:D [de] MMMM [de] YYYY}", "5 de marzo de 2026")]
    [InlineData("{date+30:DD/MM}", "04/04")]
    [InlineData("{date-5:YYYY-MM-DD}", "2026-02-28")]
    [InlineData("{time:HH:mm}", "09:07")]
    [InlineData("{time:h:mm a}", "9:07 am")]
    [InlineData("{day} {month} {year} {weekday}", "5 marzo 2026 jueves")]
    [InlineData("Buenos días, {clipboard}", "Buenos días, Ana")]
    [InlineData("a{newline}b", "a\nb")]
    [InlineData("{username}@{app}", "yo@notepad")]
    [InlineData("{firma}", "F.")]
    [InlineData("{{date}}", "{date}")]
    [InlineData("if (x) { return; }", "if (x) { return; }")]
    [InlineData("{\"a\": 1}", "{\"a\": 1}")]
    [InlineData("{tono=cordial|formal}", "cordial")]
    [InlineData("[{extra?}]", "[]")]
    [InlineData("{falta}", "{falta}")]
    public void Resolves(string template, string expected) => Assert.Equal(expected, R(template));

    [Fact]
    public void RandomStaysInRange()
    {
        for (var i = 0; i < 200; i++) Assert.InRange(int.Parse(R("{random:3-5}")), 3, 5);
        Assert.Contains(R("{random:a|b}"), new[] { "a", "b" });
        Assert.True(Guid.TryParse(R("{uuid}"), out _));
    }

    [Fact]
    public void CursorCountsGraphemesAfterIt()
    {
        var r = TemplateEngine.Render("Hola {cursor}\r\n¡Adiós 👋🏽!", Ctx);
        Assert.Equal("Hola \r\n¡Adiós 👋🏽!", r.Text);
        Assert.Equal(10, r.CursorBack);
    }

    [Fact]
    public void FieldsAreDetectedOnceWithTheirRules()
    {
        var f = TemplateEngine.Fields("Hola {nombre}, {asunto?} {tono=cordial|formal} {nombre} {date} {firma} {mi_correo}", Ctx.Profile);
        Assert.Equal(["nombre", "asunto", "tono", "mi_correo"], f.Select(x => x.Name));
        Assert.True(f[0].Required); Assert.False(f[1].Required);
        Assert.Equal(["cordial", "formal"], f[2].Choices);
        Assert.True(f[3].IsProfile); // el perfil vacío se pregunta, no se inventa
    }

    [Fact]
    public void FieldValuesAreNotParsedAgain() =>
        Assert.Equal("Hola {date}", R("Hola {nombre}", new() { ["nombre"] = "{date}" }));

    [Fact]
    public void SeedTemplatesRenderWithoutLeftovers()
    {
        foreach (var s in Seeds.Snippets().Concat(Seeds.DeveloperSnippets()))
        {
            var values = TemplateEngine.Fields(s.Content, new Dictionary<string, string>()).ToDictionary(f => f.Name, f => f.Default.Length > 0 ? f.Default : "X");
            var text = R(s.Content, values);
            Assert.DoesNotContain("{cursor}", text); Assert.DoesNotContain("{{", text); Assert.DoesNotContain("}}", text);
        }
    }

    private static TriggerRule Rule(string t, Activation a = Activation.Immediate, Action<TriggerOptions>? cfg = null)
    {
        var o = new TriggerOptions { Activation = a }; cfg?.Invoke(o);
        return new TriggerRule(t, o, new object());
    }
    private static TriggerMatch? Type(TriggerMatcher m, string s, string app = "notepad")
    {
        TriggerMatch? last = null;
        foreach (var c in s) last = m.Push(c, app);
        return last;
    }
    private static TriggerMatcher With(params TriggerRule[] r) { var m = new TriggerMatcher(); m.SetRules(r); return m; }

    [Fact] public void ImmediateFires() => Assert.Equal("Mail:", Type(With(Rule("mail:")), "x Mail:")!.Typed);
    [Fact] public void NotInsideAnotherWord() => Assert.Null(Type(With(Rule("mail:")), "gmail:"));
    [Fact] public void InsideWordWhenAllowed() => Assert.NotNull(Type(With(Rule("mail:", cfg: o => o.WholeWord = false)), "gmail:"));
    [Fact] public void CaseSensitive() => Assert.Null(Type(With(Rule("mail:", cfg: o => o.CaseSensitive = true)), "Mail:"));
    [Fact] public void LongestWins() => Assert.Equal("mi mail:".Split(' ')[1], Type(With(Rule(":"), Rule("mail:")), "mail:")!.Rule.Trigger);

    [Theory]
    [InlineData(Activation.Space, ' ')]
    [InlineData(Activation.Enter, '\r')]
    [InlineData(Activation.Tab, '\t')]
    public void DelimiterFires(Activation a, char key)
    {
        var m = With(Rule("br", a));
        Assert.Null(Type(m, "br"));
        Assert.Equal(key, m.Push(key, "x")!.Delimiter);
    }

    [Fact]
    public void AppRules()
    {
        Assert.Null(Type(With(Rule("a:", cfg: o => o.OnlyApps = ["Code.exe"])), "a:"));
        Assert.NotNull(Type(With(Rule("a:", cfg: o => o.OnlyApps = ["code"])), "a:", "Code"));
        Assert.Null(Type(With(Rule("a:", cfg: o => o.ExceptApps = ["notepad"])), "a:"));
    }

    [Fact]
    public void BackspaceAndResetEditTheBuffer()
    {
        var m = With(Rule("mail:"));
        Type(m, "maik"); m.Backspace();
        Assert.NotNull(Type(m, "l:"));
        Type(m, "mai"); m.Reset();
        Assert.Null(Type(m, "l:"));
    }

    [Fact]
    public void BufferSurvivesLongTyping() => Assert.NotNull(Type(With(Rule("mail:")), new string('x', 500) + " mail:"));

    [Fact]
    public void Conflicts()
    {
        Assert.True(ConflictDetector.Check(Rule("mail:"), [Rule("MAIL:")]).Single().Blocking);
        Assert.True(ConflictDetector.Check(Rule("br"), [Rule("br:")]).Any(c => c.Blocking));
        Assert.True(ConflictDetector.Check(Rule("br:"), [Rule("br")]).Any(c => c.Blocking));
        Assert.Empty(ConflictDetector.Check(Rule("mail:"), [Rule("gmail:"), Rule("tel:")]));
        Assert.Empty(ConflictDetector.Check(Rule("a1:", cfg: o => o.OnlyApps = ["code"]), [Rule("a1:", cfg: o => o.OnlyApps = ["word"])]));
        Assert.False(ConflictDetector.Check(Rule("hola"), []).Single().Blocking);
    }

    [Fact]
    public void SeedTriggersDoNotCollide()
    {
        var rules = Seeds.Snippets().Concat(Seeds.DeveloperSnippets()).Select(s => new TriggerRule(s.Trigger, s.Options, s))
            .Concat(Seeds.Automations().Where(a => a.Trigger != "").Select(a => new TriggerRule(a.Trigger, a.Options, a))).ToList();
        foreach (var r in rules) Assert.Empty(ConflictDetector.Check(r, rules));
    }
}
