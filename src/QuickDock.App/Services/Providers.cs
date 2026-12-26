using System.Diagnostics;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Services;

internal static class Q
{
    /// <summary>«snippet firma» → «firma». null si la búsqueda no empieza por esa palabra.</summary>
    public static string? After(string query, params string[] prefixes)
    {
        foreach (var p in prefixes)
        {
            if (query.Equals(p, StringComparison.OrdinalIgnoreCase)) return "";
            if (query.StartsWith(p + " ", StringComparison.OrdinalIgnoreCase)) return query[(p.Length + 1)..].Trim();
        }
        return null;
    }
    public static double Best(string q, params string[] texts) => texts.Select((t, i) => Fuzzy.Score(q, t) * (i == 0 ? 1 : 0.85)).Max();
}

public sealed class CommandProvider(Hub hub) : ILauncherProvider
{
    private (string Id, string Title, string Sub, string Glyph, string Words, Action Run)[]? _all;
    private (string Id, string Title, string Sub, string Glyph, string Words, Action Run)[] All => _all ??=
    [
        ("clip", "Portapapeles", "Abrir el historial", "\uE77F", "clip clipboard historial", hub.ShowClipboard),
        ("insert", "Insertar plantilla o snippet", "Modo escritura", "\uE8F1", "snippets escribir firma respuestas", () => hub.ShowPalette(PaletteMode.Insert, keepTarget: true)),
        ("new-snippet", "Nuevo snippet", "Crear a partir de cero", "\uE710", "crear añadir", () => hub.NewSnippet("")),
        ("page-home", "Inicio", "Ventana de QuickDock", "\uE80F", "home dashboard", () => hub.OpenMain("Inicio")),
        ("page-clips", "Gestionar portapapeles", "Carpetas, etiquetas y secuencias", "\uE77F", "", () => hub.OpenMain("Portapapeles")),
        ("page-snippets", "Gestionar snippets", "Editar disparadores y plantillas", "\uE8F1", "", () => hub.OpenMain("Snippets")),
        ("page-auto", "Gestionar automatizaciones", "Editor de acciones", "\uE945", "", () => hub.OpenMain("Automatizaciones")),
        ("page-tools", "Herramientas de texto", "Transformar texto", "\uE8AC", "", () => hub.OpenMain("Herramientas")),
        ("page-stats", "Estadísticas", "Uso y tiempo ahorrado", "\uE9D2", "", () => hub.OpenMain("Estadísticas")),
        ("set-general", "Configuración", "Ajustes de QuickDock", "\uE713", "ajustes opciones settings", () => hub.OpenMain("Configuración")),
        ("set-hotkeys", "Configurar atajos", "Configuración", "\uE765", "teclado hotkeys", () => hub.OpenMain("Configuración/Atajos")),
        ("set-look", "Personalizar apariencia", "Tema, acento, transparencia", "\uE790", "tema oscuro claro color", () => hub.OpenMain("Configuración/Apariencia")),
        ("set-privacy", "Privacidad y exclusiones", "Apps y ventanas que no se registran", "\uE72E", "contraseñas excluir", () => hub.OpenMain("Configuración/Privacidad")),
        ("set-profile", "Datos personales", "Correo, teléfono, firma…", "\uE77B", "perfil email firma", () => hub.OpenMain("Configuración/Perfil")),
        ("pause", "Pausar o reanudar QuickDock", "Detiene el registro y la expansión", "\uE769", "parar detener", () => hub.SetPaused(!hub.Paused)),
        ("clear", "Vaciar historial", "Conserva favoritos, fijados, carpetas y secuencias", "\uE74D", "borrar limpiar", () => _ = Clear()),
        ("quit", "Salir de QuickDock", "", "\uE7E8", "cerrar", () => System.Windows.Application.Current.Shutdown()),
    ];
    private async Task Clear()
    {
        if (await ConfirmWindow.AskAsync("¿Vaciar el historial?", "Se borran los elementos sin guardar. Favoritos, fijados, carpetas y secuencias se conservan.", "Vaciar")) hub.Toast($"{hub.Clips.Clear(true)} elementos borrados");
    }

    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        foreach (var c in All)
            yield return new() { Key = "command:" + c.Id, Title = c.Title, Subtitle = c.Sub, Glyph = c.Glyph, Kind = "QuickDock", Run = c.Run, Score = Math.Max(Q.Best(q, c.Title), c.Words.Split(' ').Select(w => w.Length > 0 ? Fuzzy.Score(q, w) * 0.95 : 0).Max()) };
        var now = DateTime.Now;
        if (q.Length < 3) yield break;
        var time = new[] { "time", "hora" }.Max(w => Fuzzy.Score(q, w)); var date = new[] { "date", "fecha", "hoy" }.Max(w => Fuzzy.Score(q, w));
        if (time >= 80) yield return Value("command:time", now.ToString("HH:mm:ss"), now.ToString("dddd, d 'de' MMMM 'de' yyyy"), "\uE823", now.ToString("HH:mm"), time + 5);
        if (date >= 80) yield return Value("command:date", now.ToString("dddd, d 'de' MMMM 'de' yyyy"), $"Semana {System.Globalization.ISOWeek.GetWeekOfYear(now)} · día {now.DayOfYear} del año", "\uE787", now.ToString("dd/MM/yyyy"), date + 5);
    }
    private LauncherItem Value(string key, string title, string sub, string glyph, string value, double score) => new()
    {
        Key = key, Title = title, Subtitle = sub + " · Enter copia", Glyph = glyph, Kind = "Dato", Score = score,
        Run = () => { hub.Clipboard.Set(new() { Text = value }); hub.Toast($"Copiado: {value}"); }, RunAlt = () => _ = hub.PasteTextAsync(value),
    };
}

