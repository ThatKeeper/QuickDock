using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using QuickDock.App.Themes;
using QuickDock.Core.Models;

namespace QuickDock.App.Controls;

/// <summary>Muelle amortiguado como curva: arranca con fuerza, se pasa un poco (según Damping) y se asienta.</summary>
public sealed class SpringEase : EasingFunctionBase
{
    public static readonly DependencyProperty DampingProperty = DependencyProperty.Register(nameof(Damping), typeof(double), typeof(SpringEase), new(0.8));
    public double Damping { get => (double)GetValue(DampingProperty); set => SetValue(DampingProperty, value); }
    public SpringEase() => EasingMode = EasingMode.EaseIn; // sin invertir la curva
    protected override Freezable CreateInstanceCore() => new SpringEase();
    protected override double EaseInCore(double t)
    {
        if (t >= 1) return 1;
        const double decay = 6.9; // a t = 1 queda un 0,1 % de recorrido
        var z = Damping; var wd = decay / z * Math.Sqrt(1 - z * z);
        return 1 - Math.Exp(-decay * t) * (Math.Cos(wd * t) + decay / wd * Math.Sin(wd * t));
    }
}

/// <summary>
/// El sistema de movimiento. Todo parte del valor que se ve en ese instante, así que se puede interrumpir.
/// Nada bloquea: el foco y el teclado responden desde el primer momento, aunque algo siga moviéndose.
/// «Reducidas» deja solo la opacidad; «Ninguna» quita todo.
/// </summary>
public static class Motion
{
    public static readonly IEasingFunction Out = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction InOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseInOut });
    /// <summary>Se asienta casi sin rebote: páginas, listas, paneles.</summary>
    public static readonly IEasingFunction Soft = Frozen(new SpringEase { Damping = 0.82 });
    /// <summary>Rebota de forma visible: interruptores, botones, avisos, logo.</summary>
    public static readonly IEasingFunction Lively = Frozen(new SpringEase { Damping = 0.58 });
    private static IEasingFunction Frozen(EasingFunctionBase e) { e.Freeze(); return e; }

    public static bool Full => ThemeManager.Animations == AnimationLevel.Full;
    public static bool Any => ThemeManager.Animations != AnimationLevel.None;
    private static bool Ready(FrameworkElement e) => e.IsLoaded && e.IsVisible;

    // ── Propiedades para plantillas ───────────────────────────────────────

    public static readonly DependencyProperty OpacityProperty = Register("Opacity", (e, v) => To(e, UIElement.OpacityProperty, v, 170, Any && Ready(e), Out));
    public static readonly DependencyProperty XProperty = Register("X", (e, v) => To(Transform(e).Move, TranslateTransform.XProperty, v, 520, Full && Ready(e), Lively));
    public static readonly DependencyProperty StretchProperty = Register("Stretch", (e, v) => To(Transform(e).Scale, ScaleTransform.ScaleXProperty, v, 420, Full && Ready(e), Lively));
    public static readonly DependencyProperty ScaleProperty = Register("Scale", (e, v) => ScaleTo(e, v, v));
    /// <summary>Hundirse al pulsar. Encoge unos píxeles fijos: un porcentaje exageraría en los botones anchos.</summary>
    public static readonly DependencyProperty PressProperty = Register("Press", (e, v) =>
    {
        if (v == 0 || e.ActualWidth < 1) ScaleTo(e, 1, 1);
        else ScaleTo(e, 1 - Math.Min(0.09, 7 / e.ActualWidth), 1 - Math.Min(0.09, 5 / e.ActualHeight));
    });
    private static void ScaleTo(FrameworkElement e, double x, double y)
    {
        var s = Transform(e).Scale; var on = Full && Ready(e); var down = x < s.ScaleX;
        To(s, ScaleTransform.ScaleXProperty, x, down ? 110 : 520, on, down ? Out : Lively); To(s, ScaleTransform.ScaleYProperty, y, down ? 110 : 520, on, down ? Out : Lively);
    }
    public static double GetOpacity(DependencyObject o) => (double)o.GetValue(OpacityProperty);
    public static void SetOpacity(DependencyObject o, double v) => o.SetValue(OpacityProperty, v);
    public static double GetX(DependencyObject o) => (double)o.GetValue(XProperty);
    public static void SetX(DependencyObject o, double v) => o.SetValue(XProperty, v);
    public static double GetStretch(DependencyObject o) => (double)o.GetValue(StretchProperty);
    public static void SetStretch(DependencyObject o, double v) => o.SetValue(StretchProperty, v);
    public static double GetScale(DependencyObject o) => (double)o.GetValue(ScaleProperty);
    public static void SetScale(DependencyObject o, double v) => o.SetValue(ScaleProperty, v);
    public static double GetPress(DependencyObject o) => (double)o.GetValue(PressProperty);
    public static void SetPress(DependencyObject o, double v) => o.SetValue(PressProperty, v);

    /// <summary>Desplegables y menús crecen desde su borde superior.</summary>
    public static readonly DependencyProperty DropProperty = DependencyProperty.RegisterAttached("Drop", typeof(bool), typeof(Motion), new(false, (d, _) =>
        ((FrameworkElement)d).Loaded += (s, _) => { var e = (FrameworkElement)s; e.RenderTransformOrigin = new(0.5, 0); In(e, y: -10, scale: 0.94, ms: 320, ease: Out); }));
    public static bool GetDrop(DependencyObject o) => (bool)o.GetValue(DropProperty);
    public static void SetDrop(DependencyObject o, bool v) => o.SetValue(DropProperty, v);

    // ── Selección que viaja ───────────────────────────────────────────────

    /// <summary>Va en el fondo de un elemento seleccionable: al seleccionarse, el fondo llega desde el que estaba seleccionado antes.</summary>
    public static readonly DependencyProperty SelectedProperty = DependencyProperty.RegisterAttached("Selected", typeof(bool), typeof(Motion), new(false, (d, e) =>
    {
        var fill = (FrameworkElement)d; var on = (bool)e.NewValue;
        fill.Opacity = on ? 1 : 0;
        if (!on) return;
        if (fill.TemplatedParent is RadioButton r) { if (r.IsLoaded) Glide(fill, r); else { RoutedEventHandler h = null!; h = (_, _) => { r.Loaded -= h; Glide(fill, r); }; r.Loaded += h; } }
        else if (fill.TemplatedParent is ListBoxItem item) Glide(fill, item);
    }));
    public static bool GetSelected(DependencyObject o) => (bool)o.GetValue(SelectedProperty);
    public static void SetSelected(DependencyObject o, bool v) => o.SetValue(SelectedProperty, v);

    private static readonly ConditionalWeakTable<DependencyObject, WeakReference<ListBoxItem>> LastItem = [];
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<string, Rect>> LastChip = [];

    private static void Glide(FrameworkElement fill, ListBoxItem item)
    {
        if (ItemsControl.ItemsControlFromItemContainer(item) is not { } list) return;
        var before = LastItem.TryGetValue(list, out var w) && w.TryGetTarget(out var p) ? p : null;
        LastItem.AddOrUpdate(list, new(item));
        Rest(fill);
        if (before is null || before == item || !Ready(item) || !item.IsArrangeValid || !Ready(before) || !before.IsDescendantOf(list)) return;
        var from = before.TransformToVisual(item).TransformBounds(new(before.RenderSize));
        if (Math.Abs(from.Y) < list.ActualHeight) Travel(fill, from, item.RenderSize, 380);
    }
    /// <summary>Los filtros recuerdan el sitio y no el control, porque algunas páginas los vuelven a crear al pulsarlos.</summary>
    private static void Glide(FrameworkElement fill, RadioButton chip)
    {
        if (Window.GetWindow(chip) is not { } win || VisualTreeHelper.GetParent(chip) is not UIElement panel || chip.ActualWidth < 1) return;
        var here = chip.TransformToAncestor(panel).TransformBounds(new(chip.RenderSize));
        var memory = LastChip.GetOrCreateValue(win); var known = memory.TryGetValue(chip.GroupName, out var from);
        memory[chip.GroupName] = here;
        Rest(fill);
        if (!known || from == here || !Ready(chip)) return;
        from.Offset(-here.X, -here.Y);
        Travel(fill, from, chip.RenderSize, 460);
    }
    private static void Rest(FrameworkElement fill) { var (s, m) = Transform(fill); foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) s.BeginAnimation(p, null); foreach (var p in new[] { TranslateTransform.XProperty, TranslateTransform.YProperty }) m.BeginAnimation(p, null); }
    private static void Travel(FrameworkElement fill, Rect from, Size to, int ms)
    {
        if (!Full) return;
        fill.RenderTransformOrigin = new(0, 0);
        var (s, m) = Transform(fill);
        Play(m, TranslateTransform.XProperty, from.X, 0, ms, true, Soft); Play(m, TranslateTransform.YProperty, from.Y, 0, ms, true, Soft);
        Play(s, ScaleTransform.ScaleXProperty, from.Width / to.Width, 1, ms, true, Soft); Play(s, ScaleTransform.ScaleYProperty, from.Height / to.Height, 1, ms, true, Soft);
    }

    // ── Entradas ──────────────────────────────────────────────────────────

    /// <summary>Aparición de una pieza: llega desde un lado mientras gana opacidad.</summary>
    public static void In(FrameworkElement e, double x = 0, double y = 0, double scale = 1, int delay = 0, int ms = 480, IEasingFunction? ease = null, bool fade = true)
    {
        if (!Any) return;
        // Sin tocar el valor propio: un botón desactivado vuelve a su 40 %
        if (fade) e.BeginAnimation(UIElement.OpacityProperty, Clock(0, (double)e.GetAnimationBaseValue(UIElement.OpacityProperty), 220, delay, Out));
        if (!Full) return;
        ease ??= Soft;
        var (s, m) = Transform(e);
        if (x != 0) Play(m, TranslateTransform.XProperty, x, 0, ms, true, ease, delay);
        if (scale != 1) { if (e.RenderTransformOrigin == default) e.RenderTransformOrigin = new(0.5, 0.5); Play(s, ScaleTransform.ScaleXProperty, scale, 1, ms, true, ease, delay); Play(s, ScaleTransform.ScaleYProperty, scale, 1, ms, true, ease, delay); }
        // El texto se ajusta al píxel y avanzaría a saltos: mientras se mueve se dibuja como una textura
        var cache = new BitmapCache(VisualTreeHelper.GetDpi(e).DpiScaleX); e.CacheMode = cache;
        Play(m, TranslateTransform.YProperty, y, 0, ms, true, ease, delay, () => { if (e.CacheMode == cache) e.CacheMode = null; });
    }

    /// <summary>Las piezas visibles de una vista entran como una ola, de arriba abajo y de izquierda a derecha.</summary>
    public static void Cascade(FrameworkElement root, double x = 0, double y = 22, double spread = 0.42, int delay = 0)
    {
        if (!Any || !root.IsVisible) return;
        root.UpdateLayout();
        var parts = new List<(FrameworkElement E, Rect At)>();
        Gather(root, root, 0, parts);
        foreach (var (e, at) in parts.OrderBy(p => p.At.Y).Take(70)) In(e, x, y, delay: delay + (int)Math.Clamp(at.Y * spread + at.X * 0.1, 0, 340), ms: 560);
    }
    private static void Gather(FrameworkElement root, DependencyObject d, int depth, List<(FrameworkElement, Rect)> parts)
    {
        if (d is not FrameworkElement { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 } e) return;
        var at = e == root ? new Rect(e.RenderSize) : e.TransformToAncestor(root).TransformBounds(new(e.RenderSize));
        if (at.Top > root.ActualHeight || at.Bottom < 0) return;
        var open = e switch
        {
            Panel p => depth < 3 && p.ActualHeight > 64 && p.Children.Count > 0 || p is VirtualizingStackPanel or StackPanel { IsItemsHost: true },
            Border b => b.Background is null, ListBox or ScrollViewer or UserControl or GroupItem or ItemsPresenter or ScrollContentPresenter => true,
            ContentPresenter => VisualTreeHelper.GetChildrenCount(e) == 1, _ => e == root,
        };
        if (!open) { parts.Add((e, at)); return; }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++) if (VisualTreeHelper.GetChild(e, i) is not System.Windows.Controls.Primitives.ScrollBar and var c) Gather(root, c, e is Panel { IsItemsHost: false } ? depth + 1 : depth, parts);
    }

    /// <summary>Una cifra cuenta hasta su valor.</summary>
    public static void Count(TextBlock t, double to, Func<double, string> show)
    {
        t.Text = show(to);
        if (!Full || to < 2) return;
        Tick(t, 700, k => t.Text = show(to * Out.Ease(k)));
    }

    /// <summary>Llama en cada fotograma con el avance de 0 a 1. Se detiene solo, también si la pieza deja de verse.</summary>
    public static Action Tick(FrameworkElement owner, int ms, Action<double> frame, Action? done = null)
    {
        var clock = Stopwatch.StartNew(); EventHandler h = null!;
        h = (_, _) =>
        {
            var k = owner.IsVisible || clock.ElapsedMilliseconds < 60 ? Math.Min(1, clock.Elapsed.TotalMilliseconds / ms) : 1;
            if (k >= 1) CompositionTarget.Rendering -= h;
            frame(k);
            if (k >= 1) done?.Invoke();
        };
        CompositionTarget.Rendering += h;
        return () => CompositionTarget.Rendering -= h;
    }

    // ── Base ──────────────────────────────────────────────────────────────

    public static void Play(IAnimatable o, DependencyProperty p, double from, double to, int ms, bool on, IEasingFunction? ease = null, int delay = 0, Action? done = null)
    {
        ((DependencyObject)o).SetValue(p, to);
        if (!on) { o.BeginAnimation(p, null); done?.Invoke(); return; }
        var a = Clock(from, to, ms, delay, ease ?? Out);
        if (done is not null) a.Completed += (_, _) => done();
        o.BeginAnimation(p, a);
    }
    private static AnimationTimeline Clock(double from, double to, int ms, int delay, IEasingFunction ease)
    {
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, Duration = TimeSpan.FromMilliseconds(delay + ms) };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero)); // durante la espera ya está en el origen
        if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(delay + ms), ease));
        return a;
    }
    /// <summary>Va al valor desde el que se vea ahora mismo.</summary>
    public static void To(IAnimatable o, DependencyProperty p, double to, int ms, bool on, IEasingFunction? ease = null, int delay = 0) => Play(o, p, (double)((DependencyObject)o).GetValue(p), to, ms, on, ease, delay);

    private static (ScaleTransform Scale, TranslateTransform Move) Transform(FrameworkElement e)
    {
        if (e.RenderTransform is TransformGroup { IsFrozen: false } g && g.Children is [ScaleTransform s, TranslateTransform t]) return (s, t);
        (s, t) = (new(), new());
        e.RenderTransform = new TransformGroup { Children = { s, t } };
        return (s, t);
    }
    // NaN de partida: así el primer valor de la plantilla siempre se aplica
    private static DependencyProperty Register(string name, Action<FrameworkElement, double> apply) =>
        DependencyProperty.RegisterAttached(name, typeof(double), typeof(Motion), new(double.NaN, (d, e) => { if (e.NewValue is double v && !double.IsNaN(v)) apply((FrameworkElement)d, v); }));
}

