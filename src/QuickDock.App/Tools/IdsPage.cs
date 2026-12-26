using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

public sealed class IdState { public IdOptions Options { get; set; } = new(); public List<IdPreset> Presets { get; set; } = []; }
public sealed class IdPreset { public string Name { get; set; } = ""; public IdOptions Options { get; set; } = new(); }

/// <summary>Identificadores al azar en una pestaña y huellas de un contenido en la otra: no son lo mismo.</summary>
public sealed class IdsPage : ToolPage
{
    private static readonly string[] Kinds = ["UUID v4", "GUID", "Aleatorio", "Alfanumérico", "Numérico", "Token"];
    private readonly IdState _s = Hub.State.Get<IdState>("ids"); private IdOptions _o; private readonly StackPanel _config = new() { Width = 290 }; private readonly ListBox _list = new(); private readonly TextBlock _strength = Ui.Text("", "Muted", new(0, 10, 0, 0)), _count = Ui.Text("", "Muted"); private List<string> _ids = [];
    private readonly Grid _body = new(); private readonly TextBox _text = new TextBox { Height = 130, Tag = "Texto del que quieres la huella" }.Res(StyleProperty, "Area"); private readonly StackPanel _hashes = new(); private readonly TextBlock _file = Ui.Text("", "Muted"); private string? _path; private int _version; private CancellationTokenSource _cts = new(); private readonly ProgressBar _busy = new() { IsIndeterminate = true, Height = 3, Visibility = Visibility.Hidden };

    public IdsPage() : base("uuid")
    {
        _o = _s.Options; var tabs = Ui.Chips(["Generar", "Huella (hash)"], 0, i => { for (var n = 0; n < 2; n++) _body.Children[n].Visibility = n == i ? Visibility.Visible : Visibility.Collapsed; if (i == 1) Hash(); }); tabs.VerticalAlignment = VerticalAlignment.Center;
        _body.Children.Add(Generate()); _body.Children.Add(HashPane()); _body.Children[1].Visibility = Visibility.Collapsed; Content = new DockPanel { Children = { Head(tabs), _body } }; Config(); Run();
        PreviewKeyDown += (_, e) => { if (Ctrl(e, System.Windows.Input.Key.Enter)) { e.Handled = true; Run(); } };
    }

