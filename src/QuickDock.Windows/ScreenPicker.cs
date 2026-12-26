using System.Runtime.InteropServices;
using System.Windows.Threading;
using QuickDock.Core.Tools;

namespace QuickDock.Windows;

public readonly record struct ScreenSample(int X, int Y, int Size, int[] Pixels) { public Rgba Color => Rgb(Pixels[Pixels.Length / 2]); public static Rgba Rgb(int p) => new((byte)(p >> 16), (byte)(p >> 8), (byte)p); }

/// <summary>
/// Lee colores de cualquier punto de la pantalla en píxeles físicos, sea cual sea el monitor y su escala.
/// Mientras está activo retiene los clics y unas pocas teclas; las demás siguen su camino.
/// Vive en el hilo de la interfaz y solo mientras se usa.
/// </summary>
public sealed unsafe class ScreenPicker : IDisposable
{
    public const int Size = 15; // impar: el píxel del centro es el del cursor
    private readonly Proc _mouse, _keys; // campos: el recolector no puede llevárselos mientras Windows los llame
    private readonly DispatcherTimer _refresh = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly HashSet<uint> _held = [];
    private nint _hm, _hk; private int _x, _y; private bool _queued, _ending; private int _swallowUp;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;

    public event Action<ScreenSample>? Moved;
    /// <summary>true si se mantiene Mayús: seguir capturando.</summary>
    public event Action<ScreenSample, bool>? Picked;
    public event Action? Ended;
    public bool Active => _hm != 0;

    public ScreenPicker() { _mouse = OnMouse; _keys = OnKey; _refresh.Tick += (_, _) => Report(); }

    public bool Start()
    {
        if (Active) return true;
        _ending = false; _swallowUp = 0; _held.Clear(); (_x, _y) = ScreenInfo.Mouse(); var mod = Native.GetModuleHandleW(null);
        _hm = SetWindowsHookExW(14, _mouse, mod, 0); _hk = _hm == 0 ? 0 : SetWindowsHookExW(13, _keys, mod, 0);
        if (_hk == 0) { Stop(); return false; }
        _refresh.Start(); Report(); return true;
    }
    private void Stop()
    {
        _refresh.Stop(); if (_hm != 0) UnhookWindowsHookEx(_hm); if (_hk != 0) UnhookWindowsHookEx(_hk); var was = _hm != 0; _hm = _hk = 0; if (was) Ended?.Invoke();
    }
    public void Cancel() => Finish();
    /// <summary>Se suelta después de tragar el «levantar»: si no, la app de debajo recibiría medio clic.</summary>
    private void Finish() { _ending = true; if (_swallowUp == 0 && _held.Count == 0) _ui.BeginInvoke(Stop); }

    private void Report() { if (Active && !_ending) Moved?.Invoke(Capture(_x, _y)); }
    private void Pick(bool more) { var s = Capture(_x, _y); _ui.BeginInvoke(() => Picked?.Invoke(s, more)); if (!more) Finish(); }

    private nint OnMouse(int code, nint w, nint l)
    {
        if (code < 0) return CallNextHookEx(0, code, w, l);
        var p = *(Native.POINT*)l;
        switch ((int)w)
        {
            case 0x200: (_x, _y) = (p.X, p.Y); if (!_queued) { _queued = true; _ui.BeginInvoke(DispatcherPriority.Render, () => { _queued = false; Report(); }); } break;
            case 0x201: if (!_ending) { (_x, _y) = (p.X, p.Y); _swallowUp++; Pick((GetAsyncKeyState(0x10) & 0x8000) != 0); } return 1;
            case 0x204: if (!_ending) { _swallowUp++; Finish(); } return 1;
            case 0x202 or 0x205: if (_swallowUp > 0) _swallowUp--; if (_ending && _swallowUp == 0) _ui.BeginInvoke(Stop); return 1;
        }
        return CallNextHookEx(0, code, w, l);
    }
    private nint OnKey(int code, nint w, nint l)
    {
        if (code < 0) return CallNextHookEx(0, code, w, l);
        var vk = *(uint*)l; var down = (int)w is 0x100 or 0x104;
        if (vk is not (0x1B or 0x0D or 0x20 or 0x25 or 0x26 or 0x27 or 0x28)) return CallNextHookEx(0, code, w, l);
        if (!down) { if (!_held.Remove(vk)) return CallNextHookEx(0, code, w, l); if (_ending && _held.Count == 0 && _swallowUp == 0) _ui.BeginInvoke(Stop); return 1; }
        var first = _held.Add(vk); if (_ending) return 1; var shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
        if (vk == 0x1B) { if (first) Finish(); }
        else if (vk is 0x0D or 0x20) { if (first) Pick(shift); }
        else { var n = shift ? 10 : 1; SetCursorPos(_x + (vk == 0x25 ? -n : vk == 0x27 ? n : 0), _y + (vk == 0x26 ? -n : vk == 0x28 ? n : 0)); (_x, _y) = ScreenInfo.Mouse(); _ui.BeginInvoke(Report); }
        return 1;
    }

    /// <summary>Copia un cuadro de pantalla centrado en el punto. Lo que cae fuera de los monitores sale negro.</summary>
    public static ScreenSample Capture(int x, int y, int size = Size)
    {
        var px = new int[size * size]; var screen = GetDC(0); if (screen == 0) return new(x, y, size, px);
        var mem = CreateCompatibleDC(screen); var info = stackalloc int[11]; info[0] = 40; info[1] = size; info[2] = -size; info[3] = 1 | 32 << 16;
        void* bits; var bmp = CreateDIBSection(mem, info, 0, &bits, 0, 0);
        if (bmp != 0) { var old = SelectObject(mem, bmp); if (BitBlt(mem, 0, 0, size, size, screen, x - size / 2, y - size / 2, 0x00CC0020)) { GdiFlush(); new ReadOnlySpan<int>(bits, px.Length).CopyTo(px); } SelectObject(mem, old); Native.DeleteObject(bmp); }
        DeleteDC(mem); ReleaseDC(0, screen); return new(x, y, size, px);
    }
    public void Dispose() => Stop();

    private delegate nint Proc(int code, nint w, nint l);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, Proc p, nint mod, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint GetDC(nint h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, int* info, uint use, void** bits, nint section, uint off);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