public sealed class CalcProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        if (Units.Parse(q) is { } u) { var r = $"{Calculator.Format(u.Result)} {u.To.Symbol}"; yield return new() { Key = "command:units", Title = r, Subtitle = $"{Calculator.Format(u.Value)} {u.From.Symbol} · Enter copia, Ctrl+Enter pega", Glyph = "\uE8AB", Kind = "Conversión", Score = 130, Run = () => hub.Publish(r), RunAlt = () => _ = hub.PasteTextAsync(r) }; }
        var forced = Q.After(q, "calc", "=") ?? (q.StartsWith('=') ? q[1..] : null);
        var e = forced ?? q;
        if (forced is null && !Calculator.LooksLikeExpression(e) || !Calculator.TryEvaluate(e, out var v)) yield break;
        var s = Calculator.Format(v);
        yield return new() { Key = "command:calc", Title = s, Subtitle = $"{e} · Enter copia, Ctrl+Enter pega", Glyph = "\uE8EF", Kind = "Cálculo", Score = 130, Run = () => { hub.History.Add("calc", e.Trim(), s); hub.Publish(s, $"Copiado: {s}"); }, RunAlt = () => { hub.History.Add("calc", e.Trim(), s); _ = hub.PasteTextAsync(s); } };
    }
}

public sealed class SnippetProvider(Hub hub) : ILauncherProvider
{
    public static LauncherItem Item(Hub hub, Snippet s, double score) => new()
    {
        Key = s.Id < 0 ? "template:" + -s.Id : "snippet:" + s.Id, Title = s.Name, Subtitle = s.Trigger.Length > 0 ? s.Trigger : s.Category, Glyph = s.Image is not null ? "\uEB9F" : s.Id < 0 ? "\uE8A5" : "\uE8F1", Kind = s.Id < 0 ? "Plantilla" : "Snippet",
        Preview = () => s.Image is not null ? "(imagen)" : s.Content, Score = score, Run = () => _ = hub.RunSnippetAsync(s),
        RunAlt = () => { hub.Target = 0; _ = hub.RunSnippetAsync(s); },
    };
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        var only = Q.After(q, "snippet", "snippets");
        foreach (var s in hub.Insertable())
        {
            var score = only is not null ? (only == "" ? 50 : Q.Best(only, s.Name, s.Trigger, s.Category) + 30) : Q.Best(q, s.Name, s.Trigger) * 0.95;
            if (only is { Length: > 0 } && score <= 30) continue;
            yield return Item(hub, s, score);
        }
    }
}

