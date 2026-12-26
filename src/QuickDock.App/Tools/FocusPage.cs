using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.Core.Models;

namespace QuickDock.App.Tools;

public sealed class FocusPage : ToolPage
{
    private readonly FocusService _f = Hub.Focus; private readonly Ring _ring = new() { Width = 290, Height = 290 }; private readonly ProgressLine _line = new() { Height = 8, Width = 380 }; private readonly TextBlock _time = Ui.Text("", "Title"), _phase = Ui.Text("", "Muted"), _dots = Ui.Text("", "Muted"); private readonly Button _go, _skip, _reset; private readonly WrapPanel _kinds; private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) }; private readonly StackPanel _side = new(); private readonly BarChart _week = new() { Height = 150 }; private readonly StackPanel _today = new(); private readonly TextBlock _sum = Ui.Text("", "Muted"); private bool _syncing;

    public FocusPage() : base("focus")
    {
        _time.FontSize = 58; _time.HorizontalAlignment = _phase.HorizontalAlignment = _dots.HorizontalAlignment = HorizontalAlignment.Center; _time.Res(TextBlock.FontFamilyProperty, "Display"); System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        _kinds = Ui.Chips(["Enfoque", "Descanso corto", "Descanso largo", "Tiempo libre"], (int)_f.Kind, k => { if (!_syncing) _f.Choose((FocusKind)k); }); _kinds.HorizontalAlignment = HorizontalAlignment.Center;
        _go = Ui.Button("", _f.Toggle, "Primary"); _go.MinWidth = 150; _go.Padding = new(20, 11, 20, 11); _go.FontSize = 15; _go.HorizontalContentAlignment = HorizontalAlignment.Center; _reset = Ui.Button("Reiniciar", _f.Reset, "Quiet"); _skip = Ui.Button("Saltar", _f.Skip, "Quiet", "Pasa a la fase siguiente");
        var dial = new Grid { Children = { _ring, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _phase, _time, _dots } } } }; var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { _kinds.Gap(0, 0, 0, 22), dial, _line.Gap(0, 22), Center(Ui.Row(_reset, _go, _skip)).Gap(0, 26) } };
        var right = new ScrollViewer { Width = 300, Content = _side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.Dock(Dock.Right); _side.Margin = new(0, 0, 12, 0); Side();
        Content = new DockPanel { Children = { Head(Ui.Button("Ventana flotante", _f.ToggleWindow, null, "Siempre visible, para seguir el tiempo mientras trabajas")), right, center } };
        _tick.Tick += (_, _) => Paint(); Loaded += (_, _) => { _f.Changed += Changed; Changed(); }; Unloaded += (_, _) => { _f.Changed -= Changed; _tick.Stop(); }; IsVisibleChanged += (_, _) => Changed();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && e.OriginalSource is not (TextBox or Button or CheckBox or RadioButton)) { e.Handled = true; _f.Toggle(); } };
    }
    public override void Enter(string? sub) { Focusable = true; Changed(); History(); }
    private static StackPanel Center(StackPanel p) { p.HorizontalAlignment = HorizontalAlignment.Center; return p; }
    private void Changed()
    {
        if (_f.Running && IsVisible) _tick.Start(); else _tick.Stop(); _syncing = true; ((RadioButton)_kinds.Children[(int)_f.Kind]).IsChecked = true; _syncing = false; _go.Content = _f.Running ? "Pausar" : _f.Started ? "Reanudar" : "Empezar"; AutomationProperties.SetName(_go, (string)_go.Content); _reset.IsEnabled = _f.Started; _skip.Visibility = _f.Kind == FocusKind.Free ? Visibility.Collapsed : Visibility.Visible;
        _ring.Visibility = _f.Settings.Linear ? Visibility.Hidden : Visibility.Visible; _ring.Height = _f.Settings.Linear ? 130 : 290; _line.Visibility = _f.Settings.Linear ? Visibility.Visible : Visibility.Collapsed; Paint(); if (!_f.Started) History();
    }
    private void Paint()
    {
        _time.Text = FocusService.Clock(_f.Shown); _time.FontSize = _time.Text.Length > 5 ? 44 : 58; _phase.Text = _f.Started && !_f.Running ? "En pausa" : FocusService.Name(_f.Kind); _ring.Value = _line.Value = _f.Progress; AutomationProperties.SetName(_time, $"{_phase.Text}, {_time.Text}"); var n = Math.Clamp(_f.Settings.Every, 1, 12); var left = _f.Done % n;
        _dots.Text = _f.Kind == FocusKind.Free ? "" : $"{(_f.Kind == FocusKind.LongBreak ? new string('●', n) : new string('●', left) + new string('○', n - left))}"; _dots.ToolTip = "Enfoques hasta el descanso largo";
    }

    private void Side()
    {
        var s = _f.Settings; TextBox Num(double v, double max, Action<double> set) { var t = new TextBox { Text = v.ToString("0.##") }; t.TextChanged += (_, _) => { if (double.TryParse(t.Text, out var n) && n > 0 && n <= max) { set(n); _f.SettingsChanged(); } }; return t; }
        static Grid Two(UIElement a, UIElement b) => new() { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { a, b.At(2) } };
        var options = new StackPanel { Visibility = Visibility.Collapsed, Children = { Two(Ui.Field("Enfoque (min)", Num(s.Focus, 600, v => s.Focus = v)), Ui.Field("Descanso corto", Num(s.Short, 600, v => s.Short = v))), Two(Ui.Field("Descanso largo", Num(s.Long, 600, v => s.Long = v)), Ui.Field("Largo cada", Num(s.Every, 12, v => s.Every = (int)Math.Max(1, v)))), new Border { Height = 8 },
            Ui.Check("Empezar los descansos solos", s.AutoBreak, v => { s.AutoBreak = v; _f.SettingsChanged(); }), Ui.Check("Empezar el enfoque solo", s.AutoFocus, v => { s.AutoFocus = v; _f.SettingsChanged(); }), Ui.Check("Avisar al terminar", s.Notify, v => { s.Notify = v; _f.SettingsChanged(); }), Ui.Check("Sonido", s.Sound, v => { s.Sound = v; _f.SettingsChanged(); }), Ui.Check("Barra en lugar de círculo", s.Linear, v => { s.Linear = v; _f.SettingsChanged(); }) } };
        Button b = null!; b = Ui.Button("Duraciones y avisos", () => { var on = options.Visibility != Visibility.Visible; options.Visibility = on ? Visibility.Visible : Visibility.Collapsed; b.Content = on ? "Ocultar ajustes" : "Duraciones y avisos"; if (on) Motion.Cascade(options, y: -14, spread: 0.4); }, "Quiet"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Padding = new(0, 4, 8, 4); b.Res(ForegroundProperty, "Accent");
        foreach (var e in new UIElement[] { Ui.Text("Últimos 7 días, en minutos", "Heading"), _sum.Gap(0, 4, 0, 10), _week, Ui.Text("Hoy", "Heading", new(0, 18, 0, 6)), _today, Ui.Rule(16, 8), b, options }) _side.Children.Add(e);
    }
    private void History()
    {
        var from = DateTime.Today.AddDays(-6); var all = Hub.FocusLog.Between(from, DateTime.Today.AddDays(1)); var work = all.Where(e => e.Kind is FocusKind.Focus or FocusKind.Free).ToList();
        _week.SetData([.. Enumerable.Range(0, 7).Select(i => { var d = from.AddDays(i); return (d.ToString("ddd"), d.ToString("dddd d MMM") + " (min)", (int)Math.Round(work.Where(e => e.Started.Date == d).Sum(e => e.Seconds) / 60.0)); })]);
        var total = work.Sum(e => e.Seconds) / 60; var done = all.Count(e => e.Kind == FocusKind.Focus && e.Completed); _sum.Text = total == 0 ? "Aún no hay sesiones." : $"{(total >= 60 ? $"{total / 60} h {total % 60} min" : $"{total} min")} concentrado, {(done == 1 ? "1 enfoque completo" : $"{done} enfoques completos")}, {work.GroupBy(e => e.Started.Date).Count()} de 7 días.";
        _today.Children.Clear(); var today = all.Where(e => e.Started.Date == DateTime.Today).ToList(); if (today.Count == 0) _today.Children.Add(Ui.Text("Sin sesiones todavía.", "Muted")); foreach (var e in today.Take(14)) _today.Children.Add(new DockPanel { Margin = new(0, 3, 0, 3), Children = { Ui.Text($"{Math.Max(1, e.Seconds / 60)} min{(e.Completed ? "" : " · a medias")}", "Muted").Dock(Dock.Right), Ui.Text($"{e.Started:t}  {FocusService.Name(e.Kind)}") } });
    }

    private sealed class Ring : FrameworkElement
    {
        private double _v; public double Value { get => _v; set { if (Math.Abs(_v - value) < 1e-6) return; _v = value; InvalidateVisual(); } }
        protected override void OnRender(DrawingContext dc)
        {
            var c = new Point(ActualWidth / 2, ActualHeight / 2); var r = Math.Min(c.X, c.Y) - 8; if (r <= 0) return; dc.DrawEllipse(null, new Pen((Brush)FindResource("Raised"), 10), c, r, r); if (_v <= 0) return; var pen = new Pen((Brush)FindResource("AccentFill"), 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; if (_v >= 0.9999) { dc.DrawEllipse(null, pen, c, r, r); return; }
            var a = _v * Math.Tau - Math.PI / 2; var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(new(c.X, c.Y - r), false, false); x.ArcTo(new(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)), new(r, r), 0, _v > 0.5, SweepDirection.Clockwise, true, false); } dc.DrawGeometry(null, pen, g);
        }
    }
}
