using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickDock.App.Controls;
using QuickDock.App.Services;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App.Floating;

/// <summary>Lupa que acompaña al cursor. Se dibuja sin suavizar: cada cuadro es un píxel real.</summary>
public sealed class MagnifierWindow : Window
{
    private readonly Lens _lens = new();
    public MagnifierWindow()
    {
        Title = "Cuentagotas de QuickDock"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; AllowsTransparency = true; Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual; Content = _lens; UseLayoutRounding = true;
        SourceInitialized += (_, _) => { WindowChromeHelper.HideFromAltTab(Handle); WindowChromeHelper.NoActivate(Handle); };
    }
    private nint Handle => new WindowInteropHelper(this).Handle;
    public void Follow(ScreenSample s)
    {
        _lens.Set(s); var a = ScreenInfo.AreaAt(s.X, s.Y); new WindowInteropHelper(this).EnsureHandle();
        int w = (int)(Lens.W * a.Scale), h = (int)(Lens.H * a.Scale), gap = (int)(22 * a.Scale);
        var x = s.X + gap + w > a.Right ? s.X - gap - w : s.X + gap; var y = s.Y + gap + h > a.Bottom ? s.Y - gap - h : s.Y + gap;
        ScreenInfo.Move(Handle, x, y); if (!IsVisible) { Show(); ScreenInfo.Move(Handle, x, y); }
    }

    private sealed class Lens : FrameworkElement
    {
        private const int Cell = 12; public const double Side = ScreenPicker.Size * Cell, W = Side + 12, H = Side + 100;
        private ScreenSample _s = new(0, 0, ScreenPicker.Size, new int[ScreenPicker.Size * ScreenPicker.Size]);
        public Lens() { Width = W; Height = H; }
        public void Set(ScreenSample s) { _s = s; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            Brush bg = (Brush)FindResource("Bg"), line = (Brush)FindResource("Line"), text = (Brush)FindResource("Text"), muted = (Brush)FindResource("Muted"); var c = _s.Color; var fill = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            dc.DrawRoundedRectangle(bg, new Pen(line, 1), new(0.5, 0.5, W - 1, H - 1), 10, 10);
            dc.PushClip(new RectangleGeometry(new(6, 6, Side, Side), 6, 6));
            for (var i = 0; i < _s.Pixels.Length; i++) { var p = ScreenSample.Rgb(_s.Pixels[i]); dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(p.R, p.G, p.B)), null, new(6 + i % _s.Size * Cell, 6 + i / _s.Size * Cell, Cell, Cell)); }
            var grid = new Pen(new SolidColorBrush(Color.FromArgb(34, 128, 128, 128)), 1);
            for (var i = 1; i < _s.Size; i++) { dc.DrawLine(grid, new(6 + i * Cell + .5, 6), new(6 + i * Cell + .5, 6 + Side)); dc.DrawLine(grid, new(6, 6 + i * Cell + .5), new(6 + Side, 6 + i * Cell + .5)); }
            dc.Pop();
            var m = 6 + _s.Size / 2 * Cell; dc.DrawRectangle(null, new Pen(Brushes.Black, 3), new(m - 1, m - 1, Cell + 2, Cell + 2)); dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), new(m - 1, m - 1, Cell + 2, Cell + 2));
            var y = Side + 14; dc.DrawRoundedRectangle(fill, new Pen(line, 1), new(10, y, 26, 26), 5, 5);
            void T(string s, double x, double at, double size, Brush b, string font = "Mono", bool bold = false) => dc.DrawText(new(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource(font), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip), new(x, at));
            T(c.Hex, 44, y + 1, 16, text, bold: true); T(c.RgbText, 10, y + 31, 11, text); T(c.HslText, 10, y + 46, 11, text); T($"{_s.X}, {_s.Y}", 10, y + 63, 11, muted); T("Clic copia · Esc", 98, y + 63, 11, muted, "Ui");
        }
    }
}