public sealed class AutomationProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct) => hub.Automations.All().Where(a => a.Enabled).Select(a => new LauncherItem
    {
        Key = "automation:" + a.Id, Title = a.Name, Subtitle = a.Description.Length > 0 ? a.Description : $"{a.Steps.Count} acciones", Glyph = "\uE945", Kind = "Automatización",
        Score = Q.Best(q, a.Name, a.Trigger), Run = () => _ = hub.RunAutomationAsync(a, hub.Target),
    });
}

public sealed class ToolProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        if (q.Length == 1) yield break;
        foreach (var t in TextTools.All.Where(t => !t.DeveloperOnly || hub.Settings.DeveloperMode))
            yield return new()
            {
                Key = "tool:" + t.Id, Title = t.Name, Subtitle = $"{t.Description} · sobre el portapapeles", Glyph = "\uE8AC", Kind = "Herramienta",
                Score = Math.Max(Q.Best(q, t.Name) * 0.9, t.Keywords.Split(' ').Where(w => w.Length > 0).Select(w => Fuzzy.Score(q, w) * 0.8).DefaultIfEmpty().Max()),
                Run = () => Apply(t, false), RunAlt = () => Apply(t, true),
            };
    }
    private void Apply(ITextTool t, bool paste)
    {
        if (hub.Clipboard.GetText() is not { Length: > 0 } s) { hub.Toast("El portapapeles no tiene texto"); return; }
        try
        {
            var r = t.Run(s);
            hub.Stats.Record(Metrics.Tool, t.Name);
            if (paste) { _ = hub.PasteTextAsync(r); return; }
            if (!t.IsInfo) hub.Clipboard.Set(new() { Text = r });
            hub.Toast(t.IsInfo ? r.Replace("\n", " · ") : $"{t.Name}: resultado copiado");
        }
        catch (FormatException e) { hub.Toast(e.Message); }
    }
}

public sealed class LinkProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        var only = Q.After(q, "open", "abrir");
        foreach (var l in hub.Settings.QuickLinks.Where(l => l.Name.Length > 0 && l.Target.Length > 0))
            yield return new()
            {
                Key = "link:" + l.Name, Title = l.Name, Subtitle = l.Target, Glyph = "\uE71B", Kind = "Enlace", Score = only is { Length: > 0 } ? Fuzzy.Score(only, l.Name) * 1.2 : Fuzzy.Score(q, l.Name),
                Run = () => Safe.Open(hub, l.Name == "github" && hub.Settings.Profile.GetValueOrDefault("mi_github") is { Length: > 0 } g ? g : l.Target),
            };
    }
}

internal static class Safe
{
    public static void Open(Hub hub, string target)
    {
        try { Shell.Open(target); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { hub.Toast($"No se pudo abrir: {e.Message}"); }
    }
}

public sealed class AppProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        var name = Q.After(q, "open", "abrir") is { Length: > 0 } o ? o : q;
        foreach (var a in hub.Apps.Apps)
        {
            if (ct.IsCancellationRequested) yield break;
            var s = Fuzzy.Score(name, a.Name);
            if (s > 0) yield return new() { Key = "app:" + a.Id, Title = a.Name, Kind = "Aplicación", IconPath = a.ShellPath, Glyph = "\uECAA", Score = s + 4, Run = () => Safe.Open(hub, a.ShellPath) };
        }
    }
}

