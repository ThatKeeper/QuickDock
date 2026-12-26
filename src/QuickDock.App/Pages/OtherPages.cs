using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;

namespace QuickDock.App.Pages;

public sealed class ToolsPage : Page
{
    private readonly ListBox _list = new() { Width = 230, Margin = new(0, 0, 20, 0) };
    private readonly TextBox _in = new() { Tag = "Escribe o pega un texto" }, _out = new() { IsReadOnly = true };
    private readonly TextBlock _error = Ui.Text("");

    public ToolsPage()
    {
        foreach (var t in new[] { _in, _out }) t.SetResourceReference(StyleProperty, "Area");
        AutomationProperties.SetName(_in, "Texto original"); AutomationProperties.SetName(_out, "Resultado"); AutomationProperties.SetName(_list, "Herramientas");
        _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel><TextBlock Text="{Binding Name}"/><TextBlock Text="{Binding Description}" Style="{DynamicResource MutedText}" FontSize="11.5" TextTrimming="CharacterEllipsis"/></StackPanel></DataTemplate>""");
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Danger"); _error.Margin = new(0, 6, 0, 0);
        var head = Header("Herramientas de texto", new KeyCaps(Hub.Settings.Hotkeys["tools"]), Ui.Text("transforma la selección en cualquier app", "Muted"));
        var r1 = Ui.Row(Ui.Text("Texto original", "Muted"), Ui.Button("Traer del portapapeles", () => _in.Text = Hub.Clipboard.GetText() ?? "", "Quiet"));
        var r2 = Ui.Row(Ui.Text("Resultado", "Muted"), Ui.Button("Copiar resultado", () => { if (_out.Text.Length == 0) return; Hub.Clipboard.Set(new() { Text = _out.Text }); if (_list.SelectedItem is ITextTool t) Hub.Stats.Record(Metrics.Tool, t.Name); Hub.Toast("Copiado"); }, "Quiet"), Ui.Button("Usar como original", () => _in.Text = _out.Text, "Quiet"));
        foreach (var r in new[] { r1, r2 }) foreach (FrameworkElement f in r.Children) f.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() } };
        void Put(UIElement e, int r) { Grid.SetRow(e, r); g.Children.Add(e); }
        Put(r1, 0); Put(_in, 1); Put(_error, 2); Put(r2, 3); Put(_out, 4);
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(_list, Dock.Left);
        Content = new DockPanel { Children = { head, _list, g } };
        _in.TextChanged += (_, _) => Run(); _list.SelectionChanged += (_, _) => Run();
    }
    public override void Enter(string? sub)
    {
        var i = Math.Max(0, _list.SelectedIndex);
        _list.ItemsSource = TextTools.All.Where(t => !t.DeveloperOnly || Hub.Settings.DeveloperMode).ToList();
        _list.SelectedIndex = Math.Min(i, _list.Items.Count - 1);
    }
    private void Run()
    {
        _error.Text = "";
        if (_list.SelectedItem is not ITextTool t || _in.Text.Length == 0) { _out.Text = ""; return; }
        try { _out.Text = t.Run(_in.Text); } catch (FormatException e) { _out.Text = ""; _error.Text = e.Message; }
    }
}

public sealed class LauncherPage : Page
{
    public override void Enter(string? sub)
    {
        var s = Hub.Settings;
        var keys = new KeyCaps(Hub.LauncherKeys);
        var examples = new StackPanel();
        foreach (var (q, what) in new[] { ("25*4  ·  15% de 200", "Calcula al escribir"), ("google minecraft mods", "Busca en la web con la palabra clave"), ("open github", "Abre un enlace, una app o una carpeta"), ("clip factura", "Busca en el historial"), ("snippet firma", "Inserta un snippet"), ("archivo informe", "Busca solo archivos y carpetas"), ("time  ·  date", "Hora y fecha"), ("mayusculas", "Transforma el portapapeles"), ("> calc sqrt(144)", "Calcula o convierte unidades"), ("> remind 30m Revisar correo", "Crea un recordatorio"), ("> json  ·  > color", "Herramientas y sus acciones rápidas"), ("> focus 45", "Empieza un enfoque de 45 minutos") })
        {
            var a = Ui.Text(q); a.SetResourceReference(TextBlock.FontFamilyProperty, "Mono"); a.Width = 230;
            examples.Children.Add(new DockPanel { Margin = new(0, 0, 0, 6), Children = { a, Ui.Text(what, "Muted") } });
        }
        var files = new CheckBox { Content = "Buscar archivos y carpetas", IsChecked = s.FileSearchEnabled, Margin = new(0, 4, 0, 0) };
        files.Click += (_, _) => { s.FileSearchEnabled = files.IsChecked == true; if (!s.FileSearchEnabled) Hub.Files.Clear(); Hub.SaveSettings(); };
        var hist = Ui.Button("Borrar historial y orden aprendido", () => { Hub.LauncherData.ClearHistory(); Hub.Toast("Historial del lanzador borrado"); }); hist.HorizontalAlignment = HorizontalAlignment.Left; hist.Margin = new(0, 12, 0, 0);
        var favs = new StackPanel();
        var known = new Dictionary<string, string>();
        foreach (var x in Hub.Snippets.All()) known["snippet:" + x.Id] = x.Name; foreach (var x in Hub.Automations.All()) known["automation:" + x.Id] = x.Name; foreach (var x in TextTools.All) known["tool:" + x.Id] = x.Name;
        foreach (var x in Hub.Apps.Apps) known["app:" + x.Id] = x.Name;
        foreach (var x in Hub.Templates.All()) known["template:" + x.Id] = x.Name; foreach (var x in Tools.Toolbox.All) known["module:" + x.Id] = x.Name; foreach (var x in Tools.Toolbox.Actions) known["action:" + x.Id] = x.Name;
        foreach (var (kind, id) in Hub.Favorites.All())
        {
            if (kind == "clip" && long.TryParse(id, out var cid)) { if (Hub.Clips.Get(cid) is not { } c) continue; known["clip:" + id] = new ClipVm(c, _ => null).Preview is { Length: > 0 } p ? p.Split('\n')[0] : "Imagen"; }
            var rm = Ui.Button("\uE711", () => { Hub.Favorites.Set(kind, id, false); Enter(null); }, "IconButton", "Quitar de favoritos"); DockPanel.SetDock(rm, Dock.Right);
            var name = Ui.Text(known.GetValueOrDefault($"{kind}:{id}", kind == "file" ? Path.GetFileName(id) : id)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap; name.VerticalAlignment = VerticalAlignment.Center;
            favs.Children.Add(new DockPanel { Children = { rm, name } });
        }
        if (favs.Children.Count == 0) favs.Children.Add(Ui.Text("Pulsa Ctrl+D sobre cualquier resultado para añadirlo.", "Muted"));

        var links = Table(s.QuickLinks, ("Nombre", 150, x => x.Name, (x, v) => x.Name = v), ("Web, carpeta o programa", 0, x => x.Target, (x, v) => x.Target = v));
        var engines = Table(s.SearchEngines, ("Palabra", 90, x => x.Keyword, (x, v) => x.Keyword = v), ("Nombre", 120, x => x.Name, (x, v) => x.Name = v), ("Dirección, con {q} para la búsqueda", 0, x => x.Url, (x, v) => x.Url = v));
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false,
            Content = new StackPanel
            {
                Margin = new(0, 0, 12, 0), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left,
                Children = { Header("Lanzador", keys), Ui.Text("Qué puedes escribir", "Heading", new(0, 0, 0, 8)), examples, Ui.Text("Favoritos", "Heading", new(0, 20, 0, 6)), favs, Ui.Text("Enlaces rápidos", "Heading", new(0, 20, 0, 6)), links, Ui.Text("Buscadores", "Heading", new(0, 20, 0, 2)), Ui.Text("El primero se usa cuando no escribes ninguna palabra clave.", "Muted", new(0, 0, 0, 6)), engines, Ui.Text("Archivos e historial", "Heading", new(0, 20, 0, 6)), files, Ui.Text("Escritorio, Documentos, Descargas, Imágenes, Vídeos y Música. El índice vive en memoria y se descarta a los 10 minutos.", "Muted", new(0, 6, 0, 0)), hist },
            },
        };
    }

    private static StackPanel Table<T>(List<T> items, params (string Label, double Width, Func<T, string> Get, Action<T, string> Set)[] cols) where T : new()
    {
        var p = new StackPanel();
        void Draw()
        {
            p.Children.Clear();
            foreach (var x in items)
            {
                var row = new DockPanel { Margin = new(0, 0, 0, 6) };
                var del = Ui.Button("\uE711", () => { items.Remove(x); Hub.SaveSettings(); Draw(); }, "IconButton", "Quitar"); DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                foreach (var c in cols)
                {
                    var t = new TextBox { Text = c.Get(x), Tag = c.Label, Margin = new(0, 0, 6, 0) }; if (c.Width > 0) t.Width = c.Width; AutomationProperties.SetName(t, c.Label);
                    t.TextChanged += (_, _) => { c.Set(x, t.Text.Trim()); Hub.SaveSettings(); };
                    row.Children.Add(t);
                }
                p.Children.Add(row);
            }
            var add = Ui.Button("Añadir", () => { items.Add(new T()); Draw(); }); add.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(add);
        }
        Draw();
        return p;
    }
}

public sealed class StatsPage : Page
{
    private static readonly (string Name, string Key)[] MetricsList = [("Copias", Metrics.Copy), ("Pegados", Metrics.Paste), ("Snippets", Metrics.Snippet), ("Automatizaciones", Metrics.Automation), ("Herramientas", Metrics.Tool), ("Lanzador", Metrics.Command)];
    private int _metric, _range;
    private bool _table;

    public override void Enter(string? sub)
    {
        var s = Hub.Settings;
        var today = DateTime.Today;
        var from = _range switch { 0 => today.AddDays(-13), 1 => Monday(today).AddDays(-7 * 11), _ => new DateTime(today.Year, today.Month, 1).AddMonths(-11) };
        var daily = Hub.Stats.Daily(MetricsList[_metric].Key, from, today);
        var data = new List<(string, string, int)>();
        int Sum(DateTime a, DateTime b) => daily.Where(d => d.Key >= a && d.Key < b).Sum(d => d.Value);
        if (_range == 0) for (var d = from; d <= today; d = d.AddDays(1)) data.Add((d.ToString("d MMM"), d.ToString("dddd, d MMM"), Sum(d, d.AddDays(1))));
        else if (_range == 1) for (var d = from; d <= today; d = d.AddDays(7)) data.Add((d.ToString("d MMM"), $"Semana del {d:d MMM}", Sum(d, d.AddDays(7))));
        else for (var d = from; d <= today; d = d.AddMonths(1)) data.Add((d.ToString("MMM"), d.ToString("MMMM yyyy"), Sum(d, d.AddMonths(1))));

        var chips = new WrapPanel { Margin = new(0, 0, 0, 10) };
        void Chip(string text, bool on, string group, Action a, double left = 0) { var r = new RadioButton { Content = text, IsChecked = on, GroupName = group, Margin = new(left, 0, 4, 4) }.Res(StyleProperty, "Chip"); r.Checked += (_, _) => { a(); Enter(null); }; chips.Children.Add(r); }
        for (var i = 0; i < MetricsList.Length; i++) { var n = i; Chip(MetricsList[i].Name, _metric == i, "Metric", () => _metric = n); }
        foreach (var (t, i) in new[] { ("Días", 0), ("Semanas", 1), ("Meses", 2) }) Chip(t, _range == i, "Range", () => _range = i, i == 0 ? 24 : 0);

        var total = data.Sum(d => d.Item3); var days = Math.Max(1, (today - from).Days + 1);
        var period = _range switch { 0 => "Últimos 14 días", 1 => "Últimas 12 semanas", _ => "Últimos 12 meses" };
        FrameworkElement plot;
        if (_table)
        {
            var t = new StackPanel();
            foreach (var d in data.AsEnumerable().Reverse()) { var v = Ui.Text(d.Item3.ToString("N0")); DockPanel.SetDock(v, Dock.Right); t.Children.Add(new DockPanel { MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Left, Width = 340, Margin = new(0, 0, 0, 4), Children = { v, Ui.Text(d.Item2, "Muted") } }); }
            plot = t;
        }
        else { var c = new BarChart(); c.SetData(data); plot = c; }
        var toggle = Ui.Button(_table ? "Ver gráfico" : "Ver tabla", () => { _table = !_table; Enter(null); }, "Quiet"); DockPanel.SetDock(toggle, Dock.Right);
        var count = Ui.Text("", "Heading"); Motion.Count(count, total, v => $"{MetricsList[_metric].Name}: {v:N0}");
        var title = new DockPanel { Margin = new(0, 0, 0, 10), Children = { toggle, Ui.Stack(count, Ui.Text($"{period} · {(double)total / days:0.#} al día", "Muted")) } };

        var week = Monday(today);
        double sec = Hub.Stats.SavedSeconds(from, today, s.TypingCpm, s.SecondsPerPaste), secWeek = Hub.Stats.SavedSeconds(week, today, s.TypingCpm, s.SecondsPerPaste);
        long chars = Hub.Stats.Total(Metrics.Snippet, from, today).Chars + Hub.Stats.Total(Metrics.Automation, from, today).Chars; var pastes = Hub.Stats.Total(Metrics.Paste, from, today).Count;
        var hero = Ui.Text("", "Title"); Motion.Count(hero, sec, Span);
        var saved = Ui.Stack(Ui.Text("Tiempo estimado ahorrado", "Heading"), hero, Ui.Text($"Esta semana: {Span(secWeek)}", "Muted"),
            Ui.Text($"{chars:N0} caracteres que no escribiste ÷ {s.TypingCpm} por minuto, más {pastes:N0} pegados × {s.SecondsPerPaste:0.#} s. Es una estimación, no una medida.", "Muted", new(0, 8, 0, 0)));
        var cpm = Num(s.TypingCpm, v => s.TypingCpm = (int)Math.Clamp(v, 40, 1000)); var spp = Num(s.SecondsPerPaste, v => s.SecondsPerPaste = Math.Clamp(v, 0, 60));
        saved.Children.Add(Ui.Row(Ui.Field("Caracteres por minuto", cpm), Ui.Field("Segundos por pegado", spp)));

        var tops = new StackPanel { Margin = new(32, 0, 0, 0) };
        foreach (var (t, k) in new[] { ("Snippets más usados", Metrics.Snippet), ("Herramientas más usadas", Metrics.Tool), ("Lo que más abres con el lanzador", Metrics.Command) })
        {
            tops.Children.Add(Ui.Text(t, "Heading", new(0, tops.Children.Count > 0 ? 18 : 0, 0, 6)));
            var rows = Hub.Stats.Top(k, from, today);
            if (rows.Count == 0) tops.Children.Add(Ui.Text("Sin datos en este periodo", "Muted"));
            foreach (var (key, n) in rows) { var v = Ui.Text(n.ToString("N0"), "Muted"); DockPanel.SetDock(v, Dock.Right); tops.Children.Add(new DockPanel { Margin = new(0, 0, 0, 4), Children = { v, Ui.Text(key) } }); }
        }
        var g = new Grid { Margin = new(0, 28, 0, 0), ColumnDefinitions = { new(), new() }, Children = { saved, tops } }; Grid.SetColumn(tops, 1);
        var clear = Ui.Button("Borrar estadísticas", async () => { if (await Floating.ConfirmWindow.AskAsync("¿Borrar las estadísticas?", "No afecta al historial ni a los snippets.", "Borrar")) { Hub.Stats.Clear(); Enter(null); } });
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { Header("Estadísticas", clear), chips, title, plot, g } } };
    }
    private TextBox Num(double v, Action<double> set)
    {
        var t = new TextBox { Text = v.ToString("0.#"), Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
        t.LostKeyboardFocus += (_, _) => { if (double.TryParse(t.Text, out var x)) { set(x); Hub.SaveSettings(); Dispatcher.BeginInvoke(() => Enter(null)); } };
        return t;
    }
    private static DateTime Monday(DateTime d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    private static string Span(double s) => s < 60 ? $"{s:0} s" : s < 3600 ? $"{s / 60:0} min" : $"{(int)(s / 3600)} h {(int)(s % 3600 / 60)} min";
}