/// <summary>Temporizador pequeño siempre visible. Se arrastra a cualquier sitio y no roba el foco al aparecer.</summary>
public sealed class FocusWindow : FloatingWindow
{
    private readonly FocusService _f; private readonly TextBlock _time = Ui.Text("", "Title"), _name = Ui.Text("", "Muted"); private readonly Button _play; private readonly ProgressLine _bar = new() { Height = 4, Margin = new(0, 8, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    protected override bool HideOnBlur => false;
    public FocusWindow(FocusService f) : base("Temporizador de enfoque", 236, 0)
    {
        _f = f; ShowActivated = false; _time.FontSize = 26; _time.FontFamily = (FontFamily)Application.Current.Resources["Display"];
        _play = Ui.Button("\uE768", f.Toggle, "IconButton", "Empezar o pausar"); var skip = Ui.Button("\uE893", f.Skip, "IconButton", "Saltar fase"); var open = Ui.Button("\uE8A7", () => Hub.OpenTool("focus"), "IconButton", "Abrir Enfoque"); var close = Ui.Button("\uE711", Hide, "IconButton", "Cerrar. El temporizador sigue");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Children = { _play, skip, open, close } }; foreach (Button b in buttons.Children) { b.Padding = new(5); b.MinWidth = 26; b.FontSize = 12; b.Focusable = false; }
        DockPanel.SetDock(buttons, Dock.Right); var body = new StackPanel { Margin = new(14, 10, 10, 12), Background = Brushes.Transparent, Children = { _name, new DockPanel { Children = { buttons, _time } }, _bar } }; _bar.Margin = new(0, 8, 4, 0);
        Body = body; body.MouseLeftButtonDown += (_, e) => { if (e.ButtonState != MouseButtonState.Pressed) return; DragMove(); var p = PointToScreen(new()); (_f.Settings.FloatX, _f.Settings.FloatY) = (p.X, p.Y); Hub.State.Set("focus.settings", _f.Settings); };
        SourceInitialized += (_, _) => WindowChromeHelper.NoActivate(Handle);
        _tick.Tick += (_, _) => Paint(); f.Changed += Paint; IsVisibleChanged += (_, _) => Paint();
    }
    public void Open()
    {
        new WindowInteropHelper(this).EnsureHandle(); var (mx, my) = ScreenInfo.Mouse(); var s = _f.Settings; var at = double.IsNaN(s.FloatX) ? (mx, my) : ((int)s.FloatX, (int)s.FloatY); var a = ScreenInfo.AreaAt(at.Item1, at.Item2);
        int w = (int)(236 * Hub.Settings.Scale * a.Scale), h = (int)(96 * Hub.Settings.Scale * a.Scale), m = (int)(14 * a.Scale); var (x, y) = double.IsNaN(s.FloatX) ? (a.Right - w - m, a.Top + m) : at;
        ScreenInfo.Move(Handle, Math.Clamp(x, a.Left, Math.Max(a.Left, a.Right - w)), Math.Clamp(y, a.Top, Math.Max(a.Top, a.Bottom - h))); Paint(); Show();
    }
    private void Paint()
    {
        if (!IsVisible) { _tick.Stop(); if (Handle != 0 && _time.Text.Length > 0) return; }
        if (_f.Running && IsVisible) _tick.Start(); else _tick.Stop();
        _time.Text = FocusService.Clock(_f.Shown); _name.Text = FocusService.Name(_f.Kind) + (_f.Started && !_f.Running ? " · en pausa" : ""); _play.Content = _f.Running ? "\uE769" : "\uE768"; _bar.Value = _f.Progress;
    }
    public override void Dismiss() => Hide();
}

public sealed class ProgressLine : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(ProgressLine), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        var r = ActualHeight / 2; dc.DrawRoundedRectangle((Brush)FindResource("Raised"), null, new(RenderSize), r, r);
        if (Value > 0) dc.DrawRoundedRectangle((Brush)FindResource("AccentFill"), null, new(0, 0, Math.Max(ActualHeight, ActualWidth * Math.Clamp(Value, 0, 1)), ActualHeight), r, r);
    }
}

