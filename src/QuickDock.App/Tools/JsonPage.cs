using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Folding;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

/// <summary>Texto a la izquierda; a la derecha, el mismo documento como árbol, un resultado convertido o la comparación con otro.</summary>
public sealed class JsonPage : ToolPage
{
    private readonly CodeBox _box = new(CodeLang.Json, "JSON"), _out = new(CodeLang.Json, "Resultado", readOnly: true), _other = new(CodeLang.Json, "Segundo JSON"); private readonly FindBar _find; private readonly ListBox _tree = new(), _diff = new(); private readonly TextBox _search = new() { Tag = "Buscar claves o valores" };
    private readonly TextBlock _state = Ui.Text(""), _info = Ui.Text("", "Muted"), _outTitle = Ui.Text("", "Muted"), _diffState = Ui.Text("", "Muted"); private readonly Button _go; private readonly StackPanel _path; private readonly Grid _panes = new(); private readonly WrapPanel _tabs;
    private JNode? _root; private JsonError? _error; private readonly Dictionary<string, bool> _open = []; private bool _allOpen; private readonly Action _soon, _soonOther, _soonSearch; private int _version; private string _outExt = "json"; private CancellationTokenSource _cts = new();

    public JsonPage() : base("json")
    {
        _find = new(_box, true); _soon = Later(200, () => _ = ParseAsync()); _soonOther = Later(250, Compare); _soonSearch = Later(160, () => Tree());
        var head = Head(Ui.Menu("Abrir", () => [Ui.Item("Pegar", () => { if (Hub.Clipboard.GetText() is { } t) _box.Replace(t); else Hub.Toast("El portapapeles no tiene texto"); }, "Ctrl+Shift+V"), Ui.Item("Archivo…", () => { if (PickFile("Datos|*.json;*.geojson;*.yaml;*.yml;*.csv;*.xml;*.txt|Todos|*.*") is { } f) Load(f); }), new Separator(), .. JsonToolkit.Samples.Select(s => (Control)Ui.Item("Ejemplo: " + s, () => { _box.Replace(JsonToolkit.Sample(s)); }))]),
            Ui.Menu("Convertir", ConvertItems), Ui.Menu("Extraer", ExtractItems), Ui.Button("Minificar", () => Apply(JsonToolkit.Minify)), Ui.Button("Formatear", Format, "Primary", "Ctrl+Shift+F"));
        _go = Ui.Button("Ir al error", () => { if (_error is { } e) _box.Go(e.Offset); }, "Quiet"); var fix = Ui.Button("Reparar", () => Apply(JsonToolkit.Repair), "Quiet", "Quita comentarios y comas sobrantes"); _go.Padding = fix.Padding = new(8, 3, 8, 3); _path = Ui.Row(_go, fix);
        _state.VerticalAlignment = _info.VerticalAlignment = VerticalAlignment.Center; _state.Margin = new(4, 0, 0, 0);
        var foot = new DockPanel { Margin = new(0, 8, 0, 0), MinHeight = 28, Children = { Ui.Row(Ui.Button("\uE8C8", () => Hub.Publish(_box.Text), "IconButton", "Copiar todo"), Ui.Button("\uE74E", () => SaveText("datos.json", "JSON|*.json", _box.Text), "IconButton", "Guardar en un archivo"), Ui.Button("\uE721", () => _find.Open(), "IconButton", "Buscar (Ctrl+F)"), Ui.Button("\uE70E", () => _box.FoldAll(true), "IconButton", "Plegar todo"), Ui.Button("\uE70D", () => _box.FoldAll(false), "IconButton", "Desplegar todo")).Dock(Dock.Right), _state, _path } }.Dock(Dock.Bottom);
        _tabs = Ui.Chips(["Árbol", "Resultado", "Comparar"], 0, Pane); _tabs.Margin = new(0, 0, 0, 6); _panes.Children.Add(TreePane()); _panes.Children.Add(OutPane()); _panes.Children.Add(ComparePane());
        var left = Ui.Card(new Grid { Children = { _box, _find } }, 0); left.ClipToBounds = true; OnFiles(left, f => Load(f[0]));
        var g = new Grid { ColumnDefinitions = { new() { Width = new(11, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = new(10, GridUnitType.Star) } }, Children = { new DockPanel { Children = { foot, left } }, Ui.Splitter().At(1), new DockPanel { Children = { _tabs.Dock(Dock.Top), _panes } }.At(2) } };
        Content = new DockPanel { Children = { head, g } }; _box.TextChanged += (_, _) => _soon(); _other.TextChanged += (_, _) => _soonOther(); Pane(0); Status();
        PreviewKeyDown += (_, e) => { e.Handled = true; if (Ctrl(e, Key.F, true)) Format(); else if (Ctrl(e, Key.V, true)) { if (Hub.Clipboard.GetText() is { } t) _box.Replace(t); } else if (Ctrl(e, Key.F)) { if (_tree.IsKeyboardFocusWithin) _search.Focus(); else _find.Open(); } else e.Handled = false; };
    }
    public override void Enter(string? sub) { if (sub == "clip" && Hub.Clipboard.GetText() is { Length: > 0 } t) { _box.Replace(t); _ = ParseAsync(then: () => { if (_error is { } e) _box.Go(e.Offset); }); } }
    private void Pane(int n) { for (var i = 0; i < _panes.Children.Count; i++) _panes.Children[i].Visibility = i == n ? Visibility.Visible : Visibility.Collapsed; if (n == 2) Compare(); }
    private void Load(string f) => Try(() =>
    {
        if (new FileInfo(f).Length > 60_000_000) throw new FormatException("El archivo pasa de 60 MB"); var t = FileConvert.ReadText(f); var from = FileConvert.FormatOf(f);
        _box.Replace(from is "yaml" or "csv" or "xml" ? DataConvert.Run(t, from, "json") : t); if (from is "yaml" or "csv" or "xml") Hub.Toast($"{from.ToUpper()} convertido a JSON");
    });

    // ── Análisis ──────────────────────────────────────────────────────────
    private async Task ParseAsync(Action? then = null)
    {
        var v = ++_version; var t = _box.Text; if (t.Length > 1_000_000) _state.Text = "Analizando…";
        var (root, error, folds, info) = await Task.Run(() =>
        {
            if (t.Trim().Length == 0) return ((JNode?)null, (JsonError?)null, new List<NewFolding>(), "");
            try
            {
                var r = JsonToolkit.Parse(t); var f = new List<NewFolding>(); var count = 0; foreach (var n in r.All()) { count++; if (n.IsContainer && n.Items.Count > 0 && t.AsSpan(n.Start, n.End - n.Start).Contains('\n')) f.Add(new(n.Start, n.End) { Name = n.Kind == JKind.Object ? "{…}" : $"[{n.Items.Count}]" }); }
                f.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset)); var dup = JsonToolkit.Duplicates(r); return (r, null, f, $"{count:N0} nodos · profundidad {r.Depth} · {Bytes(System.Text.Encoding.UTF8.GetByteCount(t))}" + (dup.Count > 0 ? $" · claves repetidas: {string.Join(", ", dup.Take(3).Select(d => d.Path))}{(dup.Count > 3 ? "…" : "")}" : ""));
            }
            catch (JsonProblem p) { return (null, p.Error, [], ""); }
        });
        if (v != _version) return; _root = root; _error = error; _box.SetFolds(folds, error?.Offset ?? -1); Status(info); Tree(); if (_panes.Children[2].IsVisible) Compare(); then?.Invoke();
    }
    private void Status(string info = "")
    {
        _path.Visibility = _error is null ? Visibility.Collapsed : Visibility.Visible; if (_error is { } e) { _state.Text = $"{e.Message}. Línea {e.Line}, columna {e.Column}"; _state.Res(TextBlock.ForegroundProperty, "Danger"); return; }
        _state.Text = _root is null ? "Pega o suelta un archivo JSON, YAML, CSV o XML." : "Válido · " + info; _state.Res(TextBlock.ForegroundProperty, info.Contains("repetidas") ? "Danger" : "Muted");
    }
    private void Apply(Func<string, string> f) { var t = _box.Text; if (t.Trim().Length == 0) { Hub.Toast("Primero pega un JSON"); return; } if (Try(() => _box.Replace(f(t)))) return; _ = ParseAsync(() => { if (_error is { } e) _box.Go(e.Offset); }); }
    private void Format() => Apply(s => JsonToolkit.Format(s));

    // ── Conversión y extracción ───────────────────────────────────────────
    private IEnumerable<Control> ConvertItems()
    {
        foreach (var (a, b) in new[] { ("json", "yaml"), ("json", "csv"), ("json", "xml") }) yield return Ui.Item($"{a.ToUpper()} a {b.ToUpper()}", () => Result(() => DataConvert.Run(_box.Text, a, b), $"{b.ToUpper()}", b)); yield return new Separator();
        foreach (var a in new[] { "yaml", "csv", "xml" }) yield return Ui.Item($"{a.ToUpper()} a JSON", () => Result(() => DataConvert.Run(_box.Text, a, "json"), $"JSON desde {a.ToUpper()}", "json"));
    }
    private IEnumerable<Control> ExtractItems()
    {
        yield return Ui.Item("Todas las claves", () => Result(() => string.Join('\n', JsonToolkit.Keys(JsonToolkit.Parse(_box.Text))), "Claves", "txt")); yield return Ui.Item("Rutas de los valores", () => Result(() => string.Join('\n', JsonToolkit.Paths(JsonToolkit.Parse(_box.Text))), "Rutas JSONPath", "txt"));
        yield return Ui.Item("Rutas con su valor", () => Result(() => string.Join('\n', JsonToolkit.Parse(_box.Text).All().Where(n => !n.IsContainer).Select(n => $"{n.Path} = {n.Raw}")), "Rutas y valores", "txt")); yield return Ui.Item("Claves repetidas", () => Result(() => JsonToolkit.Duplicates(JsonToolkit.Parse(_box.Text)) is { Count: > 0 } d ? string.Join('\n', d.Select(n => n.Path)) : "No hay claves repetidas", "Claves repetidas", "txt"));
    }
    private async void Result(Func<string> work, string title, string ext)
    {
        var t = _box.Text; if (t.Trim().Length == 0) { Hub.Toast("Primero pega los datos a la izquierda"); return; } string r = ""; _outTitle.Text = "Trabajando…"; string? src = t; var ok = await TryAsync(async () => { await System.Windows.Threading.Dispatcher.Yield(); r = work(); }); _outTitle.Text = ok ? title : "";
        if (!ok) return; _out.Replace(r); _outExt = ext; ((RadioButton)_tabs.Children[1]).IsChecked = true; if (ext != "txt") Hub.History.Add("json", title, r.Length > 20_000 ? r[..20_000] : r, ext);
    }
    private FrameworkElement OutPane()
    {
        _outTitle.VerticalAlignment = VerticalAlignment.Center; _outTitle.Margin = new(4, 0, 0, 0); var card = Ui.Card(_out, 0); card.ClipToBounds = true;
        return new DockPanel { Children = { new DockPanel { Margin = new(0, 8, 0, 0), Children = { Ui.Row(Ui.Button("Pasar al editor", () => _box.Replace(_out.Text)), Ui.Button("Guardar", () => SaveText("resultado." + _outExt, $"{_outExt.ToUpper()}|*.{_outExt}|Todos|*.*", _out.Text)), Ui.Button("Copiar", () => Hub.Publish(_out.Text), "Primary")).Dock(Dock.Right), _outTitle } }.Dock(Dock.Bottom), card } };
    }

    // ── Comparar dos documentos ───────────────────────────────────────────
    private FrameworkElement ComparePane()
    {
        var card = Ui.Card(_other, 0); card.ClipToBounds = true; OnFiles(card, f => Try(() => _other.Replace(FileConvert.ReadText(f[0])))); AutomationProperties.SetName(_diff, "Diferencias entre los dos JSON");
        _diff.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel><TextBlock FontFamily="{DynamicResource Mono}" FontSize="12"><Run Text="{Binding Path, Mode=OneWay}"/><Run Text="  "/><Run Text="{Binding Kind, Mode=OneWay}" Foreground="{DynamicResource Muted}"/></TextBlock><TextBlock Text="{Binding Before}" FontFamily="{DynamicResource Mono}" FontSize="12" TextTrimming="CharacterEllipsis" Foreground="{DynamicResource Danger}"/><TextBlock Text="{Binding After}" FontFamily="{DynamicResource Mono}" FontSize="12" TextTrimming="CharacterEllipsis" Foreground="{DynamicResource Good}"/></StackPanel></DataTemplate>""");
        _diff.SelectionChanged += (_, _) => { if (_diff.SelectedItem is JsonChange c) { if (_root?.All().FirstOrDefault(n => n.Path == c.Path) is { } n) { var l = _box.Document.GetLocation(n.Start); _box.Select(n.Start, n.End - n.Start); _box.ScrollTo(l.Line, l.Column); } } };
        var bar = new DockPanel { Margin = new(0, 6, 0, 6), Children = { Ui.Row(Ui.Button("Pegar B", () => { if (Hub.Clipboard.GetText() is { } t) _other.Replace(t); }), Ui.Button("Copiar diferencias", () => Hub.Publish(string.Join('\n', _diff.Items.Cast<JsonChange>().Select(c => $"{c.Kind}\t{c.Path}\t{c.Before}\t{c.After}")), "Diferencias copiadas"))).Dock(Dock.Right), _diffState } }; _diffState.VerticalAlignment = VerticalAlignment.Center;
        return new Grid { RowDefinitions = { new(), new() { Height = GridLength.Auto }, new() }, Children = { card, bar.At(0, 1), _diff.At(0, 2) } };
    }
    private async void Compare()
    {
        var t = _other.Text; if (t.Trim().Length == 0) { _diffState.Text = "Pega arriba el segundo JSON (B). El orden de las claves no cuenta."; _diff.ItemsSource = null; return; }
        if (_root is not { } a) { _diffState.Text = "El JSON de la izquierda (A) no es válido."; _diff.ItemsSource = null; return; }
        var (list, error) = await Task.Run(() => { try { return (JsonToolkit.Compare(a, JsonToolkit.Parse(t)), ""); } catch (JsonProblem p) { return (new List<JsonChange>(), "B no es válido: " + p.Message); } }); if (_root != a || _other.Text != t) return;
        _diff.ItemsSource = list; _diffState.Text = error.Length > 0 ? error : list.Count == 0 ? "Mismo contenido." : list.Count == 1 ? "1 diferencia" : $"{list.Count:N0} diferencias";
    }

    // ── Árbol ─────────────────────────────────────────────────────────────
    private sealed record Row(JNode Node, int Level, bool Open, string Path, bool Hit);
    private FrameworkElement TreePane()
    {
        AutomationProperties.SetName(_tree, "Árbol del JSON"); AutomationProperties.SetName(_search, "Buscar en el árbol"); _tree.ItemContainerStyle = new Style(typeof(ListBoxItem), (Style)FindResource(typeof(ListBoxItem))) { Setters = { new Setter(PaddingProperty, new Thickness(4, 1, 4, 1)), new Setter(MinHeightProperty, 24.0) } };
        var f = new FrameworkElementFactory(typeof(RowView)); f.SetBinding(RowView.RowProperty, new Binding()); _tree.ItemTemplate = new DataTemplate { VisualTree = f }; _search.TextChanged += (_, _) => _soonSearch();
        _tree.PreviewMouseLeftButtonDown += (_, e) => { if (Under(e.OriginalSource) is { } r && r.Node.IsContainer && e.GetPosition(_tree).X < 24 + r.Level * 16) { Toggle(r); e.Handled = true; } }; _tree.MouseDoubleClick += (_, e) => { if (Under(e.OriginalSource) is { } r) { if (r.Node.IsContainer) Toggle(r); else _ = EditAsync(r); } };
        _tree.SelectionChanged += (_, _) => { if (_tree.SelectedItem is Row r) { _info.Text = r.Path; if (_tree.IsKeyboardFocusWithin && r.Node.End <= _box.Document.TextLength) { var l = _box.Document.GetLocation(r.Node.Start); _box.Select(r.Node.Start, Math.Min(r.Node.End - r.Node.Start, 20_000)); _box.ScrollTo(l.Line, l.Column); } } };
        _tree.PreviewKeyDown += (_, e) =>
        {
            if (_tree.SelectedItem is not Row r) return; e.Handled = true;
            if (e.Key == Key.Right && r.Node.IsContainer && !r.Open || e.Key == Key.Left && r.Open) Toggle(r); else if (e.Key == Key.Left && r.Node.Parent is { } p) Pick(p.Path); else if (e.Key is Key.F2 or Key.Enter) _ = EditAsync(r); else if (e.Key == Key.Delete) Change(t => JsonEdit.Remove(t, r.Node)); else if (Ctrl(e, Key.C)) Hub.Publish(Value(r)); else if (Ctrl(e, Key.C, true)) Hub.Publish(r.Path, "Ruta copiada"); else e.Handled = false;
        };
        _tree.ContextMenu = new(); _tree.ContextMenuOpening += (_, e) => { e.Handled = true; if (Under(e.OriginalSource) is { } r) { _tree.SelectedItem = r; Menu(r).IsOpen = true; } };
        var bar = new DockPanel { Margin = new(0, 0, 0, 6), Children = { Ui.Row(Ui.Button("Expandir", () => All(true), "Quiet", "Expandir todo"), Ui.Button("Contraer", () => All(false), "Quiet", "Contraer todo")).Dock(Dock.Right), _search } }.Dock(Dock.Top);
        _info.Res(TextBlock.FontFamilyProperty, "Mono"); _info.TextTrimming = TextTrimming.CharacterEllipsis; _info.TextWrapping = TextWrapping.NoWrap; var foot = new DockPanel { Margin = new(4, 8, 0, 0), MinHeight = 28, Children = { Ui.Button("Copiar ruta", () => { if (_tree.SelectedItem is Row r) Hub.Publish(r.Path, "Ruta copiada"); }, "Quiet", "Ctrl+Mayús+C").Dock(Dock.Right), Ui.Button("Copiar valor", () => { if (_tree.SelectedItem is Row r) Hub.Publish(Value(r)); }, "Quiet", "Ctrl+C").Dock(Dock.Right), _info } }.Dock(Dock.Bottom);
        return new DockPanel { Children = { bar, foot, _tree } };
    }
    private static Row? Under(object o) { var d = o as DependencyObject; while (d is not null and not ListBoxItem) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return (d as ListBoxItem)?.DataContext as Row; }
    private static string Value(Row r) => r.Node.IsContainer ? JsonToolkit.Write(r.Node, false) : r.Node.Value;
    private void All(bool open) { _open.Clear(); _allOpen = open; if (!open) _open["$"] = true; Tree(); }
    private void Toggle(Row r) { _open[r.Path] = !r.Open; Tree(r.Path); }
    private void Tree(string? pick = null)
    {
        pick ??= (_tree.SelectedItem as Row)?.Path; var rows = new List<Row>(); var q = TextNormalizer.Fold(_search.Text.Trim()); HashSet<JNode>? hits = null, keep = null;
        if (_root is not null && q.Length > 0) { hits = [.. _root.All().Where(n => n.RawKey is not null && TextNormalizer.Fold(n.Key!).Contains(q) || !n.IsContainer && TextNormalizer.Fold(n.Value).Contains(q)).Take(2000)]; keep = []; foreach (var h in hits) for (var n = h; n is not null && keep.Add(n); n = n.Parent) { } }
        void Add(JNode n, int level, string path)
        {
            if (rows.Count > 200_000) return; if (keep is not null && !keep.Contains(n)) return; var open = n.IsContainer && (keep is not null ? n.Items.Any(keep.Contains) : _open.TryGetValue(path, out var o) ? o : _allOpen || level < 2 && (level == 0 || n.Items.Count <= 50)); rows.Add(new(n, level, open, path, hits?.Contains(n) == true));
            if (open) foreach (var i in n.Items) Add(i, level + 1, n.Kind == JKind.Array ? $"{path}[{i.Index}]" : i.Path);
        }
        if (_root is not null) Add(_root, 0, "$"); _tree.ItemsSource = rows; if (pick is not null) Pick(pick, rows); if (_root is null) _info.Text = _box.Document.TextLength == 0 ? "" : "Sin árbol hasta corregirlo"; else if (hits is not null) _info.Text = hits.Count == 0 ? "Sin resultados" : hits.Count == 1 ? "1 resultado" : $"{hits.Count:N0} resultados";
    }
    private void Pick(string path, List<Row>? rows = null) { rows ??= _tree.ItemsSource as List<Row>; if (rows?.FirstOrDefault(r => r.Path == path) is not { } r) return; var focus = _tree.IsKeyboardFocusWithin; _tree.SelectedItem = r; _tree.ScrollIntoView(r); if (focus) { _tree.UpdateLayout(); (_tree.ItemContainerGenerator.ContainerFromItem(r) as ListBoxItem)?.Focus(); } }
    private ContextMenu Menu(Row r)
    {
        var n = r.Node; var m = new ContextMenu { PlacementTarget = _tree, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint }; m.Items.Add(Ui.Item("Copiar valor", () => Hub.Publish(Value(r)), "Ctrl+C")); m.Items.Add(Ui.Item("Copiar ruta JSONPath", () => Hub.Publish(r.Path, "Ruta copiada"), "Ctrl+Mayús+C")); if (n.Key is { } k) m.Items.Add(Ui.Item("Copiar clave", () => Hub.Publish(k))); m.Items.Add(new Separator());
        m.Items.Add(Ui.Item("Editar valor…", () => _ = EditAsync(r), "F2")); if (n.RawKey is not null) m.Items.Add(Ui.Item("Cambiar nombre…", async () => { if (await PromptWindow.AskAsync("Nombre de la clave", n.Key!) is { } v && v != n.Key) Change(t => JsonEdit.Rename(t, n, v)); })); if (n.IsContainer) m.Items.Add(Ui.Item("Añadir dentro…", () => _ = AddAsync(n, r.Path))); if (n.Parent is { } p) { m.Items.Add(Ui.Item("Añadir al lado…", () => _ = AddAsync(p, p.Path))); m.Items.Add(Ui.Item("Eliminar", () => Change(t => JsonEdit.Remove(t, n)), "Supr")); }
        return m;
    }
    private async Task EditAsync(Row r) { var n = r.Node; var was = n.Kind == JKind.String && JsonToolkit.Validate(n.Value) is not null ? n.Value : n.IsContainer ? JsonToolkit.Write(n, false) : n.Raw; if (await PromptWindow.AskAsync(r.Path, was, "Texto, número, true, false, null o JSON", was.Contains('\n') || was.Length > 60) is { } v && v != was) Change(t => JsonEdit.SetValue(t, n, JsonToolkit.Literal(v))); }
    private async Task AddAsync(JNode box, string path) { string? key = null; if (box.Kind == JKind.Object && ((key = await PromptWindow.AskAsync("Clave nueva en " + path)) is null || key.Length == 0)) return; if (await PromptWindow.AskAsync(key is null ? "Valor nuevo en " + path : "Valor de " + key, "", "Texto, número, true, false, null o JSON") is not { } v) return; _open[path] = true; Change(t => JsonEdit.Add(t, box, key, JsonToolkit.Literal(v))); }
    /// <summary>Los cambios del árbol se escriben en el texto, así que Ctrl+Z también los deshace.</summary>
    private void Change(Func<string, string> edit) => Try(() => { var t = _box.Text; if (_root is null || JsonToolkit.Validate(t) is not null) throw new FormatException("Corrige antes el error del texto"); var after = edit(t); JsonToolkit.Parse(after); int a = 0, z = 0; while (a < t.Length && a < after.Length && t[a] == after[a]) a++; while (z < t.Length - a && z < after.Length - a && t[^(z + 1)] == after[^(z + 1)]) z++; _box.Document.Replace(a, t.Length - a - z, after[a..^z]); _ = ParseAsync(); });

    private sealed class RowView : TextBlock
    {
        public static readonly DependencyProperty RowProperty = DependencyProperty.Register("Row", typeof(object), typeof(RowView), new(null, (d, e) => ((RowView)d).Build(e.NewValue as Row)));
        public RowView() { FontSize = 12.5; TextTrimming = TextTrimming.CharacterEllipsis; this.Res(FontFamilyProperty, "Mono"); }
        private void Build(Row? r)
        {
            Inlines.Clear(); if (r is null) return; var n = r.Node; Margin = new(r.Level * 16, 0, 0, 0);
            void Add(string s, string brush, string? font = null, bool bold = false) { var x = new Run(s); x.SetResourceReference(TextElement.ForegroundProperty, brush); if (font is not null) { x.SetResourceReference(TextElement.FontFamilyProperty, font); x.FontSize = 9; } if (bold) x.FontWeight = FontWeights.Bold; Inlines.Add(x); }
            if (n.IsContainer && n.Items.Count > 0) Add(r.Open ? "\uE70D " : "\uE76C ", "Muted", "Icons"); else Add("  ", "Muted");
            var name = n.Key ?? (n.Parent is null ? "$" : $"[{n.Index}]"); Add(name, n.Key is null ? "Muted" : "SynKey", bold: r.Hit); Add(": ", "Muted");
            if (n.IsContainer) Add(n.Kind == JKind.Object ? $"{{{n.Items.Count}}}" : $"[{n.Items.Count}]", "Muted"); else Add(n.Raw.Length > 300 ? n.Raw[..300] + "…" : n.Raw, n.Kind switch { JKind.String => "SynString", JKind.Number => "SynNumber", _ => "SynWord" }, bold: r.Hit);
            AutomationProperties.SetName(this, $"{name}: {(n.IsContainer ? $"{n.Items.Count} elementos" : n.Value)}");
        }
    }
}
