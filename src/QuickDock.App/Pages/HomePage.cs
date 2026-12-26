using System.Windows;
using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Windows;

namespace QuickDock.App.Pages;

public sealed class HomePage : Page
{
    public HomePage()
    {
        // La vista vive mientras viva la ventana: se da de baja al descargarse
        Loaded += (_, _) => { Hub.Clips.Changed += Later; Hub.SettingsChanged += Later; Hub.Reminders.Changed += Later; };
        Unloaded += (_, _) => { Hub.Clips.Changed -= Later; Hub.SettingsChanged -= Later; Hub.Reminders.Changed -= Later; };
    }
    private void Later() => Dispatcher.BeginInvoke(() => Enter(null));

    public override void Enter(string? sub)
    {
        var today = DateTime.Today;
        var s = Hub.Settings;
        int copies = Hub.Stats.Total(Metrics.Copy, today, today).Count, uses = Hub.Stats.Total(Metrics.Snippet, today, today).Count;
        var saved = Hub.Stats.SavedSeconds(today, today, s.TypingCpm, s.SecondsPerPaste);
        var line = !s.StatsEnabled ? "Las estadísticas están desactivadas." : copies + uses == 0 ? "Hoy aún no hay actividad. Copia algo o escribe un disparador en cualquier app."
            : $"Hoy: {Plural(copies, "elemento copiado", "elementos copiados")} y {Plural(uses, "snippet usado", "snippets usados")}" + (saved >= 60 ? $", unos {saved / 60:0} min de escritura ahorrados." : ".");

        var left = new StackPanel(); var right = new StackPanel { Margin = new(32, 0, 0, 0) };
        left.Children.Add(Section("Últimos copiados", "Ver todo", () => Hub.OpenMain("Portapapeles")));
        var clips = Hub.Clips.List(new() { Limit = 6, PinnedFirst = false, GroupSimilar = s.GroupSimilar });
        if (clips.Count == 0) left.Children.Add(Ui.Text("Lo que copies aparecerá aquí.", "Muted"));
        foreach (var c in clips)
        {
            var vm = new ClipVm(c, id => Hub.Clips.Data(id, "thumb"));
            left.Children.Add(Row(new ContentPresenter { Content = vm }, () => Hub.CopyClip(c.Id), "Copiar. " + vm.AccessibleName));
        }

        var due = Hub.Reminders.All().Where(r => r.DoneAt is null).Take(3).ToList();
        if (due.Count > 0)
        {
            right.Children.Add(Section("Próximos recordatorios", "Ver todos", () => Hub.OpenTool("remind")));
            foreach (var r in due) { var t = Ui.Text(ReminderService.Describe(r.Effective), "Muted"); if (r.Effective < DateTime.Now) t.SetResourceReference(TextBlock.ForegroundProperty, "Danger"); right.Children.Add(Row(Ui.Stack(Ui.Text(r.Title), t), () => Hub.OpenTool("remind", r.Id.ToString()), "Editar " + r.Title)); }
        }
        right.Children.Add(Section("Snippets más usados", "Editar", () => Hub.OpenMain("Snippets"), due.Count > 0 ? 24 : 0));
        var top = Hub.Snippets.All().Where(x => x.UseCount > 0).OrderByDescending(x => x.UseCount).Take(5).ToList();
        if (top.Count == 0) right.Children.Add(Ui.Text("Prueba a escribir fecha: en el Bloc de notas.", "Muted"));
        foreach (var x in top)
        {
            var d = new DockPanel(); var n = Ui.Text(x.UseCount == 1 ? "1 uso" : $"{x.UseCount} usos", "Muted"); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
            var t = Ui.Text(x.Trigger.Length > 0 ? x.Trigger : x.Name); if (x.Trigger.Length > 0) t.SetResourceReference(TextBlock.FontFamilyProperty, "Mono"); d.Children.Add(t);
            right.Children.Add(Row(d, () => Hub.OpenMain("Snippets/" + x.Id), x.Name));
        }
        right.Children.Add(Section("Automatizaciones recientes", "Editar", () => Hub.OpenMain("Automatizaciones"), 24));
        var log = Hub.Automations.RecentLog(4);
        if (log.Count == 0) right.Children.Add(Ui.Text("Ninguna se ha ejecutado todavía.", "Muted"));
        foreach (var l in log)
        {
            var ic = Ui.Icon(l.Ok ? "\uE73E" : "\uE783", 13); ic.SetResourceReference(TextBlock.ForegroundProperty, l.Ok ? "Good" : "Danger"); ic.Margin = new(0, 0, 8, 0);
            right.Children.Add(new StackPanel { Margin = new(10, 6, 0, 2), Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { ic, Ui.Text(l.Name) } }, Ui.Text($"{ClipVm.Ago(l.At)} · {l.Message}", "Muted", new(21, 1, 0, 0)) } });
        }
        right.Children.Add(Section("Estado", "Configurar", () => Hub.OpenMain("Configuración"), 24));
        right.Children.Add(State("Registro del portapapeles", !Hub.Paused && s.ClipboardEnabled, Hub.Paused ? "En pausa" : !s.ClipboardEnabled ? "Desactivado" : $"{Hub.Clips.Count():N0} de {s.MaxClips:N0} elementos"));
        right.Children.Add(State("Expansión de texto", Hub.Expansion.Listening, Hub.Expansion.Listening ? $"{Hub.Snippets.All().Count(x => x.Enabled && x.Trigger != "")} disparadores activos" : Hub.Paused ? "En pausa" : "Desactivada: no se escucha el teclado"));
        var bad = Hub.HotkeyStates.Count(h => h.Value is HotkeyState.Taken or HotkeyState.Duplicate or HotkeyState.Invalid);
        right.Children.Add(State("Atajos globales", bad == 0, bad == 0 ? "Todos disponibles" : bad == 1 ? "1 ocupado o no válido" : $"{bad} ocupados o no válidos", () => Hub.OpenMain("Configuración/Atajos")));

        var quick = new WrapPanel { Margin = new(0, 14, 0, 22) };
        foreach (var (text, keys, act) in new (string, string, Action)[] { ("Portapapeles", s.Hotkeys["clipboard"], Hub.ShowClipboard), ("Lanzador", Hub.LauncherKeys, () => Hub.ShowPalette(PaletteMode.Launcher)), ("Insertar", s.Hotkeys["insert"], () => Hub.ShowPalette(PaletteMode.Insert)), ("Nuevo snippet", s.Hotkeys["newSnippet"], () => Hub.NewSnippet("")) })
        {
            var b = Ui.Button(text, act); b.Content = Ui.Row(Ui.Text(text), new KeyCaps(keys)); b.Margin = new(0, 0, 8, 8); quick.Children.Add(b);
        }
        var fav = Hub.Favorites.All().Where(f => f.Kind == FavoriteKinds.Module).Select(f => f.Ref).ToHashSet();
        foreach (var t in Tools.Toolbox.All.Where(t => fav.Contains(t.Id))) { var b = Ui.Button(t.Name, () => Hub.OpenTool(t.Id), "Quiet", t.Help); b.Content = Ui.Row(Ui.Icon(t.Glyph, 14), Ui.Text(t.Name)); b.Margin = new(0, 0, 8, 8); quick.Children.Add(b); }
        var g = new Grid { ColumnDefinitions = { new() { Width = new(3, GridUnitType.Star) }, new() { Width = new(2, GridUnitType.Star) } }, Children = { left, right } };
        Grid.SetColumn(right, 1);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { Ui.Text("Inicio", "Title"), Ui.Text(line, "Muted", new(0, 4, 0, 0)), quick, g } } };
    }

    private static string Plural(int n, string one, string many) => n == 1 ? "1 " + one : $"{n:N0} {many}";
    private static DockPanel Section(string title, string link, Action go, double top = 0)
    {
        var b = Ui.Button(link, go, "Quiet"); b.FontSize = 12; b.SetResourceReference(ForegroundProperty, "Muted"); b.Padding = new(6, 3, 6, 3); DockPanel.SetDock(b, Dock.Right);
        System.Windows.Automation.AutomationProperties.SetName(b, $"{link}: {title}");
        return new DockPanel { Margin = new(0, top, 0, 4), Children = { b, Ui.Text(title, "Heading", new(0, 3, 0, 0)) } };
    }
    private static Button Row(UIElement content, Action click, string name)
    {
        var b = Ui.Button(name, click, "Quiet"); b.Content = content; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(10, 8, 10, 8);
        return b;
    }
    private static FrameworkElement State(string name, bool ok, string detail, Action? fix = null)
    {
        var ic = Ui.Icon(ok ? "\uE73E" : "\uE7BA", 13); ic.SetResourceReference(TextBlock.ForegroundProperty, ok ? "Good" : "Danger"); ic.Margin = new(0, 2, 8, 0); ic.VerticalAlignment = VerticalAlignment.Top;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { ic, Ui.Stack(Ui.Text(name), Ui.Text(detail, "Muted")) } };
        if (!ok && fix is not null) return Row(row, fix, $"{name}: {detail}");
        row.Margin = new(10, 6, 0, 4);
        return row;
    }
}