/// <summary>Recordatorios que acaban de vencer, con lo que se puede hacer con ellos. No roba el foco.</summary>
public sealed class ReminderWindow : FloatingWindow
{
    private readonly List<long> _ids = []; private readonly StackPanel _list = new() { Margin = new(16, 12, 12, 14) };
    protected override bool HideOnBlur => false;
    public ReminderWindow() : base("Recordatorios de QuickDock", 360, 0)
    {
        ShowActivated = false; Body = new ScrollViewer { Content = _list, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; SourceInitialized += (_, _) => WindowChromeHelper.NoActivate(Handle);
        Hub.Reminders.Changed += () => Dispatcher.BeginInvoke(() => { if (IsVisible) Fill(); });
    }
    public void Show(IEnumerable<Reminder> due)
    {
        foreach (var r in due) if (!_ids.Contains(r.Id)) _ids.Insert(0, r.Id);
        Fill(); if (_ids.Count == 0) return;
        new WindowInteropHelper(this).EnsureHandle(); var (mx, my) = ScreenInfo.Mouse(); var a = ScreenInfo.AreaAt(mx, my); var m = (int)(14 * a.Scale); var arrives = !IsVisible;
        // Arriba: abajo a la derecha es el sitio de los avisos de Windows
        ScreenInfo.Move(Handle, a.Right - (int)(360 * Hub.Settings.Scale * a.Scale) - m, a.Top + m); base.Show(); UpdateLayout();
        SlideTo(a.Right - (int)(ActualWidth * a.Scale) - m, a.Top + m, arrives ? -(int)(40 * a.Scale) : 0, 520, Motion.Soft);
    }
    private void Fill()
    {
        _list.Children.Clear(); var live = _ids.Select(Hub.Reminders.Get).OfType<Reminder>().Where(r => r.DoneAt is null && r.Notified).ToList(); _ids.Clear(); _ids.AddRange(live.Select(r => r.Id));
        if (live.Count == 0) { Hide(); return; }
        foreach (var r in live)
        {
            var close = Ui.Button("\uE711", () => { _ids.Remove(r.Id); Fill(); }, "IconButton", "Cerrar. Queda como vencido"); DockPanel.SetDock(close, Dock.Right); close.VerticalAlignment = VerticalAlignment.Top;
            var text = Ui.Stack(Ui.Text(r.Title, "Heading"), Ui.Text(ReminderService.Describe(r.Effective) + (r.Repeats ? " · " + r.Repeat.Describe().ToLower() : ""), "Muted", new(0, 2, 0, 0))); if (r.Description.Length > 0) text.Children.Add(Ui.Text(r.Description, null, new(0, 6, 0, 0)));
            var later = Ui.Button("Posponer", () => { }); later.Click += (_, _) => SnoozeMenu(later, r);
            var row = Ui.Row(Ui.Button("Completar", () => Hub.Reminders.Complete(r), "Primary"), later); row.Margin = new(0, 10, 0, 0);
            if (_list.Children.Count > 0) _list.Children.Add(Ui.Rule(14, 12)); _list.Children.Add(new DockPanel { Children = { close, text } }); _list.Children.Add(row);
        }
    }
    public static void SnoozeMenu(FrameworkElement at, Reminder r)
    {
        var m = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; var now = DateTime.Now;
        foreach (var (t, d) in new[] { ("5 minutos", now.AddMinutes(5)), ("15 minutos", now.AddMinutes(15)), ("30 minutos", now.AddMinutes(30)), ("1 hora", now.AddHours(1)), ("Mañana a las 9", DateTime.Today.AddDays(1).AddHours(9)), ("En una semana", now.AddDays(7)) })
            m.Items.Add(Ui.Item(t, () => { Hub.Reminders.Snooze(r, d); Hub.Toast("Pospuesto: " + ReminderService.Describe(d).ToLower()); }, d.ToString("t")));
        m.IsOpen = true;
    }
    public override void Dismiss() { _ids.Clear(); Hide(); }
}
