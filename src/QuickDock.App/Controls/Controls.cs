using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDock.Core.Models;
using QuickDock.App.Themes;

namespace QuickDock.App.Controls;

/// <summary>El motivo visual de QuickDock: atajos dibujados como teclas.</summary>
public sealed class KeyCaps : StackPanel
{
    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(nameof(Keys), typeof(string), typeof(KeyCaps),
        new PropertyMetadata("", (d, _) => ((KeyCaps)d).Build()));
    public string Keys { get => (string)GetValue(KeysProperty); set => SetValue(KeysProperty, value); }
    public KeyCaps() { Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; }
    public KeyCaps(string keys) : this() => Keys = keys;

    private void Build()
    {
        Children.Clear();
        AutomationProperties.SetName(this, Keys ?? "");
        foreach (var k in (Keys ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = new TextBlock { Text = Pretty(k.Trim()), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            t.SetResourceReference(TextBlock.FontFamilyProperty, "Ui");
            // Borde inferior más grueso: el canto de la tecla
            var b = new Border { Child = t, Padding = new(5, 1, 5, 1), MinWidth = 20, Margin = new(0, 0, 3, 0), CornerRadius = new(4), BorderThickness = new(1, 1, 1, 2) };
            b.SetResourceReference(Border.BackgroundProperty, "Raised");
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            Children.Add(b);
        }
    }
    private static string Pretty(string k) => k.ToLowerInvariant() switch
    {
        "space" => "Espacio", "shift" => "Mayús", "delete" => "Supr", "up" => "↑", "down" => "↓", "left" => "←", "right" => "→", "backspace" => "⌫", _ => k,
    };
}

/// <summary>Campo que graba un atajo. Retroceso lo borra.</summary>
public sealed class HotkeyBox : TextBox
{
    public event Action<string>? Changed;
    public HotkeyBox() { IsReadOnly = true; Tag = "Pulsa una combinación"; MinWidth = 170; SetResourceReference(StyleProperty, typeof(TextBox)); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift && key == Key.Tab) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.DeadCharProcessed) return;
        if (key is Key.Back or Key.Delete && mods == 0) { Set(""); return; }
        if (key == Key.Escape && mods == 0) { MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); return; }
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("Win");
        var name = key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(), >= Key.A and <= Key.Z or >= Key.F1 and <= Key.F24 => key.ToString(),
            Key.Return => "Enter", Key.Prior => "PageUp", Key.Next => "PageDown", Key.Space or Key.Tab or Key.Insert or Key.Home or Key.End or Key.Left or Key.Right or Key.Up or Key.Down or Key.Delete => key.ToString(),
            Key.Back => "Backspace", _ => null,
        };
        if (name is null) return;
        parts.Add(name);
        Set(string.Join('+', parts));
    }
    private void Set(string v) { Text = v; Changed?.Invoke(v); }
}

