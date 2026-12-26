using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickDock.App.Controls;

/// <summary>Rueda del ratón con inercia en toda la app. Cada giro suma recorrido y la vista lo alcanza frenando.</summary>
public static class SmoothScroll
{
    private sealed class State { public double Goal, Last; public bool Running; }
    private static readonly ConditionalWeakTable<ScrollViewer, State> States = [];

    public static void Enable() => EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(OnWheel));

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var v = (ScrollViewer)sender;
        // Las cajas de texto llevan su propio desplazamiento; en los extremos decide el comportamiento normal
        if (e.Handled || !Motion.Full || v.TemplatedParent is TextBoxBase || v.ScrollableHeight <= 0 || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        var s = States.GetOrCreateValue(v);
        if (!s.Running) s.Goal = s.Last = v.VerticalOffset;
        var lines = SystemParameters.WheelScrollLines;
        s.Goal = Math.Clamp(s.Goal - e.Delta / 120.0 * (lines < 0 ? v.ViewportHeight * 0.9 : lines * 30), 0, v.ScrollableHeight);
        if (s.Running || Math.Abs(s.Goal - v.VerticalOffset) < 0.5) return;
        s.Running = true;
        var clock = Stopwatch.StartNew(); EventHandler h = null!;
        h = (_, _) =>
        {
            var dt = Math.Min(0.05, clock.Elapsed.TotalSeconds); clock.Restart();
            // Si algo más movió la vista (teclado, barra), manda eso
            var foreign = Math.Abs(v.VerticalOffset - s.Last) > 1.5;
            var next = s.Last + (s.Goal - s.Last) * (1 - Math.Exp(-dt * 14));
            var end = Math.Abs(s.Goal - next) < 0.4;
            if (!foreign) { s.Last = Math.Min(end ? s.Goal : next, v.ScrollableHeight); v.ScrollToVerticalOffset(s.Last); v.UpdateLayout(); s.Last = v.VerticalOffset; }
            if (foreign || end || !v.IsVisible) { CompositionTarget.Rendering -= h; s.Running = false; }
        };
        CompositionTarget.Rendering += h;
    }
}
