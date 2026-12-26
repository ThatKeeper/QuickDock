using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using QuickDock.App.Services;
using QuickDock.App.Themes;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App.Floating;

/// <summary>Base de todas las ventanas flotantes: marco, material, posición por monitor, animación y cierre al perder el foco.</summary>
public abstract class FloatingWindow : Window
{
    protected static Hub Hub => Hub.Current;
    private readonly double _w, _h;
    private readonly Border _root = new();
    private bool _busy;
    /// <summary>Un diálogo propio abierto encima no cuenta como perder el foco.</summary>
    protected bool KeepOpen { get; set; }
    protected virtual bool HideOnBlur => Hub.Settings.CloseOnFocusLoss;
    protected virtual PanelPosition Where => Hub.Settings.Position;

    /// <param name="height">0 = según contenido.</param>
    protected FloatingWindow(string title, double width, double height)
    {
        (_w, _h) = (width, height);
        Title = title;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true; SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        SetResourceReference(FontFamilyProperty, "Ui"); SetResourceReference(ForegroundProperty, "Text");
        FontSize = 13;
        Background = Brushes.Transparent;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new(-1), ResizeBorderThickness = new(0), UseAeroCaptionButtons = false });
        _root.SetResourceReference(Border.BackgroundProperty, "PanelBg");
        _root.SetResourceReference(LayoutTransformProperty, "UiScale");
        base.Content = _root;
        if (height == 0) SizeToContent = SizeToContent.Height;
        ThemeManager.Changed += Restyle;
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(Handle)!.CompositionTarget.BackgroundColor = Colors.Transparent;
            WindowChromeHelper.HideFromAltTab(Handle);
            Restyle();
        };
        Deactivated += (_, _) => { if (HideOnBlur && !KeepOpen && !_busy && IsVisible) Dismiss(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopSlide(); };
        // Una caja oculta que conserva el foco sigue animando su cursor y gasta CPU
        IsVisibleChanged += (_, _) => { if (!IsVisible && IsKeyboardFocusWithin) Keyboard.ClearFocus(); };
        Closed += (_, _) => { StopSlide(); ThemeManager.Changed -= Restyle; };
    }

    protected nint Handle => new WindowInteropHelper(this).Handle;
    protected UIElement Body { get => _root.Child; set => _root.Child = value; }

    private void Restyle()
    {
        var s = Hub.Settings;
        Width = _w * s.Scale;
        if (_h > 0) Height = _h * s.Scale;
        if (Handle != 0) WindowChromeHelper.Apply(Handle, ThemeManager.IsDark, s.Transparency && !SystemParameters.HighContrast, s.Corner switch { WindowCorner.Square => 1, WindowCorner.Small => 3, _ => 2 });
    }

    /// <summary>Crea la ventana y compila su plantilla fuera de pantalla para que la primera apertura no se note.</summary>
    public void Prewarm()
    {
        if (IsVisible || Handle != 0) return;
        _busy = true;
        ShowActivated = false; Left = -20000; Top = -20000;
        Show(); UpdateLayout(); Hide();
        ShowActivated = true;
        _busy = false;
    }

    protected void Present()
    {
        _busy = true;
        var (x, y, area) = Anchor();
        new WindowInteropHelper(this).EnsureHandle();
        ScreenInfo.Move(Handle, area.Left + 10, area.Top + 10); // primero al monitor de destino, para adoptar su DPI
        WindowChromeHelper.Cloak(Handle, true);
        try { Show(); UpdateLayout(); } catch { WindowChromeHelper.Cloak(Handle, false); throw; }
        int w = (int)(ActualWidth * area.Scale), h = (int)(ActualHeight * area.Scale), m = (int)(8 * area.Scale);
        if (y + h > area.Bottom - m && Where is PanelPosition.Caret or PanelPosition.Mouse) y = Math.Max(area.Top + m, y - h - (int)(34 * area.Scale));
        if (Where == PanelPosition.Center) { x = (area.Left + area.Right - w) / 2; y = area.Top + (area.Bottom - area.Top) / 5; }
        SlideTo(Math.Clamp(x, area.Left + m, Math.Max(area.Left + m, area.Right - w - m)), Math.Clamp(y, area.Top + m, Math.Max(area.Top + m, area.Bottom - h - m)), (int)(SlideFrom * area.Scale), 420, Controls.Motion.Soft);
        Wave();
        WindowChromeHelper.Cloak(Handle, false);
        Activate();
        if (WindowInfo.Foreground != Handle) WindowInfo.BringToFront(Handle);
        _busy = false;
    }

    private (int, int, ScreenArea) Anchor()
    {
        var p = ScreenInfo.Mouse();
        if (Where == PanelPosition.Caret && ScreenInfo.Caret() is { } c) p = (c.X, c.Y + 6);
        else if (Where == PanelPosition.Last && !double.IsNaN(Hub.Settings.LastX)) p = ((int)Hub.Settings.LastX, (int)Hub.Settings.LastY);
        return (p.Item1, p.Item2, ScreenInfo.AreaAt(p.Item1, p.Item2));
    }

    /// <summary>Distancia desde la que llega la ventana. Se mueve entera: el material acrílico lo pinta Windows y no sigue al contenido.</summary>
    protected virtual double SlideFrom => 26;
    /// <summary>Cómo entra el contenido. La ventana ya tiene el foco: se puede teclear desde el primer momento.</summary>
    protected virtual void Wave() => Controls.Motion.Cascade(_root, y: 16, spread: 0.3);

    private Action? _stopSlide;
    protected void StopSlide() { _stopSlide?.Invoke(); _stopSlide = null; }
    protected void SlideTo(int x, int y, int offset, int ms, System.Windows.Media.Animation.IEasingFunction ease, Action? done = null)
    {
        StopSlide();
        if (!Controls.Motion.Full || offset == 0) { ScreenInfo.Move(Handle, x, y); done?.Invoke(); return; }
        var last = y + offset; ScreenInfo.Move(Handle, x, last);
        _stopSlide = Controls.Motion.Tick(this, ms, k =>
        {
            var now = (int)Math.Round(y + offset * (1 - ease.Ease(k)));
            if (now != last && Handle != 0) ScreenInfo.Move(Handle, x, last = now);
        }, () => { _stopSlide = null; done?.Invoke(); });
    }

    /// <summary>Las ventanas que se reutilizan se ocultan; las de un solo uso se cierran.</summary>
    public virtual void Dismiss()
    {
        if (!IsVisible) return;
        if (WindowInfo.IsOwn(WindowInfo.Foreground) && Hub.Target != 0) WindowInfo.BringToFront(Hub.Target);
        Hide();
    }

    /// <summary>Arrastrar desde una zona vacía mueve la ventana y recuerda el sitio.</summary>
    protected void EnableDrag(UIElement zone) => zone.MouseLeftButtonDown += (_, e) =>
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        StopSlide(); DragMove();
        var p = PointToScreen(new Point());
        (Hub.Settings.LastX, Hub.Settings.LastY) = (p.X, p.Y);
        Hub.SaveSettings();
    };

    protected static FrameworkElement Footer(params (string Keys, string Text)[] hints)
    {
        var p = new WrapPanel { Margin = new(14, 8, 10, 6) };
        foreach (var (k, t) in hints)
        {
            var s = Controls.Ui.Row(new Controls.KeyCaps(k), Controls.Ui.Text(t, "Muted", new(2, 0, 0, 0)));
            s.Margin = new(0, 0, 14, 3);
            p.Children.Add(s);
        }
        return new StackPanel { Children = { Controls.Ui.Rule(), p } };
    }
}