public sealed class ClipVm(Clip clip, Func<long, byte[]?> thumb) : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public Clip Clip => clip;
    private string _mark = "";
    public string Mark { get => _mark; set { if (_mark == value) return; _mark = value; PropertyChanged?.Invoke(this, new("Mark")); PropertyChanged?.Invoke(this, new("MarkVisible")); PropertyChanged?.Invoke(this, new("GlyphVisible")); PropertyChanged?.Invoke(this, new("SwatchVisible")); } }
    public string Quick { get; init; } = "";
    public bool Suggested { get; init; }
    public string Glyph => Glyphs(clip.Kind, clip.Sensitive);
    public static string Glyphs(ClipKind k, bool secret = false) => secret ? "\uE72E" : k switch
    {
        ClipKind.Code => "\uE943", ClipKind.Url => "\uE71B", ClipKind.Email => "\uE715", ClipKind.Number => "\uE8EF", ClipKind.Color => "\uE790", ClipKind.Image => "\uEB9F", ClipKind.Files => "\uE8B7", _ => "\uE8D2",
    };
    public string Preview => clip.Sensitive ? "Contenido sensible (cifrado)" : clip.Kind == ClipKind.Files
        ? string.Join(", ", clip.Text.Split('\n').Take(4).Select(System.IO.Path.GetFileName)) : Compact(clip.Text);
    /// <summary>Dos líneas útiles: sin sangría común ni líneas vacías.</summary>
    private static string Compact(string t)
    {
        var lines = t.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).Take(3).ToList();
        if (lines.Count == 0) return "";
        var indent = lines.Min(l => l.Length - l.TrimStart().Length);
        return string.Join('\n', lines.Select(l => l[indent..]).Select(l => l.Length > 300 ? l[..300] : l));
    }
    public string Meta
    {
        get
        {
            var p = new List<string>();
            if (Suggested) p.Add("Sueles pegarlo aquí");
            if (clip.SourceApp.Length > 0) p.Add(clip.SourceApp);
            p.Add(Ago(clip.CreatedAt));
            if (clip.Kind == ClipKind.Image) p.Add($"{clip.Width} × {clip.Height}");
            else if (clip.Kind == ClipKind.Files) p.Add(clip.Text.Count(c => c == '\n') + 1 is var n && n == 1 ? "1 archivo" : $"{n} archivos");
            else if (clip.Length > 80 && !clip.Sensitive) p.Add($"{clip.Length:N0} caracteres");
            if (clip.ExpiresAt is { } e) p.Add($"se borra a las {e:HH:mm}");
            if (clip.Tags.Count > 0) p.Add(string.Join(' ', clip.Tags.Select(t => "#" + t)));
            return string.Join("  ·  ", p);
        }
    }
    public static string Ago(DateTime d)
    {
        var s = DateTime.Now - d;
        return s.TotalSeconds < 45 ? "ahora" : s.TotalMinutes < 60 ? $"hace {Math.Max(1, (int)s.TotalMinutes)} min" : d.Date == DateTime.Today ? $"hoy, {d:HH:mm}"
            : d.Date == DateTime.Today.AddDays(-1) ? $"ayer, {d:HH:mm}" : d.ToString(d.Year == DateTime.Now.Year ? "d MMM, HH:mm" : "d MMM yyyy");
    }
    public string Badge => clip.SimilarCount > 1 ? $"{clip.SimilarCount} similares" : clip.CopyCount > 1 ? $"×{clip.CopyCount}" : "";
    public FontFamily Font => (FontFamily)Application.Current.Resources[clip.Kind is ClipKind.Code or ClipKind.Color ? "Mono" : "Ui"];
    public Brush? Swatch => clip.Kind == ClipKind.Color && ThemeManager.TryColor(clip.Text.Trim()) is { } c ? new SolidColorBrush(c) : null;
    public BitmapSource? Thumb => clip.Kind == ClipKind.Image && thumb(clip.Id) is { } b ? Load(b, 300) : null;
    public Visibility ImageVisible => Vis(clip.Kind == ClipKind.Image);
    public Visibility TextVisible => Vis(clip.Kind != ClipKind.Image);
    public Visibility FavVisible => Vis(clip.Favorite);
    public Visibility PinVisible => Vis(clip.Pinned);
    public Visibility MarkVisible => Vis(_mark != "");
    public Visibility SwatchVisible => Vis(_mark == "" && Swatch is not null);
    public Visibility GlyphVisible => Vis(_mark == "" && Swatch is null);
    public string AccessibleName => $"{(clip.Kind == ClipKind.Image ? "Imagen" : Preview)}. {Meta}{(clip.Favorite ? ". Favorito" : "")}{(clip.Pinned ? ". Fijado" : "")}";
    private static Visibility Vis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
    public static BitmapSource Load(byte[] data, int width = 0)
    {
        var i = new BitmapImage();
        i.BeginInit(); i.StreamSource = new System.IO.MemoryStream(data); i.CacheOption = BitmapCacheOption.OnLoad;
        if (width > 0 && data.Length > 40000) i.DecodePixelWidth = width;
        i.EndInit(); i.Freeze();
        return i;
    }
}

