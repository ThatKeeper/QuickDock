using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using QuickDock.App.Controls;
using QuickDock.App.Pages;
using QuickDock.App.Services;
using QuickDock.App.Themes;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App;

public abstract class Page : UserControl
{
    protected static Hub Hub => Hub.Current;
    /// <summary>Se llama cada vez que la sección pasa a primer plano.</summary>
    public virtual void Enter(string? sub) { }
    /// <summary>false cancela el cambio de sección, por ejemplo si hay cambios sin guardar.</summary>
    public virtual Task<bool> LeaveAsync() => Task.FromResult(true);
    protected static FrameworkElement Header(string title, params UIElement[] actions)
    {
        var d = new DockPanel { Margin = new(0, 0, 0, 16), LastChildFill = false };
        d.Children.Add(Ui.Text(title, "Title"));
        var r = Ui.Row(actions); DockPanel.SetDock(r, Dock.Right); d.Children.Add(r);
        return d;
    }
}

public sealed class MainWindow : Window
{
    private static readonly (string Name, string Glyph, Func<Page> Make)[] Sections =
    [
        ("Inicio", "\uE80F", () => new HomePage()), ("Portapapeles", "\uE77F", () => new ClipsPage()), ("Snippets", "\uE8F1", () => new SnippetsPage()),
        ("Automatizaciones", "\uE945", () => new AutomationsPage()), ("Herramientas", "\uE8AC", () => new ToolsPage()), ("Lanzador", "\uE721", () => new LauncherPage()),
        ("Estadísticas", "\uE9D2", () => new StatsPage()), ("Configuración", "\uE713", () => new SettingsPage()),
    ];
    private readonly Page?[] _pages = new Page?[Sections.Length];
    private readonly RadioButton[] _nav = new RadioButton[Sections.Length];
    private readonly Border _host = new() { Padding = new(28, 8, 28, 20) };
    private readonly Border _root = new();
    private readonly System.Windows.Shapes.Path _logoRing = new() { Data = Geometry.Parse("M154.93 200H99A47 47 0 0 1 52 153V102A47 47 0 0 1 99 55H156A47 47 0 0 1 203 102V153A47 47 0 0 1 202.05 162.403L176 140V102A20 20 0 0 0 156 82H99A20 20 0 0 0 79 102V153A20 20 0 0 0 99 173H134Z") },
        _logoTail = new() { Data = Geometry.Parse("M120 132 L145.5 137.9 Q151 139.2 155.2 143 L216.5 198.2 Q218.6 200.6 215.4 200.6 H179.5 Q177.8 200.6 176.7 199.3 Z") };
    /// <summary>Marca de la sección actual: una sola pieza que se desliza entre secciones.</summary>
    private readonly NavMarker _marker = new();
    /// <summary>La página que se va, mientras se desvanece.</summary>
    private readonly Border _ghost = new() { Padding = new(28, 8, 28, 20), IsHitTestVisible = false };
    /// <summary>Foto de la ventana con los colores anteriores.</summary>
    private readonly Image _shot = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false, Stretch = Stretch.Fill };
    private readonly Grid _stage = new();
    private const double NavStep = 38;
    private int _current = -1;
    private bool _switching, _closing;

    public MainWindow()
    {
        Title = "QuickDock"; Width = 1080; Height = 740; MinWidth = 860; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        var frames = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri("pack://application:,,,/QuickDock;component/Assets/quickdock.ico"), 0, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
        Icon = frames.First(f => f.PixelWidth == 32);
        // Símbolo de marca\quickdock-simbolo-*.svg, encuadrado a su contorno
        var logo = new Viewbox { Width = 24, Height = 24, Child = new Grid { Margin = new(-52, -55, 0, 0), Children = { _logoRing, _logoTail } } };
        SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Text"); SetResourceReference(FontFamilyProperty, "Ui"); FontSize = 13;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 38, GlassFrameThickness = new(0, 0, 0, 1), ResizeBorderThickness = new(6), UseAeroCaptionButtons = false });

        var nav = new StackPanel { Margin = new(12, 0, 12, 12) };
        nav.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(10, 12, 0, 18), Children = { logo, Ui.Text("QuickDock", "Heading", new(10, 3, 0, 0)) } });
        var items = new StackPanel();
        nav.Children.Add(new Grid { Children = { _marker, items } });
        for (var i = 0; i < Sections.Length; i++)
        {
            var n = i;
            _nav[i] = new RadioButton { Content = Sections[i].Name, Tag = Sections[i].Glyph, GroupName = "Nav", ToolTip = $"Ctrl+{i + 1}" }.Res(StyleProperty, "Nav");
            _nav[i].Checked += (_, _) => { if (!_switching) _ = Go(n, null); };
            items.Children.Add(_nav[i]);
        }
        var side = new Border { Child = nav, Width = 208 }.Res(Border.BackgroundProperty, "SideBg");
        var caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Height = 38 };
        foreach (var (g, tip, act) in new (string, string, Action)[] { ("\uE921", "Minimizar", () => WindowState = WindowState.Minimized), ("\uE922", "Maximizar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("\uE8BB", "Cerrar", Close) })
        {
            var b = Ui.Button(g, act, "IconButton", tip); b.FontSize = 10; b.Width = 44; b.Focusable = false; WindowChrome.SetIsHitTestVisibleInChrome(b, true); caption.Children.Add(b);
        }
        DockPanel.SetDock(side, Dock.Left); DockPanel.SetDock(caption, Dock.Top);
        _root.Child = new DockPanel { Children = { side, caption, new Grid { ClipToBounds = true, Children = { _ghost, _host } } } };
        _root.SetResourceReference(LayoutTransformProperty, "UiScale");
        _stage.SetResourceReference(Panel.BackgroundProperty, "Bg"); _stage.Children.Add(_root); _stage.Children.Add(_shot);
        Content = _stage;
        StateChanged += (_, _) => _root.Margin = new(WindowState == WindowState.Maximized ? 7 : 0);
        SourceInitialized += (_, _) => Restyle();
        ThemeManager.Changed += Restyle; ThemeManager.Changing += Reveal;
        Closed += (_, _) => { ThemeManager.Changed -= Restyle; ThemeManager.Changing -= Reveal; };
        PreviewKeyDown += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is >= Key.D1 and <= Key.D8) { _nav[e.Key - Key.D1].IsChecked = true; e.Handled = true; } };
        Closing += async (_, e) =>
        {
            if (_closing || _current < 0) return;
            e.Cancel = true;
            await System.Windows.Threading.Dispatcher.Yield(); // Close() no puede llamarse dentro de Closing
            if (await _pages[_current]!.LeaveAsync()) { _closing = true; Close(); }
        };
        Loaded += (_, _) => { if (_current < 0) _nav[0].IsChecked = true; Arrive(); };
    }

    /// <summary>Una vez por ventana abierta: la Q gira hasta su sitio, sale su trazo y el menú entra detrás.</summary>
    private void Arrive()
    {
        if (!Motion.Any) return;
        var c = new Point(127.5, 127.5);
        ScaleTransform size = new(1, 1, c.X, c.Y); RotateTransform turn = new(0, c.X, c.Y); _logoRing.RenderTransform = new TransformGroup { Children = { size, turn } };
        var move = new TranslateTransform(); _logoTail.RenderTransform = move;
        Motion.Play(_logoRing, OpacityProperty, 0, 1, 200, true); Motion.Play(_logoTail, OpacityProperty, 0, 1, 160, true, delay: 260);
        if (!Motion.Full) return;
        Motion.Play(size, ScaleTransform.ScaleXProperty, 0.3, 1, 900, true, Motion.Lively); Motion.Play(size, ScaleTransform.ScaleYProperty, 0.3, 1, 900, true, Motion.Lively);
        Motion.Play(turn, RotateTransform.AngleProperty, -180, 0, 900, true, Motion.Soft);
        Motion.Play(move, TranslateTransform.XProperty, -70, 0, 800, true, Motion.Lively, 260); Motion.Play(move, TranslateTransform.YProperty, -64, 0, 800, true, Motion.Lively, 260);
        for (var i = 0; i < _nav.Length; i++) Motion.In(_nav[i], x: -26, delay: 60 + i * 34, ms: 620);
        Motion.In(_marker, x: -26, delay: 60 + Math.Max(0, _current) * 34, ms: 620);
    }

    /// <summary>Los colores nuevos se abren en círculo desde el ratón sobre una foto de los anteriores.</summary>
    private void Reveal()
    {
        if (!Motion.Full || !IsVisible || WindowState == WindowState.Minimized || _stage.ActualWidth < 1) return;
        var dpi = VisualTreeHelper.GetDpi(this); double w = _stage.ActualWidth, h = _stage.ActualHeight;
        var photo = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        photo.Render(_stage); photo.Freeze();
        var at = Mouse.GetPosition(_stage); if (at.X < 0 || at.Y < 0 || at.X > w || at.Y > h) at = new(w / 2, h / 2);
        var hole = new EllipseGeometry(at, 0, 0);
        _shot.Source = photo; _shot.Clip = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(new(-w * 2, -h * 2, w * 5, h * 5)), hole } }; _shot.Visibility = Visibility.Visible;
        var far = new[] { new Point(0, 0), new Point(w, 0), new Point(0, h), new Point(w, h) }.Max(p => (p - at).Length) + 2;
        Motion.Play(hole, EllipseGeometry.RadiusXProperty, 0, far, 650, true, Motion.InOut);
        Motion.Play(hole, EllipseGeometry.RadiusYProperty, 0, far, 650, true, Motion.InOut, 0, () => { if (_shot.Source == photo) { _shot.Visibility = Visibility.Collapsed; _shot.Source = null; _shot.Clip = null; } });
    }

    private void Restyle()
    {
        _logoRing.Fill = ThemeManager.IsDark ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1B, 0x18, 0x38));
        _logoTail.Fill = new SolidColorBrush(ThemeManager.IsDark ? Color.FromRgb(0xA6, 0x7C, 0xFF) : Color.FromRgb(0x6D, 0x35, 0xE8));
        var h = new WindowInteropHelper(this).Handle;
        if (h != 0) WindowChromeHelper.Apply(h, ThemeManager.IsDark, false, 2);
    }

    /// <param name="path">«Configuración/Atajos» abre una subsección.</param>
    public void GoTo(string path)
    {
        var p = path.Split('/', 2);
        var i = Array.FindIndex(Sections, s => s.Name == p[0]);
        if (i >= 0) _ = Go(i, p.Length > 1 ? p[1] : null);
    }

    private async Task Go(int i, string? sub)
    {
        if (i != _current)
        {
            if (_current >= 0 && !await _pages[_current]!.LeaveAsync()) { Check(_current); return; }
            var old = _current; _current = i;
            var page = _pages[i] ??= Sections[i].Make();
            _ghost.Child = null; // puede ser la misma página, si se vuelve antes de que termine de irse
            _marker.MoveTo(i * NavStep + 1, 36, old >= 0);
            if (old >= 0 && Motion.Any)
            {
                var gone = _host.Child; _host.Child = page;
                if (gone.IsKeyboardFocusWithin) Keyboard.ClearFocus();
                _ghost.Child = gone;
                Motion.Play(_ghost, OpacityProperty, 1, 0, 100, true, done: () => { if (_ghost.Child == gone) _ghost.Child = null; });
            }
            else _host.Child = page;
            Check(i);
            page.Enter(sub);
            // Hacia abajo en el menú, la página nueva llega desde abajo; hacia arriba, desde arriba
            Motion.Cascade(page, y: i > old ? 34 : -34, delay: old < 0 ? 140 : 30);
            return;
        }
        Check(i);
        _pages[i]!.Enter(sub);
    }
    private void Check(int i) { _switching = true; _nav[i].IsChecked = true; _switching = false; }
}
