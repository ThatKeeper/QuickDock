using System.Text;

namespace QuickDock.Windows;

public static class WindowInfo
{
    public static nint Foreground => Native.GetForegroundWindow();
    public static uint ProcessId(nint h) { Native.GetWindowThreadProcessId(h, out var pid); return pid; }
    public static bool IsOwn(nint h) => ProcessId(h) == (uint)Environment.ProcessId;

    public static string Title(nint h)
    {
        var sb = new StringBuilder(512);
        Native.GetWindowTextW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Nombre del ejecutable sin extensión. Resuelve las apps de la Tienda, que viven dentro de ApplicationFrameHost.</summary>
    public static string AppName(nint h)
    {
        if (h == 0) return "";
        var pid = ProcessId(h);
        var name = ProcessName(pid);
        if (!name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return name;
        var found = name;
        Native.EnumChildWindows(h, (c, _) =>
        {
            var p = ProcessId(c);
            if (p == pid) return true;
            found = ProcessName(p);
            return false;
        }, 0);
        return found;
    }

    /// <summary>La ventana ajena que queda justo detrás: la última en la que se estuvo trabajando.</summary>
    public static nint Behind(nint h)
    {
        for (h = Native.GetWindow(h, 2); h != 0; h = Native.GetWindow(h, 2))
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || IsOwn(h) || (Native.GetWindowLongPtr(h, -20) & 0x08000088) != 0 || Title(h).Length == 0) continue; // ni herramientas, ni siempre visibles, ni las que no toman el foco
            if (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) continue; // apps de la Tienda suspendidas
            return ProcessName(ProcessId(h)) == "explorer" && Title(h) == "Program Manager" ? 0 : h;
        }
        return 0;
    }

    private static string ProcessName(uint pid)
    {
        var p = Native.OpenProcess(0x1000, false, pid);
        if (p == 0) return "";
        try
        {
            var sb = new StringBuilder(1024);
            var n = sb.Capacity;
            return Native.QueryFullProcessImageNameW(p, 0, sb, ref n) ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        }
        finally { Native.CloseHandle(p); }
    }

    private static readonly bool SelfElevated = Environment.IsPrivilegedProcess;

    /// <summary>Windows impide a una app normal escribir en una elevada (UIPI).</summary>
    public static bool IsOutOfReach(nint h)
    {
        if (SelfElevated || h == 0) return false;
        var p = Native.OpenProcess(0x1000, false, ProcessId(h));
        if (p == 0) return false;
        try
        {
            if (!Native.OpenProcessToken(p, 8, out var t)) return System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 5;
            try { return Native.GetTokenInformation(t, 20, out var elevated, 4, out _) && elevated != 0; }
            finally { Native.CloseHandle(t); }
        }
        finally { Native.CloseHandle(p); }
    }

    public static async Task<bool> ActivateAsync(nint h)
    {
        if (h == 0 || !Native.IsWindow(h)) return false;
        for (var i = 0; i < 25; i++)
        {
            if (Native.GetForegroundWindow() == h) { if (i > 0) await Task.Delay(60); /* la app aún debe devolver el foco a su campo */ return true; }
            if (i % 8 == 0) Force(h);
            await Task.Delay(15);
        }
        return false;
    }

    /// <summary>
    /// Windows solo cede el primer plano a quien recibió la última entrada. Tras un atajo ya lo somos; tras una expansión,
    /// no: una pulsación neutra propia cumple la condición.
    /// </summary>
    public static void BringToFront(nint h)
    {
        if (Native.SetForegroundWindow(h) && Native.GetForegroundWindow() == h) return;
        InputSender.Nudge();
        Force(h);
    }

    private static void Force(nint h)
    {
        if (Native.SetForegroundWindow(h) && Native.GetForegroundWindow() == h) return;
        var other = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        var me = Native.GetCurrentThreadId();
        Native.AttachThreadInput(me, other, true);
        Native.SetForegroundWindow(h);
        Native.AttachThreadInput(me, other, false);
    }
}

public readonly record struct ScreenArea(int Left, int Top, int Right, int Bottom, double Scale);

public static class ScreenInfo
{
    public static (int X, int Y) Mouse() { Native.GetCursorPos(out var p); return (p.X, p.Y); }

    /// <summary>Cursor de texto de la app activa, en píxeles. Muchas apps modernas no lo publican.</summary>
    public static (int X, int Y)? Caret()
    {
        var t = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        var g = new Native.GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.GUITHREADINFO>() };
        if (!Native.GetGUIThreadInfo(t, ref g) || g.hwndCaret == 0 || g.rcCaret.Bottom <= g.rcCaret.Top) return null;
        var p = new Native.POINT { X = g.rcCaret.Left, Y = g.rcCaret.Bottom };
        Native.ClientToScreen(g.hwndCaret, ref p);
        return (p.X, p.Y);
    }

    public static ScreenArea AreaAt(int x, int y)
    {
        var m = Native.MonitorFromPoint(new Native.POINT { X = x, Y = y }, 2);
        var i = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfoW(m, ref i);
        var dpi = Native.GetDpiForMonitor(m, 0, out var dx, out _) == 0 ? dx : 96;
        return new(i.rcWork.Left, i.rcWork.Top, i.rcWork.Right, i.rcWork.Bottom, dpi / 96.0);
    }

    public static void Move(nint h, int x, int y) => Native.SetWindowPos(h, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
}

public static class WindowChromeHelper
{
    public static bool SupportsAcrylic => Environment.OSVersion.Version.Build >= 22621;
    public static bool SupportsCorners => Environment.OSVersion.Version.Build >= 22000;

    /// <param name="corner">1 cuadrada, 2 redonda, 3 pequeña.</param>
    public static void Apply(nint h, bool dark, bool acrylic, int corner)
    {
        Set(h, 20, dark ? 1 : 0);
        if (SupportsCorners) Set(h, 33, corner);
        if (SupportsAcrylic) Set(h, 38, acrylic ? 3 : 1);
    }
    public static void HideFromAltTab(nint h) => Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x80);
    /// <summary>La ventana existe y se puede medir, pero Windows no la pinta: evita verla un instante donde no toca.</summary>
    public static void Cloak(nint h, bool on) => Set(h, 13, on ? 1 : 0);
    public static void NoActivate(nint h) => Native.SetWindowLongPtr(h, -20, Native.GetWindowLongPtr(h, -20) | 0x08000080);
    private static void Set(nint h, int a, int v) => Native.DwmSetWindowAttribute(h, a, ref v, 4);
}
