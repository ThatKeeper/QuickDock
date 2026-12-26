// Shots <carpeta> --movimiento: comprueba las animaciones muestreando valores a mitad y al final.
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDock.App;
using QuickDock.App.Controls;
using QuickDock.App.Services;
using QuickDock.App.Themes;
using QuickDock.Core.Models;

static class MotionCheck
{
    public static int Run(Hub hub, Action<int> pump, string dir)
    {
        var bad = 0;
        // Un valor animado solo existe a partir del primer fotograma: se anota en cada uno
        List<double> Frames(Func<double> read, int ms, Action act)
        {
            var seen = new List<double>(); EventHandler h = (_, _) => seen.Add(read());
            CompositionTarget.Rendering += h; act(); pump(ms); CompositionTarget.Rendering -= h;
            return seen;
        }
        static string Show(List<double> l) => string.Join(" ", l.Where((_, i) => i % Math.Max(1, l.Count / 10) == 0).Select(v => v.ToString("0.00")));
        void Is(string what, bool ok, string seen) { if (!ok) bad++; Console.WriteLine($"{(ok ? "bien " : "FALLA")} {what}: {seen}"); }
        void Level(AnimationLevel l) { hub.Settings.Animations = l; ThemeManager.Apply(hub.Settings); }
        static double X(FrameworkElement e) => ((TransformGroup)e.RenderTransform).Children.OfType<TranslateTransform>().Single().X;

        Level(AnimationLevel.Full);
        var box = new CheckBox { Content = "Prueba" };
        var w = new Window { Content = box, Width = 300, Height = 200, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
        w.Show(); pump(200);
        var knob = (FrameworkElement)box.Template.FindName("d", box); var fill = (FrameworkElement)box.Template.FindName("f", box);
        Is("reposo", X(knob) == 0 && fill.Opacity == 0, $"{X(knob):0.0} / {fill.Opacity:0.00}");
        var run = Frames(() => X(knob), 800, () => box.IsChecked = true);
        Is("avanza de 0 a 16 y rebota", run.Any(v => v is > 0 and < 16) && run.Max() is > 16 and < 19 && X(knob) == 16, Show(run));
        box.IsChecked = false; pump(800);
        // Se invierte en el primer fotograma intermedio
        double at = -1; EventHandler flip = null!;
        flip = (_, _) => { if (X(knob) is > 0 and < 16) { at = X(knob); CompositionTarget.Rendering -= flip; box.IsChecked = false; } };
        CompositionTarget.Rendering += flip;
        run = Frames(() => X(knob), 800, () => box.IsChecked = true);
        Is("interrumpir vuelve desde donde estaba", at > 0 && run.SkipWhile(v => v < at).Skip(1).Take(2).All(v => Math.Abs(v - at) < 9) && X(knob) == 0, $"en {at:0.0}: {Show(run)}");
        pump(700); Is("vuelve", X(knob) == 0 && fill.Opacity == 0, $"{X(knob):0.0} / {fill.Opacity:0.00}");
        Level(AnimationLevel.Reduced);
        var moved = false; run = Frames(() => { moved |= X(knob) != 16; return fill.Opacity; }, 400, () => box.IsChecked = true);
        Is("Reducidas: sin movimiento, con opacidad", !moved && run.Any(v => v is > 0 and < 1), Show(run));
        Level(AnimationLevel.None); box.IsChecked = false;
        Is("Ninguna: inmediato", X(knob) == 0 && fill.Opacity == 0, $"{X(knob):0.0} / {fill.Opacity:0.00}");
        w.Close();

        Level(AnimationLevel.Full);
        var m = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
        Strip(m, pump, Path.Combine(dir, "tira-abrir.png"), () => m.Show(), 0, 90, 180, 300, 450, 700);
        pump(1200);
        var marker = (NavMarker)typeof(MainWindow).GetField("_marker", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(m)!;
        var tall = 0.0; run = Frames(() => { tall = Math.Max(tall, marker.Bottom - marker.Top); return marker.Top; }, 1100, () => m.GoTo("Configuración"));
        Is("marca: viaja, se estira y llega", run.Any(v => v is > 1 and < 267) && tall > 60 && marker.Top == 267 && marker.Bottom == 303, $"alto máximo {tall:0}: {Show(run)}");
        m.GoTo("Inicio"); m.GoTo("Snippets"); m.GoTo("Inicio"); m.GoTo("Lanzador"); pump(1300);
        Is("cambios seguidos", marker.Top == 191 && marker.Bottom == 227, $"{marker.Top:0}–{marker.Bottom:0}");
        Strip(m, pump, Path.Combine(dir, "tira-pagina.png"), () => m.GoTo("Inicio"), 30, 100, 180, 280, 420, 700);
        Strip(m, pump, Path.Combine(dir, "tira-estadisticas.png"), () => m.GoTo("Estadísticas"), 60, 180, 300, 450, 650, 950);
        m.GoTo("Configuración/Apariencia"); pump(1000);
        Strip(m, pump, Path.Combine(dir, "tira-tema.png"), () => { hub.Settings.Theme = hub.Settings.Theme == QuickDock.Core.Models.ThemeMode.Light ? QuickDock.Core.Models.ThemeMode.Dark : QuickDock.Core.Models.ThemeMode.Light; ThemeManager.Apply(hub.Settings); }, 60, 200, 300, 400, 500, 900);
        m.GoTo("Portapapeles"); pump(1200);
        var list = Find<ListBox>(m).Last(l => l.Items.Count > 5); ListBoxItem It(int n) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(n);
        double Fill(ListBoxItem it) { var b = (FrameworkElement)it.Template.FindName("b", it); return b.RenderTransform is TransformGroup g ? g.Children.OfType<TranslateTransform>().Single().Y : 0; }
        list.SelectedIndex = 0; pump(600);
        run = Frames(() => Fill(It(2)), 600, () => list.SelectedIndex = 2);
        Is("la selección viaja entre filas", run.Any(v => v < -20) && Fill(It(2)) == 0, Show(run));
        var left = Find<FrameworkElement>(m).Count(e => e.CacheMode is not null);
        Is("no quedan texturas de animación", left == 0, left.ToString());
        m.Hide();
        return bad;
    }

    static IEnumerable<T> Find<T>(DependencyObject d) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; }
    }