/// <summary>Barras de una sola serie con tooltip por barra. Sin leyenda: el título ya dice qué se mide.</summary>
public sealed class BarChart : FrameworkElement
{
    private IReadOnlyList<(string Label, string Full, int Value)> _data = [];
    private int _hover = -1;
    private readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Relative };
    public BarChart() { Height = 190; _tip.PlacementTarget = this; ThemeManager.Changed += InvalidateVisual; Unloaded += (_, _) => { ThemeManager.Changed -= InvalidateVisual; _tip.IsOpen = false; }; }

    private static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(BarChart), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly System.Windows.Media.Animation.IEasingFunction Linear = new System.Windows.Media.Animation.PowerEase { Power = 1 };

    public void SetData(IReadOnlyList<(string, string, int)> data)
    {
        _data = data; _hover = -1; InvalidateVisual();
        Motion.Play(this, GrowProperty, 0, 1, 900, Motion.Full, Linear);
        AutomationProperties.SetName(this, "Gráfico de barras. " + string.Join(", ", _data.Where(d => d.Value > 0).Select(d => $"{d.Full}: {d.Value}")));
    }

    private const double Left = 34, Bottom = 22, Top = 8;
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (_data.Count == 0) return;
        Brush accent = (Brush)FindResource("AccentFill"), muted = (Brush)FindResource("Muted"), line = (Brush)FindResource("Line");
        var max = Nice(Math.Max(1, _data.Max(d => d.Value)));
        var h = ActualHeight - Bottom - Top;
        foreach (var f in max >= 2 ? new[] { 0, 0.5, 1 } : [0, 1.0])
        {
            var y = Math.Round(Top + h * (1 - f)) + 0.5;
            dc.DrawLine(new Pen(line, 1), new(Left, y), new(ActualWidth, y));
            var t = Text(((int)(max * f)).ToString("N0"), muted);
            dc.DrawText(t, new(Left - 8 - t.Width, y - t.Height / 2));
        }
        var step = (ActualWidth - Left) / _data.Count;
        var w = Math.Min(24, Math.Max(2, step - 4));
        var every = Math.Max(1, (int)Math.Ceiling(46 / step));
        for (var i = 0; i < _data.Count; i++)
        {
            var x = Left + step * i + (step - w) / 2;
            if (_data[i].Value > 0)
            {
                var bh = Math.Max(2, h * _data[i].Value / max * Rise(i));
                var r = Math.Min(4, Math.Min(bh, w / 2));
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new(x, Top + h), true, true); c.LineTo(new(x, Top + h - bh + r), false, false);
                    c.ArcTo(new(x + r, Top + h - bh), new(r, r), 0, false, SweepDirection.Clockwise, false, false); c.LineTo(new(x + w - r, Top + h - bh), false, false);
                    c.ArcTo(new(x + w, Top + h - bh + r), new(r, r), 0, false, SweepDirection.Clockwise, false, false); c.LineTo(new(x + w, Top + h), false, false);
                }
                if (_hover >= 0 && _hover != i) dc.PushOpacity(0.45);
                dc.DrawGeometry(accent, null, g);
                if (_hover >= 0 && _hover != i) dc.Pop();
            }
            if ((_data.Count - 1 - i) % every == 0) { var t = Text(_data[i].Label, muted); dc.DrawText(t, new(Math.Clamp(x + w / 2 - t.Width / 2, 0, ActualWidth - t.Width), Top + h + 6)); }
        }
    }
    /// <summary>Cada barra sube un poco después que la anterior, con su propio muelle.</summary>
    private double Rise(int i) { var g = (double)GetValue(GrowProperty); return g >= 1 ? 1 : Motion.Lively.Ease(Math.Clamp((g - 0.45 * i / _data.Count) / 0.55, 0, 1)); }
    private static int Nice(int v)
    {
        if (v <= 2) return v;
        var p = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var m in new[] { 1, 2, 4, 5, 6, 8, 10 }) if (m * p >= v && (int)(m * p) % 2 == 0) return (int)(m * p);
        return v + v % 2;
    }
    private FormattedText Text(string s, Brush b) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("Ui"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        var i = p.X < Left || _data.Count == 0 ? -1 : Math.Min(_data.Count - 1, (int)((p.X - Left) / ((ActualWidth - Left) / _data.Count)));
        if (i != _hover) { _hover = i; InvalidateVisual(); }
        _tip.IsOpen = i >= 0;
        if (i < 0) return;
        _tip.Content = $"{_data[i].Full}: {_data[i].Value:N0}"; _tip.HorizontalOffset = p.X + 14; _tip.VerticalOffset = p.Y - 30;
    }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = -1; _tip.IsOpen = false; InvalidateVisual(); }
}