public sealed class ClipProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        var only = Q.After(q, "clip", "clipboard");
        if (only is null && q.Length is > 0 and < 3) return [];
        var f = new ClipFilter { Search = only ?? q, Limit = only is null ? 4 : 30, FavoritesOnly = q.Length == 0 };
        return hub.Clips.List(f).Where(c => !c.Sensitive).Select((c, i) => new LauncherItem
        {
            Key = "clip:" + c.Id, Title = c.Kind == ClipKind.Image ? $"Imagen {c.Width} × {c.Height}" : c.Text.ReplaceLineEndings(" ").Trim() is var t && t.Length > 120 ? t[..120] : t,
            Subtitle = $"{c.SourceApp} · {ClipVm.Ago(c.CreatedAt)}".Trim(' ', '·'), Glyph = ClipVm.Glyphs(c.Kind), Kind = "Portapapeles", Score = (only is null ? 40 : 90) - i * 0.5,
            Run = () => _ = hub.PasteClipsAsync([c.Id], false), RunAlt = () => _ = hub.PasteClipsAsync([c.Id], true),
        });
    }
}

public sealed class FileProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        if (!hub.Settings.FileSearchEnabled) return [];
        var only = Q.After(q, "file", "archivo");
        var term = only ?? q;
        if (term.Length < 2) return [];
        return hub.Files.Search(term, only is null ? 8 : 40).Select(f => new LauncherItem
        {
            Key = "file:" + f.Path, Title = Path.GetFileName(f.Path), Subtitle = Path.GetDirectoryName(f.Path) ?? "", IconPath = f.Path, Glyph = f.IsFolder ? "\uE8B7" : "\uE8A5",
            Kind = f.IsFolder ? "Carpeta" : "Archivo", Score = Fuzzy.Score(term, Path.GetFileName(f.Path)) * (only is null ? 0.7 : 1.2), Run = () => Safe.Open(hub, f.Path), RunAlt = () => Shell.Reveal(f.Path),
        });
    }
}

public sealed class WebProvider(Hub hub) : ILauncherProvider
{
    public IEnumerable<LauncherItem> Query(string q, CancellationToken ct)
    {
        if (q.Length == 0) yield break;
        if (!q.Contains(' ') && Uri.TryCreate(q.Contains("://") ? q : "https://" + q, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && (q.Contains("://") || LooksLikeHost(q)))
            yield return new() { Key = "url:" + q, Title = "Abrir " + q, Subtitle = "En el navegador", Glyph = "\uE774", Kind = "Web", Score = 95, Run = () => Safe.Open(hub, u!.AbsoluteUri) };
        var hit = false;
        foreach (var e in hub.Settings.SearchEngines.Where(e => e.Keyword.Length > 0))
        {
            if (Q.After(q, e.Keyword) is { Length: > 0 } term) { hit = true; yield return Search(e, term, 120); }
            else if (Fuzzy.Score(q, e.Keyword) >= 80)
                yield return new() { Key = "engine:" + e.Keyword, Title = $"Buscar en {e.Name}", Subtitle = $"Escribe «{e.Keyword}» y tu búsqueda", Glyph = "\uE721", Kind = "Web", Score = 60, Complete = e.Keyword + " " };
        }
        if (!hit && q.Length > 1 && hub.Settings.SearchEngines.FirstOrDefault() is { } d) yield return Search(d, q, 3);
    }
    private static bool LooksLikeHost(string q) => q.Split('/')[0].Split('.') is { Length: >= 2 } p && p.All(x => x.Length > 0) && p[^1].Length is >= 2 and <= 12 && p[^1].All(char.IsLetter) && !new[] { "txt", "exe", "pdf", "docx", "xlsx", "png", "jpg", "zip", "cs", "js", "py", "md", "json" }.Contains(p[^1].ToLowerInvariant());
    private LauncherItem Search(SearchEngine e, string term, double score) => new()
    {
        Key = "web:" + e.Keyword, Title = $"{e.Name}: {term}", Subtitle = "Buscar en el navegador", Glyph = "\uE721", Kind = "Web", Score = score, Run = () => Safe.Open(hub, e.Url.Replace("{q}", Uri.EscapeDataString(term))),
    };
}
