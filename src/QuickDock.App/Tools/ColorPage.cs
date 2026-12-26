using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Tools;

public sealed class ColorState { public string Current { get; set; } = "#2D6BE4"; public string Text { get; set; } = "#FFFFFF"; public string Back { get; set; } = "#2D6BE4"; public List<ColorSet> Palettes { get; set; } = []; }
public sealed class ColorSet { public string Name { get; set; } = ""; public List<string> Colors { get; set; } = []; }

public sealed class ColorPage : ToolPage
{
    private readonly ColorState _s = Hub.State.Get<ColorState>("color"); private double _h, _sat, _v; private byte _a = 255; private bool _busy;
    private readonly Field2D _field; private readonly Slider1D _hue, _alpha; private readonly Border _swatch = new() { Height = 74 }; private readonly TextBox[] _codes = new TextBox[4]; private readonly WrapPanel _recent = new(), _fav = new(); private readonly Action _save;
    private readonly StackPanel _palette = new(), _mine = new(); private int _kind; private List<Rgba>? _extracted; private readonly TextBox _ct = new(), _cb = new(); private readonly Border _sample = new() { Padding = new(18, 14, 18, 14) }; private readonly TextBlock _ratio = Ui.Text("", "Title"), _checks = Ui.Text(""); private readonly StackPanel _fix = Ui.Row(); private readonly WrapPanel _kinds;

    private Rgba Now => ColorMath.FromHsv(_h, _sat, _v) with { A = _a };

