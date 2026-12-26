using System.Globalization;
using QuickDock.App.Controls;
using QuickDock.App.Tools;
using QuickDock.Core.Launcher;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;

namespace QuickDock.App.Services;

/// <summary>Las herramientas en el lanzador: por su nombre, o con «>» y sus argumentos.</summary>
public sealed class ToolboxProvider(Hub hub) : ILauncherProvider, ICommandLine
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct) => q.Length == 1 ? [] : Listed(q);

    private IEnumerable<LauncherItem> Listed(string q)
    {
        foreach (var t in Toolbox.All) yield return Module(t, Score(q, t.Name, t.Words + " " + string.Join(' ', t.Command)) + (q.Length > 0 ? 2 : 0));
        foreach (var a in Toolbox.Actions) yield return Action(a, Score(q, a.Name, a.Words) * 0.97);
    }
    private static double Score(string q, string name, string words) => Math.Max(Fuzzy.Score(q, name), q.Length == 0 ? 0 : words.Split(' ').Max(w => Fuzzy.Score(q, w) * 0.93));
    private LauncherItem Module(ToolDef t, double score) => new() { Key = "module:" + t.Id, Title = t.Name, Subtitle = t.Help, Glyph = t.Glyph, Kind = "Herramienta", Score = score > 2 ? score : 0, Run = () => hub.OpenTool(t.Id) };
    private LauncherItem Action(ToolAction a, double score) => new() { Key = "action:" + a.Id, Title = a.Name, Subtitle = a.Help, Glyph = a.Glyph, Kind = Toolbox.Get(a.Tool).Name, Score = score, Run = () => a.Run(hub) };

    public IEnumerable<LauncherItem> Command(string line, CancellationToken ct)
    {
        var split = line.IndexOf(' '); var word = split < 0 ? line : line[..split]; var rest = split < 0 ? "" : line[(split + 1)..].Trim();
        if (line.StartsWith('=')) (word, rest) = ("calc", line[1..].Trim());
        var tool = Toolbox.All.FirstOrDefault(t => t.Command.Contains(word, StringComparer.OrdinalIgnoreCase));
        if (tool is null)
        {
            if (line.Length == 0) { var n = 0; foreach (var t in Toolbox.All) yield return Hint(t, 80 - n++); yield break; }
            foreach (var i in Listed(line)) if (i.Score > 4) yield return i;
            yield break;
        }
        var special = tool.Id switch { "calc" => Calc(rest), "remind" => Remind(rest), "uuid" => Ids(rest), "color" => Colors(rest), "qr" => Qr(rest), "focus" => Focus(rest), "markdown" => Docs(rest), "templates" => Templates(rest), "convert" => Convert(rest), _ => [] };
        foreach (var i in special) yield return i;
        if (rest.Length == 0) yield return Module(tool, 100);
        foreach (var a in Toolbox.Actions.Where(a => a.Tool == tool.Id)) { var s = rest.Length == 0 ? 60 : Score(rest, a.Name, a.Words); if (s > 0) yield return Action(a, s); }
    }

    private LauncherItem Hint(ToolDef t, double score) => new() { Key = "module:" + t.Id, Title = t.Name, Subtitle = $"> {t.Command[0]}  ·  {t.Help}", Glyph = t.Glyph, Kind = "Herramienta", Score = score, Run = () => hub.OpenTool(t.Id) };
    private static LauncherItem Note(string key, string title, string sub, string glyph, string? complete = null) => new() { Key = "note:" + key, Title = title, Subtitle = sub, Glyph = glyph, Kind = "", Score = 110, Complete = complete };
    private LauncherItem Copy(string key, string value, string sub, string glyph, string kind, double score, System.Action? before = null) => new()
    { Key = key, Title = value, Subtitle = sub, Glyph = glyph, Kind = kind, Score = score, Run = () => { before?.Invoke(); hub.Publish(value, $"Copiado: {value}"); }, RunAlt = () => { before?.Invoke(); _ = hub.PasteTextAsync(value); } };

    private IEnumerable<LauncherItem> Calc(string e)
    {
        if (e.Length == 0) { yield return Note("calc", "Escribe una operación", "(1500/12)*3  ·  sqrt(144)  ·  10 km a mi", "\uE8EF"); foreach (var (h, i) in hub.History.List("calc", 5).Select((h, i) => (h, i))) yield return Copy("calc:" + h.Id, h.Output, h.Input, "\uE81C", "Reciente", 90 - i); yield break; }
        if (Units.Parse(e) is { } u) { var r = $"{Calculator.Format(u.Result)} {u.To.Symbol}"; yield return Copy("command:units", r, $"{Calculator.Format(u.Value)} {u.From.Symbol} · Enter copia, Ctrl+Enter pega", "\uE8AB", "Conversión", 200, () => hub.History.Add("calc", e, r)); yield break; }
        LauncherItem item; var ans = double.TryParse(hub.History.List("calc", 1).FirstOrDefault()?.Output, NumberStyles.Float, CultureInfo.CurrentCulture, out var a) ? a : 0;
        try { var s = Calculator.Format(Calculator.Evaluate(e, hub.State.Get<CalcState>("calc").Degrees, ans)); item = Copy("command:calc", s, $"{e} · Enter copia, Ctrl+Enter pega", "\uE8EF", "Cálculo", 200, () => hub.History.Add("calc", e, s)); }
        catch (FormatException x) { item = Note("calc", e, x.Message, "\uE783"); }
        yield return item;
    }

    private IEnumerable<LauncherItem> Remind(string s)
    {
        if (s.Length == 0) { yield return Note("remind", "¿Qué te recuerdo y cuándo?", "30m Revisar correo  ·  mañana 9:00 Entregar documento  ·  cada día 18:00 Revisar tareas", "\uEA8F"); yield break; }
        var all = ReminderParser.Parse(s);
        if (all.Count == 0) { yield return Note("remind", s, "No entiendo cuándo. Prueba: 30m, mañana 9:00, viernes 10:00, cada día 18:00…", "\uE783"); yield return new() { Key = "remind:edit", Title = "Elegir la fecha a mano", Subtitle = s, Glyph = "\uE787", Kind = "Recordatorio", Score = 105, Run = () => hub.OpenTool("remind", "new:" + s) }; yield break; }
        foreach (var (r, i) in all.Select((r, i) => (r, i)))
            yield return new()
            {
                Key = "remind:" + i, Title = r.Title, Subtitle = ReminderService.Describe(r.When) + (r.Repeat.Kind == RepeatKind.None ? "" : " · " + r.Repeat.Describe().ToLower()) + (all.Count > 1 && r.Note.Length > 0 ? " · " + r.Note : ""),
                Glyph = "\uEA8F", Kind = all.Count > 1 ? "¿Este?" : "Recordatorio", Score = 200 - i, Run = () => hub.Alerts.Add(r), RunAlt = () => hub.OpenTool("remind", "new:" + s),
            };
    }

    private IEnumerable<LauncherItem> Ids(string s)
    {
        if (!int.TryParse(s, out var n)) yield break;
        n = Math.Clamp(n, 1, 1000);
        yield return new() { Key = "uuid:n", Title = n == 1 ? "Copiar 1 UUID" : $"Copiar {n} UUID", Subtitle = "Uno por línea", Glyph = "\uE928", Kind = "Identificadores", Score = 200, Run = () => hub.Publish(string.Join('\n', IdGenerator.Generate(new() { Count = n })), n == 1 ? "UUID copiado" : $"{n} UUID copiados") };
    }

    private IEnumerable<LauncherItem> Colors(string s)
    {
        if (ColorMath.Parse(s) is not { } c) { foreach (var (h, i) in (s.Length == 0 ? hub.History.List("color", 4) : []).Select((h, i) => (h, i))) yield return Copy("color:" + h.Output, h.Output, ClipVm.Ago(h.At), "\uE790", "Reciente", 50 - i); yield break; }
        var k = 0; foreach (var (name, v) in new[] { ("HEX", c.Hex), ("RGB", c.RgbText), ("HSL", c.HslText), ("HSV", c.HsvText) }) yield return Copy("color:" + name, v, name + " · Enter copia", "\uE790", "Color", 200 - k++);
        yield return new() { Key = "color:open", Title = "Abrir en Color", Subtitle = c.Hex, Glyph = "\uE790", Kind = "Color", Score = 150, Run = () => hub.OpenTool("color", c.Hex) };
    }

    private IEnumerable<LauncherItem> Qr(string s)
    {
        if (s.Length < 2) yield break;
        yield return new()
        {
            Key = "qr:text", Title = "Copiar QR de «" + (s.Length > 40 ? s[..40] + "…" : s) + "»", Subtitle = "Como imagen", Glyph = "\uED14", Kind = "Códigos QR", Score = 90, RunAlt = () => hub.OpenTool("qr", "text:" + s),
            Run = () => { try { hub.PublishImage(QuickDock.Windows.Images.DrawQr(QrCode.Matrix(s, QrLevel.M), 600, 4, new(0, 0, 0), new(255, 255, 255)), "Código QR copiado como imagen"); } catch (FormatException e) { hub.Toast(e.Message); } },
        };
    }

    private IEnumerable<LauncherItem> Focus(string s)
    {
        if (!double.TryParse(s.TrimEnd('m', ' '), NumberStyles.Float, CultureInfo.CurrentCulture, out var n) || n is <= 0 or > 600) yield break;
        yield return new() { Key = "focus:n", Title = $"Enfoque de {n:0.#} minutos", Subtitle = "Empieza ahora", Glyph = "\uE916", Kind = "Enfoque", Score = 200, Run = () => hub.Focus.StartCustom(n) };
    }

    private IEnumerable<LauncherItem> Docs(string s) => hub.Documents.Recent(s, 12).Select((d, i) => new LauncherItem { Key = "doc:" + d.Id, Title = d.Title.Length > 0 ? d.Title : "Sin título", Subtitle = $"{ClipVm.Ago(d.UpdatedAt)}{(d.Path.Length > 0 ? " · " + d.Path : "")}", Glyph = "\uE8A5", Kind = "Documento", Score = 95 - i, Run = () => hub.OpenTool("markdown", d.Id.ToString()) });

    private IEnumerable<LauncherItem> Templates(string s) => hub.Templates.All().Select(t => (t, Score: s.Length == 0 ? 70 : Q.Best(s, t.Name, t.Category, t.Tags, t.Trigger))).Where(x => x.Score > 0).Select(x => SnippetProvider.Item(hub, x.t.AsSnippet(), x.Score));

    private IEnumerable<LauncherItem> Convert(string s) => s.Length > 0 && Units.Parse(s) is not null ? Calc(s) : [];
}