/// <summary>Atajos para construir interfaz en código sin repetir propiedades.</summary>
public static class Ui
{
    public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }
    public static TextBlock Text(string s, string? style = null, Thickness margin = default) { var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap }; if (margin != default) t.Margin = margin; return style is null ? t : t.Res(FrameworkElement.StyleProperty, style == "Muted" ? "MutedText" : style); }
    public static TextBlock Icon(string g, double size = 15) { var t = new TextBlock { Text = g }.Res(FrameworkElement.StyleProperty, "Icon"); t.FontSize = size; return t; }
    public static Button Button(string text, Action click, string? style = null, string? tip = null)
    {
        var b = new Button { Content = text, ToolTip = tip };
        if (style is not null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
        AutomationProperties.SetName(b, style == "IconButton" ? tip ?? "" : text);
        b.Click += (_, _) => click();
        return b;
    }
    public static StackPanel Row(params UIElement[] c) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) { if (x is FrameworkElement f && s.Children.Count > 0 && f.Margin == default) f.Margin = new(8, 0, 0, 0); if (x is TextBlock t) t.VerticalAlignment = VerticalAlignment.Center; s.Children.Add(x); } return s; }
    public static StackPanel Stack(params UIElement[] c) { var s = new StackPanel(); foreach (var x in c) s.Children.Add(x); return s; }
    public static Border Rule(double top = 0, double bottom = 0) => new Border { Height = 1, Margin = new(0, top, 0, bottom) }.Res(Border.BackgroundProperty, "Line");
    public static MenuItem Item(string text, Action click, string keys = "") { var m = new MenuItem { Header = text, InputGestureText = keys }; m.Click += (_, _) => click(); return m; }
    public static CheckBox Check(string text, bool on, Action<bool> set, string? tip = null) { var c = new CheckBox { Content = text, IsChecked = on, ToolTip = tip, Margin = new(0, 5, 0, 5) }; AutomationProperties.SetName(c, text); c.Click += (_, _) => set(c.IsChecked == true); return c; }
    public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> set, double width = double.NaN) { var c = new ComboBox { ItemsSource = items.ToList(), SelectedIndex = selected, Width = width }; c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) set(c.SelectedIndex); }; return c; }
    private static int _group;
    /// <summary>Opciones excluyentes en fila.</summary>
    public static WrapPanel Chips(IEnumerable<string> items, int selected, Action<int> set)
    {
        var p = new WrapPanel(); var g = "Chips" + _group++; var i = 0;
        foreach (var t in items) { var n = i++; var r = new RadioButton { Content = t, GroupName = g, IsChecked = n == selected }.Res(FrameworkElement.StyleProperty, "Chip"); r.Checked += (_, _) => set(n); p.Children.Add(r); }
        return p;
    }
    /// <summary>Botón que despliega acciones. Se construyen al abrir, así reflejan el estado del momento.</summary>
    public static Button Menu(string text, Func<IEnumerable<Control>> items, string? style = null, string? tip = null)
    {
        Button b = null!; b = Button(text, () => { var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, MaxHeight = 460 }; foreach (var i in items()) m.Items.Add(i); m.IsOpen = true; }, style, tip);
        if (style != "IconButton") { var a = Icon("\uE70D", 9); a.Margin = new(7, 2, 0, 0); var t = Text(text); b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { t, a } }; }
        return b;
    }
    public static Border Card(UIElement child, double pad = 14) => new Border { Child = child, Padding = new(pad) }.Res(Border.BackgroundProperty, "Surface").Res(Border.CornerRadiusProperty, "Radius");
    public static T At<T>(this T e, int col = 0, int row = 0, int cols = 1, int rows = 1) where T : UIElement { Grid.SetColumn(e, col); Grid.SetRow(e, row); Grid.SetColumnSpan(e, cols); Grid.SetRowSpan(e, rows); return e; }
    public static T Dock<T>(this T e, Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }
    public static T Gap<T>(this T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement { e.Margin = new(left, top, right, bottom); return e; }
    /// <summary>Barra invisible para repartir el ancho entre dos columnas.</summary>
    public static GridSplitter Splitter() { var s = new GridSplitter { Width = 14, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Focusable = false, Cursor = Cursors.SizeWE, ShowsPreview = false }; AutomationProperties.SetName(s, "Repartir el espacio"); return s; }
    /// <summary>Etiqueta visible enlazada al control para los lectores de pantalla.</summary>
    public static StackPanel Field(string label, FrameworkElement input, string? hint = null)
    {
        AutomationProperties.SetName(input, label);
        var s = Stack(Text(label, "FieldLabel"), input);
        if (hint is not null) s.Children.Add(Text(hint, "Muted", new(0, 4, 0, 0)));
        return s;
    }
}