    public ColorPage() : base("color")
    {
        _save = Later(500, () => Hub.State.Set("color", _s));
        _field = new() { Height = 210 }; _hue = new(true) { Height = 18, Margin = new(0, 12, 0, 0) }; _alpha = new(false) { Height = 18, Margin = new(0, 10, 0, 0) }; AutomationProperties.SetName(_field, "Saturación y brillo"); AutomationProperties.SetName(_hue, "Tono"); AutomationProperties.SetName(_alpha, "Opacidad");
        _field.Moved += (x, y) => { _sat = x; _v = 1 - y; Paint(); }; _hue.Moved += x => { _h = x * 359.999; Paint(); }; _alpha.Moved += x => { _a = (byte)Math.Round(x * 255); Paint(); };
        foreach (FrameworkElement e in new FrameworkElement[] { _field, _hue, _alpha }) { e.MouseLeftButtonUp += (_, _) => Remember(); e.KeyUp += (_, k) => { if (k.Key is Key.Left or Key.Right or Key.Up or Key.Down) Remember(); }; }
        var pick = Ui.Button("Capturar de la pantalla", () => Hub.Eyedropper.Pick(), "Primary", "Cualquier píxel, también fuera de QuickDock. Clic captura, Mayús+clic captura varios, Esc sale"); pick.Content = Ui.Row(Ui.Icon("\uEF3C"), Ui.Text("Capturar de la pantalla")); pick.Margin = new(0, 14, 0, 0); pick.Padding = new(14, 9, 14, 9); pick.HorizontalAlignment = HorizontalAlignment.Stretch;
        _swatch.Res(Border.CornerRadiusProperty, "Radius"); var board = new Border { Child = _swatch, Background = Field2D.Checker }.Res(Border.CornerRadiusProperty, "Radius"); board.Margin = new(0, 0, 0, 10);
        var codes = new StackPanel(); foreach (var (n, i) in new[] { "HEX", "RGB", "HSL", "HSV" }.Select((n, i) => (n, i)))
        {
            var t = _codes[i] = new TextBox().Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(t, n); void Take() { if (ColorMath.Parse(t.Text) is { } c) { if (c != Now) { Set(c); Remember(); } } else Paint(); } t.LostKeyboardFocus += (_, _) => Take(); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Take(); t.SelectAll(); } };
            var l = Ui.Text(n, "Muted"); l.Width = 40; l.VerticalAlignment = VerticalAlignment.Center; codes.Children.Add(new DockPanel { Margin = new(0, 0, 0, 6), Children = { l, Ui.Button("\uE8C8", () => Hub.Publish(t.Text, "Copiado: " + t.Text), "IconButton", "Copiar " + n).Dock(Dock.Right), t } });
        }
        var left = new StackPanel { Width = 300, Children = { board, _field, _hue, _alpha, pick, codes.Gap(0, 14), Ui.Row(Ui.Button("Copiar todos", () => Hub.Publish(string.Join('\n', _codes.Select(c => c.Text)))), Ui.Button("Añadir a favoritos", AddFavorite)) } };

        _kinds = Ui.Chips([.. ColorMath.Harmonies, "De una imagen"], 0, k => { if (k == 5 && _extracted is null) { _ = Extract(null); } _kind = k; Palettes(); });
        var right = new StackPanel { Margin = new(28, 0, 12, 0), Children = { Ui.Text("Recientes", "Heading", new(0, 0, 0, 8)), _recent, Ui.Text("Favoritos", "Heading", new(0, 14, 0, 8)), _fav, Ui.Rule(18, 16), Ui.Text("Paletas a partir del color", "Heading", new(0, 0, 0, 8)), _kinds, _palette, _mine, Ui.Rule(18, 16), Contrast() } };
        var g = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { new ScrollViewer { Content = left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new(0, 0, 8, 0) }, new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.At(1) } };
        Content = new DockPanel { Children = { Head(Ui.Button("Pegar color", () => { if (ColorMath.Parse(Hub.Clipboard.GetText()) is { } c) { Set(c); Remember(); } else Hub.Toast("Lo copiado no es un color"); })), g } };
        OnFiles(g, f => _ = Extract(f[0])); Loaded += (_, _) => { Hub.History.Changed += Later; Hub.Eyedropper.Picked += Picked; Lists(); }; Unloaded += (_, _) => { Hub.History.Changed -= Later; Hub.Eyedropper.Picked -= Picked; };
        Set(ColorMath.Parse(_s.Current) ?? new(45, 107, 228));
    }
    public override void Enter(string? sub) { if (sub is not null && ColorMath.Parse(sub) is { } c) { Set(c); Remember(); } }
    private void Later(string tool) { if (tool == "color") Dispatcher.BeginInvoke(Lists); }
    private void Picked(Rgba c) => Set(c);

    private void Set(Rgba c) { var (h, s, v) = ColorMath.ToHsv(c); if (s > 0 && v > 0) _h = h; _sat = s; _v = v; _a = c.A; Paint(); }
    private void Paint()
    {
        if (_busy) return; _busy = true; var c = Now; _field.Show(_h, _sat, 1 - _v); _hue.Show(_h / 360, Colors.Transparent); _alpha.Show(_a / 255.0, Color.FromRgb(c.R, c.G, c.B)); _swatch.Background = Brush(c);
        foreach (var (t, v) in _codes.Zip(new[] { c.Hex, c.RgbText, c.HslText, c.HsvText })) if (!t.IsKeyboardFocused || ColorMath.Parse(t.Text) != c) t.Text = v; _s.Current = c.Hex; _save(); if (_kind is not (4 or 5)) Palettes(); _busy = false;
    }
    private void Remember() => Hub.History.Add("color", Now.Hex, Now.Hex);
    private void AddFavorite() { var id = Hub.History.Add("color", Now.Hex, Now.Hex); if (Hub.History.List("color", 5).FirstOrDefault(h => h.Output == Now.Hex) is { } e) Hub.History.SetFavorite(e, true); }
    private static SolidColorBrush Brush(Rgba c) { var b = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)); b.Freeze(); return b; }

    private Button Chip(string hex, Func<ContextMenu>? menu = null, double size = 30)
    {
        var c = ColorMath.Parse(hex) ?? default; var b = Ui.Button(hex, () => { Set(c); Hub.Publish(hex, "Copiado: " + hex); }, "Quiet", hex + "\nClic: usar y copiar"); b.Padding = new(2); b.Margin = new(0, 0, 4, 4); b.MinWidth = 0; b.MinHeight = 0; b.Content = new Border { Width = size, Height = size, Background = Brush(c), BorderThickness = new(1) }.Res(Border.CornerRadiusProperty, "RadiusSmall").Res(Border.BorderBrushProperty, "Line"); AutomationProperties.SetName(b, "Usar y copiar " + hex);
        if (menu is not null) { b.ContextMenu = new(); b.ContextMenuOpening += (_, e) => { e.Handled = true; var m = menu(); m.PlacementTarget = b; m.IsOpen = true; }; } return b;
    }
    private void Lists()
    {
        _recent.Children.Clear(); _fav.Children.Clear(); var all = Hub.History.List("color", 28);
        foreach (var e in all.Take(24)) _recent.Children.Add(Chip(e.Output, () => Menu(e))); if (all.Count == 0) _recent.Children.Add(Ui.Text("Los colores que captures o elijas aparecerán aquí.", "Muted")); else { var b = Ui.Button("\uE74D", () => Hub.History.Clear("color"), "IconButton", "Vaciar recientes. Los favoritos se quedan"); _recent.Children.Add(b); }
        var fav = Hub.History.List("color", 60, true); foreach (var e in fav) _fav.Children.Add(Chip(e.Output, () => Menu(e))); if (fav.Count == 0) _fav.Children.Add(Ui.Text("Clic derecho en un color para guardarlo.", "Muted"));
    }
    private static ContextMenu Menu(Core.Models.HistoryEntry e) { var m = new ContextMenu(); m.Items.Add(Ui.Item(e.Favorite ? "Quitar de favoritos" : "Añadir a favoritos", () => Hub.History.SetFavorite(e, !e.Favorite))); if (ColorMath.Parse(e.Output) is { } c) foreach (var t in new[] { c.RgbText, c.HslText }) m.Items.Add(Ui.Item("Copiar " + t, () => Hub.Publish(t))); m.Items.Add(Ui.Item("Quitar", () => Hub.History.Delete(e))); return m; }

    // ── Paletas ───────────────────────────────────────────────────────────
    private async Task Extract(string? file)
    {
        file ??= PickFile(Images.OpenFilter); if (file is null) { if (_extracted is null) ((RadioButton)_kinds.Children[0]).IsChecked = true; return; }
        await TryAsync(async () => { _extracted = await Task.Run(() => ColorMath.Extract(Images.Sample(File.ReadAllBytes(file)), 8)); _kind = 5; ((RadioButton)_kinds.Children[5]).IsChecked = true; Palettes(); });
    }
    private void Palettes()
    {
        _palette.Children.Clear(); var list = _kind == 5 ? _extracted ?? [] : ColorMath.Palette(ColorMath.Harmonies[_kind], Now with { A = 255 }); if (list.Count > 0) _palette.Children.Add(Strip([.. list.Select(c => c.Hex)], 64));
        var row = Ui.Row(Ui.Button("Guardar paleta", async () => { if (await PromptWindow.AskAsync("Nombre de la paleta", _kind == 5 ? "De una imagen" : ColorMath.Harmonies[_kind]) is { Length: > 0 } n) { _s.Palettes.Insert(0, new() { Name = n, Colors = [.. list.Select(c => c.Hex)] }); _save(); Mine(); } }), Ui.Button("Copiar", () => Hub.Publish(string.Join('\n', list.Select(c => c.Hex)))), Ui.Button("Copiar como CSS", () => Hub.Publish(Css("color", list.Select(c => c.Hex)))));
        if (_kind == 4) row.Children.Insert(0, Ui.Button("Otra", Palettes, "Primary")); if (_kind == 5) row.Children.Insert(0, Ui.Button("Otra imagen", () => _ = Extract(null))); foreach (Button b in row.Children) b.Margin = new(0, 0, 8, 0); row.Margin = new(0, 10, 0, 0); row.IsEnabled = list.Count > 0 || _kind == 5; _palette.Children.Add(row); if (_mine.Children.Count == 0) Mine();
    }
    private static string Css(string name, IEnumerable<string> c) => ":root {\n" + string.Concat(c.Select((h, i) => $"  --{name}-{i + 1}: {h.ToLowerInvariant()};\n")) + "}";
    private Grid Strip(List<string> colors, double height)
    {
        var g = new Grid { Height = height, Margin = new(0, 6, 0, 0) }; foreach (var (hex, i) in colors.Select((h, i) => (h, i)))
        {
            var c = ColorMath.Parse(hex) ?? default; g.ColumnDefinitions.Add(new()); var on = ColorMath.Contrast(new(255, 255, 255), c) > ColorMath.Contrast(new(0, 0, 0), c) ? Brushes.White : Brushes.Black; var b = new Button { Cursor = Cursors.Hand, ToolTip = "Usar y copiar " + hex, Template = Flat, Background = Brush(c), Foreground = on, Content = colors.Count <= 8 ? hex : "", FontSize = 11, Tag = new CornerRadius(i == 0 ? 6 : 0, i == colors.Count - 1 ? 6 : 0, i == colors.Count - 1 ? 6 : 0, i == 0 ? 6 : 0) }.Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(b, "Usar y copiar " + hex);
            b.Click += (_, _) => { Set(c); Remember(); Hub.Publish(hex, "Copiado: " + hex); }; g.Children.Add(b.At(i));
        }
        return g;
    }
    private static readonly ControlTemplate Flat = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Bottom" Margin="2,0,2,6"/></Border></ControlTemplate>""");
    private void Mine()
    {
        _mine.Children.Clear(); _mine.Children.Add(new DockPanel { Margin = new(0, 18, 0, 0), Children = { Ui.Button("Nueva", async () => { if (await PromptWindow.AskAsync("Nombre de la paleta") is { Length: > 0 } n) { _s.Palettes.Insert(0, new() { Name = n, Colors = [Now.Hex] }); _save(); Mine(); } }, "Quiet", "Empieza con el color actual").Dock(Dock.Right), Ui.Text("Mis paletas", "Heading", new(0, 5, 0, 0)) } });
        if (_s.Palettes.Count == 0) _mine.Children.Add(Ui.Text("Guarda una de arriba o crea la tuya color a color.", "Muted"));
        foreach (var p in _s.Palettes)
        {
            var more = Ui.Menu("", () => [Ui.Item("Añadir el color actual", () => { p.Colors.Add(Now.Hex); _save(); Mine(); }), .. p.Colors.Count > 1 ? new Control[] { Ui.Item("Quitar el último color", () => { p.Colors.RemoveAt(p.Colors.Count - 1); _save(); Mine(); }) } : [], Ui.Item("Copiar", () => Hub.Publish(string.Join('\n', p.Colors))), Ui.Item("Copiar como CSS", () => Hub.Publish(Css(Slug.Make(p.Name), p.Colors))), Ui.Item("Cambiar nombre", async () => { if (await PromptWindow.AskAsync("Nombre de la paleta", p.Name) is { Length: > 0 } n) { p.Name = n; _save(); Mine(); } }), new Separator(), Ui.Item("Eliminar", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{p.Name}»?", "No se puede deshacer.", "Eliminar")) { _s.Palettes.Remove(p); _save(); Mine(); } })], "IconButton", "Opciones de " + p.Name); more.Content = "\uE712";
            _mine.Children.Add(new DockPanel { Margin = new(0, 8, 0, 0), Children = { more.Dock(Dock.Right), Ui.Text(p.Name, "Muted", new(0, 8, 0, 0)) } }); _mine.Children.Add(Strip(p.Colors, 40));
        }
    }

    // ── Contraste ─────────────────────────────────────────────────────────
    private FrameworkElement Contrast()
    {
        FrameworkElement Side(string label, TextBox t, Action<string> set, string value)
        {
            t.Text = value; t.Res(FontFamilyProperty, "Mono"); t.TextChanged += (_, _) => { if (ColorMath.Parse(t.Text) is { } c) { set(c.Hex); _save(); Check(); } }; var use = Ui.Button("Usar actual", () => t.Text = Now.Hex, "Quiet"); var drop = Ui.Button("\uEF3C", () => Hub.Eyedropper.Pick(c => t.Text = c.Hex), "IconButton", "Capturar de la pantalla"); var f = Ui.Field(label, t); f.Children.Add(Ui.Row(use, drop)); return f;
        }
        var a = Side("Color del texto", _ct, v => _s.Text = v, _s.Text); var b = Side("Color del fondo", _cb, v => _s.Back = v, _s.Back); _sample.Res(Border.CornerRadiusProperty, "Radius"); _sample.Child = Ui.Stack(new TextBlock { Text = "Texto grande", FontSize = 24, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = "Un párrafo de tamaño normal para ver si se lee con comodidad.", FontSize = 14, TextWrapping = TextWrapping.Wrap }); Check();
        return Ui.Stack(Ui.Text("Contraste según WCAG 2", "Heading"), new Grid { ColumnDefinitions = { new(), new() { Width = new(16) }, new() }, Children = { a, b.At(2) } }, _sample.Gap(0, 10, 0, 10), new DockPanel { Children = { _ratio, _checks.Gap(18, 2) } }, _fix.Gap(0, 10));
    }
    private void Check()
    {
        if (ColorMath.Parse(_s.Text) is not { } t || ColorMath.Parse(_s.Back) is not { } b) return; b = b with { A = 255 }; var r = ColorMath.Contrast(t, b); _sample.Background = Brush(b); foreach (TextBlock x in ((StackPanel)_sample.Child).Children) x.Foreground = Brush(t);
        _ratio.Text = $"{Math.Floor(r * 100) / 100:0.##}:1"; _checks.Inlines.Clear(); foreach (var (n, need) in new[] { ("Texto normal AA", 4.5), ("Texto normal AAA", 7), ("Texto grande AA", 3), ("Texto grande AAA", 4.5) }) { var ok = r >= need; var run = new System.Windows.Documents.Run($"{(ok ? "✓" : "✕")}\u00A0{n.Replace(' ', '\u00A0')}    "); run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, ok ? "Good" : "Danger"); _checks.Inlines.Add(run); }
        _fix.Children.Clear(); if (r < 4.5) { if (ColorMath.Fix(t with { A = 255 }, b, 4.5) is { } f) { _fix.Children.Add(Ui.Text($"El tono más parecido que cumple AA es {f.Hex}.", "Muted")); _fix.Children.Add(Ui.Button("Aplicar", () => _ct.Text = f.Hex, "Quiet")); } else _fix.Children.Add(Ui.Text("Ningún tono de ese color cumple AA sobre este fondo. Cambia el fondo.", "Muted")); }
    }
}

/// <summary>Cuadro de saturación y brillo. Flechas para ajustar con el teclado.</summary>
public sealed class Field2D : FrameworkElement
{
    private double _hue, _x, _y; public event Action<double, double>? Moved;
    public static readonly Brush Checker = Board();
    private static Brush Board() { var g = new DrawingGroup(); using (var c = g.Open()) { c.DrawRectangle(Brushes.White, null, new(0, 0, 12, 12)); c.DrawRectangle(Brushes.LightGray, null, new(0, 0, 6, 6)); c.DrawRectangle(Brushes.LightGray, null, new(6, 6, 6, 6)); } var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new(0, 0, 12, 12), ViewportUnits = BrushMappingMode.Absolute }; b.Freeze(); return b; }
    public Field2D() { Focusable = true; Cursor = Cursors.Cross; SetResourceReference(FocusVisualStyleProperty, "FocusRing"); }
    public void Show(double hue, double x, double y) { (_hue, _x, _y) = (hue, x, y); InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        var r = new Rect(RenderSize); var h = ColorMath.FromHsv(_hue, 1, 1); dc.PushClip(new RectangleGeometry(r, 8, 8)); dc.DrawRectangle(new LinearGradientBrush(Colors.White, Color.FromRgb(h.R, h.G, h.B), 0), null, r); dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, r); dc.Pop();
        var p = new Point(_x * ActualWidth, _y * ActualHeight); dc.DrawEllipse(null, new Pen(Brushes.Black, 3.5), p, 7, 7); dc.DrawEllipse(null, new Pen(Brushes.White, 2), p, 7, 7);
    }
    private void Go(Point p) => Moved?.Invoke(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Go(e.GetPosition(this)); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Go(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnKeyDown(KeyEventArgs e) { var d = Keyboard.Modifiers == ModifierKeys.Shift ? 0.1 : 0.01; var (x, y) = e.Key switch { Key.Left => (-d, 0.0), Key.Right => (d, 0), Key.Up => (0, -d), Key.Down => (0, d), _ => (0, 0) }; if (x == 0 && y == 0) return; e.Handled = true; Moved?.Invoke(Math.Clamp(_x + x, 0, 1), Math.Clamp(_y + y, 0, 1)); }
}

/// <summary>Barra de tono o de opacidad.</summary>
public sealed class Slider1D : FrameworkElement
{
    private readonly bool _hue; private double _x; private Color _c; public event Action<double>? Moved;
    private static readonly Brush Rainbow = new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => { var c = ColorMath.FromHsv(i % 6 * 60, 1, 1); return new GradientStop(Color.FromRgb(c.R, c.G, c.B), i / 6.0); })), 0);
    public Slider1D(bool hue) { _hue = hue; Focusable = true; Cursor = Cursors.Hand; SetResourceReference(FocusVisualStyleProperty, "FocusRing"); }
    public void Show(double x, Color c) { _x = x; _c = c; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        var bar = new Rect(0, 3, ActualWidth, ActualHeight - 6); var r = bar.Height / 2; dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); if (!_hue) dc.DrawRoundedRectangle(Field2D.Checker, null, bar, r, r); dc.DrawRoundedRectangle(_hue ? Rainbow : new LinearGradientBrush(Color.FromArgb(0, _c.R, _c.G, _c.B), _c, 0), null, bar, r, r);
        var p = new Point(Math.Clamp(_x * ActualWidth, 8, ActualWidth - 8), ActualHeight / 2); dc.DrawEllipse(null, new Pen(Brushes.Black, 3.5), p, 7, 7); dc.DrawEllipse(null, new Pen(Brushes.White, 2.5), p, 7, 7);
    }
    private void Go(MouseEventArgs e) => Moved?.Invoke(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Go(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Go(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnKeyDown(KeyEventArgs e) { var d = (Keyboard.Modifiers == ModifierKeys.Shift ? 0.1 : 0.01) * (e.Key is Key.Left or Key.Down ? -1 : e.Key is Key.Right or Key.Up ? 1 : 0); if (d == 0) return; e.Handled = true; Moved?.Invoke(Math.Clamp(_x + d, 0, 1)); }
}
internal static class Slug { public static string Make(string s) { var r = string.Concat(TextNormalizer.Fold(s).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')).Trim('-'); return r.Length > 0 ? r : "color"; } }