    private FrameworkElement Generate()
    {
        AutomationProperties.SetName(_list, "Identificadores generados"); _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><TextBlock Text="{Binding}" FontFamily="{DynamicResource Mono}" FontSize="13" TextTrimming="CharacterEllipsis" ToolTip="Clic para copiar"/></DataTemplate>""");
        _list.PreviewMouseLeftButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is string s) Copy(s); }; _list.KeyDown += (_, e) => { if ((e.Key == System.Windows.Input.Key.Enter || Ctrl(e, System.Windows.Input.Key.C)) && _list.SelectedItem is string s) Copy(s); };
        var bar = new DockPanel { Margin = new(0, 10, 0, 0), Children = { Ui.Row(Ui.Menu("Exportar", () => [Ui.Item("TXT…", () => SaveText("identificadores.txt", "Texto|*.txt", string.Join("\r\n", _ids))), Ui.Item("CSV…", () => SaveText("identificadores.csv", "CSV|*.csv", IdGenerator.Csv(_ids)))]), Ui.Button("Copiar todos", () => { if (_ids.Count > 0) { Hub.Publish(IdGenerator.Join(_ids, _o.Format), _ids.Count == 1 ? "Copiado" : $"{_ids.Count:N0} copiados", secret: _o.Kind == IdKind.Token); Remember(); } }), Ui.Button("Generar", Run, "Primary", "Ctrl+Enter")).Dock(Dock.Right), _count } }.Dock(Dock.Bottom); _count.VerticalAlignment = VerticalAlignment.Center;
        var results = new DockPanel { Margin = new(28, 0, 0, 0), Children = { bar, Ui.Card(_list, 6) } }; return new DockPanel { Children = { new ScrollViewer { Content = _config, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new(0, 0, 10, 0) }.Dock(Dock.Left), results } };
    }
    private void Copy(string s) { Hub.Publish(s, _o.Kind == IdKind.Token ? "Token copiado. No queda en el historial" : "Copiado: " + (s.Length > 44 ? s[..44] + "…" : s), secret: _o.Kind == IdKind.Token); Remember(s); }
    /// <summary>Un token es una credencial: no se guarda en ningún sitio.</summary>
    private void Remember(string? one = null) { if (_o.Kind != IdKind.Token) Hub.History.Add("ids", Kinds[(int)_o.Kind] + (one is null && _ids.Count > 1 ? $" × {_ids.Count}" : ""), one ?? _ids[0]); }

    private void Change(IdOptions o, bool rebuild = false) { _o = o; _s.Options = o; Hub.State.Set("ids", _s); if (rebuild) Config(); Run(); }
    private void Config()
    {
        _config.Children.Clear(); var fixedShape = _o.Kind is IdKind.Uuid or IdKind.Guid; _config.Children.Add(Ui.Field("Tipo", Ui.Combo(Kinds, (int)_o.Kind, k => Change(_o with { Kind = (IdKind)k, Length = (IdKind)k == IdKind.Token ? Math.Max(32, _o.Length) : _o.Length }, true))));
        TextBox Num(int v, int max, Action<int> set) { var t = new TextBox { Text = v.ToString() }; t.TextChanged += (_, _) => { if (int.TryParse(t.Text, out var n) && n >= 1 && n <= max) set(n); }; return t; }
        var count = Ui.Field($"Cantidad (hasta {IdGenerator.MaxCount:N0})", Num(_o.Count, IdGenerator.MaxCount, n => Change(_o with { Count = n }))); if (fixedShape) _config.Children.Add(count); else _config.Children.Add(new Grid { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { Ui.Field("Longitud", Num(_o.Length, IdGenerator.MaxLength, n => Change(_o with { Length = n }))), count.At(2) } });
        if (_o.Kind is IdKind.Random or IdKind.Token) { _config.Children.Add(Ui.Text("Caracteres", "FieldLabel")); _config.Children.Add(Ui.Check("Mayúsculas", _o.Upper, v => Change(_o with { Upper = v }))); _config.Children.Add(Ui.Check("Minúsculas", _o.Lower, v => Change(_o with { Lower = v }))); _config.Children.Add(Ui.Check("Números", _o.Digits, v => Change(_o with { Digits = v }))); _config.Children.Add(Ui.Check("Símbolos", _o.Symbols, v => Change(_o with { Symbols = v }))); }
        else if (_o.Kind == IdKind.Uuid) _config.Children.Add(Ui.Check("En mayúsculas", _o.Upper && !_o.Lower, v => Change(_o with { Upper = v, Lower = !v })));
        if (!fixedShape)
        {
            _config.Children.Add(Ui.Check("Sin caracteres que se confunden (0 O 1 l I)", _o.NoAmbiguous, v => Change(_o with { NoAmbiguous = v }))); var sep = new TextBox { Text = _o.Separator, Tag = "Ninguno", MaxLength = 3 }; sep.TextChanged += (_, _) => Change(_o with { Separator = sep.Text });
            _config.Children.Add(new Grid { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { Ui.Field("Separador", sep), Ui.Field("Cada", Num(_o.GroupSize, 64, n => Change(_o with { GroupSize = n }))).At(2) } });
        }
        _config.Children.Add(Ui.Field("Al copiar todos", Ui.Combo(["Uno por línea", "Entre comillas", "Lista JSON", "Separados por comas"], (int)_o.Format, f => Change(_o with { Format = (IdFormat)f })))); _config.Children.Add(_strength);
        _config.Children.Add(Ui.Rule(16, 12)); _config.Children.Add(new DockPanel { Children = { Ui.Button("Guardar esta", async () => { if (await PromptWindow.AskAsync("Nombre de la configuración", Kinds[(int)_o.Kind]) is { Length: > 0 } n) { _s.Presets.RemoveAll(p => p.Name == n); _s.Presets.Add(new() { Name = n, Options = _o }); Change(_o, true); } }, "Quiet").Dock(Dock.Right), Ui.Text("Configuraciones guardadas", "Muted", new(0, 7, 0, 0)) } });
        foreach (var p in _s.Presets) { var b = Ui.Button(p.Name, () => Change(p.Options, true), "Quiet"); b.HorizontalContentAlignment = HorizontalAlignment.Left; _config.Children.Add(new DockPanel { Children = { Ui.Button("\uE711", () => { _s.Presets.Remove(p); Change(_o, true); }, "IconButton", "Quitar " + p.Name).Dock(Dock.Right), b } }); }
    }
    private void Run()
    {
        try { _ids = IdGenerator.Generate(_o); } catch (FormatException e) { _ids = []; _strength.Text = e.Message; _strength.Res(TextBlock.ForegroundProperty, "Danger"); _list.ItemsSource = _ids; _count.Text = ""; return; }
        _list.ItemsSource = _ids; _count.Text = _ids.Count == 1 ? "1 generado" : $"{_ids.Count:N0} generados"; var bits = IdGenerator.Entropy(_o); _strength.Res(TextBlock.ForegroundProperty, "Muted");
        _strength.Text = $"{bits:0} bits de azar. " + (bits >= 110 ? "Imposible de adivinar en la práctica." : bits >= 80 ? "Muy difícil de adivinar." : bits >= 50 ? "Vale para identificar, no para proteger." : "Fácil de adivinar: no lo uses como clave.") + (_o.Kind == IdKind.Token ? " Los tokens no se guardan en ningún historial." : "");
    }

    // ── Huella ────────────────────────────────────────────────────────────
    private FrameworkElement HashPane()
    {
        AutomationProperties.SetName(_text, "Texto"); _text.TextChanged += (_, _) => { _path = null; _file.Text = ""; Hash(); };
        var p = new StackPanel { MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Stretch, Children = { Ui.Text("Una huella resume un contenido: el mismo texto da siempre la misma, y no se puede volver atrás. Sirve para comprobar que algo no ha cambiado, no para crear identificadores.", "Muted", new(0, 0, 0, 12)), _text, new DockPanel { Margin = new(0, 8, 0, 6), Children = { Ui.Button("Elegir un archivo", () => { if (PickFile("Todos|*.*") is { } f) FromFile(f); }).Dock(Dock.Left), _file.Gap(12, 7) } }, _busy, _hashes, Compare() } };
        var s = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; OnFiles(s, f => FromFile(f[0])); return s;
    }
    private readonly TextBox _expected = new() { Tag = "Pega aquí la huella esperada" }; private readonly TextBlock _match = Ui.Text(""); private readonly Dictionary<string, string> _now = [];
    private FrameworkElement Compare() { _expected.Res(FontFamilyProperty, "Mono"); _expected.TextChanged += (_, _) => Match(); return Ui.Stack(Ui.Field("Comprobar", _expected), _match.Gap(0, 6)); }
    private void Match() { var w = _expected.Text.Trim(); var hit = _now.FirstOrDefault(h => h.Value.Equals(w, StringComparison.OrdinalIgnoreCase)); _match.Text = w.Length == 0 || _now.Count == 0 ? "" : hit.Key is null ? "No coincide con ninguna de las huellas." : $"Coincide con {hit.Key}."; _match.Res(TextBlock.ForegroundProperty, hit.Key is null ? "Danger" : "Good"); }
    private void FromFile(string f) { if (Directory.Exists(f)) { Hub.Toast("Elige un archivo, no una carpeta"); return; } _text.Text = ""; _path = f; _file.Text = Path.GetFileName(f); Hash(); }
    private async void Hash()
    {
        var v = ++_version; _cts.Cancel(); var ct = (_cts = new()).Token; var text = _text.Text; var path = _path; _now.Clear(); if (text.Length == 0 && path is null) { _hashes.Children.Clear(); Match(); return; }
        if (path is not null) _busy.Visibility = Visibility.Visible; var r = new List<(string, string)>();
        await TryAsync(async () => { foreach (var n in Hashes.Names) { if (path is null) r.Add((n, await Task.Run(() => Hashes.Of(n, text), ct))); else { await using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, true); r.Add((n, await Task.Run(() => Hashes.OfAsync(n, s, ct), ct))); } } }); if (v != _version) return; _busy.Visibility = Visibility.Hidden; _hashes.Children.Clear();
        foreach (var (n, h) in r)
        {
            _now[n] = h; var t = new TextBox { Text = h, IsReadOnly = true, TextWrapping = TextWrapping.Wrap }.Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(t, n); _hashes.Children.Add(Ui.Text(n + (n == "MD5" ? " · solo por compatibilidad: se puede falsificar, no lo uses por seguridad" : ""), "FieldLabel")); _hashes.Children.Add(new DockPanel { Children = { Ui.Button("\uE8C8", () => Hub.Publish(h, n + " copiado"), "IconButton", "Copiar " + n).Dock(Dock.Right), t } });
        }
        Match();
    }
}