/// <summary>Marca de la sección actual. Sus dos bordes van por separado, así que se estira al salir y se recoge al llegar.</summary>
public sealed class NavMarker : FrameworkElement
{
    private static DependencyProperty Dp(string n, Type t, object? v) => DependencyProperty.Register(n, t, typeof(NavMarker), new FrameworkPropertyMetadata(v, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TopProperty = Dp("Top", typeof(double), 0.0), BottomProperty = Dp("Bottom", typeof(double), 0.0), FillProperty = Dp("Fill", typeof(Brush), null), BarProperty = Dp("Bar", typeof(Brush), null);
    public double Top => (double)GetValue(TopProperty);
    public double Bottom => (double)GetValue(BottomProperty);
    public NavMarker() { IsHitTestVisible = false; SetResourceReference(FillProperty, "AccentSoft"); SetResourceReference(BarProperty, "Accent"); }

    public void MoveTo(double top, double height, bool animate)
    {
        var down = top > Top;
        void Edge(DependencyProperty p, double to, bool leads) => Motion.To(this, p, to, leads ? 380 : 820, animate && Motion.Full, Motion.Soft);
        Edge(TopProperty, top, !down); Edge(BottomProperty, top + height, down);
    }
    protected override void OnRender(DrawingContext dc)
    {
        var h = Math.Max(0, Bottom - Top); if (h == 0) return;
        var r = TryFindResource("RadiusSmall") is CornerRadius c ? c.TopLeft : 5;
        dc.DrawRoundedRectangle((Brush?)GetValue(FillProperty), null, new(0, Top, ActualWidth, h), r, r);
        var bar = Math.Max(4, h - 20);
        dc.DrawRoundedRectangle((Brush?)GetValue(BarProperty), null, new(0, Top + (h - bar) / 2, 3, bar), 1.5, 1.5);
    }
}