    /// <summary>Fotografía la ventana en varios instantes y los pega en una imagen, para ver el movimiento.</summary>
    static void Strip(Window w, Action<int> pump, string path, Action act, params int[] at)
    {
        var shots = new List<(long Ms, BitmapSource Image)>(); var clock = System.Diagnostics.Stopwatch.StartNew(); act();
        foreach (var t in at)
        {
            var wait = t - (int)clock.ElapsedMilliseconds; if (wait > 0) pump(wait);
            var c = (FrameworkElement)w.Content; if (c.ActualWidth < 1) { pump(1); }
            var b = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32); var ms = clock.ElapsedMilliseconds; b.Render(c); shots.Add((ms, b));
        }
        const double k = 0.6; double W = shots[0].Image.PixelWidth * k, H = shots[0].Image.PixelHeight * k + 18;
        var v = new DrawingVisual(); using (var d = v.RenderOpen())
            for (var i = 0; i < shots.Count; i++)
            {
                var o = new Point(i % 3 * W, i / 3 * H); d.DrawRectangle(Brushes.Black, null, new(o, new Size(W, H))); d.DrawImage(shots[i].Image, new(o.X + 1, o.Y + 17, W - 2, H - 18));
                d.DrawText(new($"{shots[i].Ms} ms", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Segoe UI"), 12, Brushes.White, 1), new(o.X + 6, o.Y));
            }
        var r = new RenderTargetBitmap((int)(W * 3), (int)(H * ((shots.Count + 2) / 3)), 96, 96, PixelFormats.Pbgra32); r.Render(v);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using var f = File.Create(path); e.Save(f);
    }
}
