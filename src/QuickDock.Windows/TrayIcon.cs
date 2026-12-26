using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace QuickDock.Windows;

/// <summary>Icono de bandeja sobre Shell_NotifyIcon, sin cargar WinForms. Los avisos salen como notificaciones de Windows.</summary>
public sealed class TrayIcon : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int cbSize; public nint hWnd; public uint uID, uFlags, uCallbackMessage; public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public nint hBalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint m, ref Data d);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint ExtractIconExW(string f, int i, nint[]? large, nint[]? small, uint n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint h);

    [DllImport("user32.dll")] private static extern nint CreateIconFromResourceEx(byte[] bits, uint size, bool icon, uint version, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowW(string c, string? t);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint h);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int i, uint dpi);

    private const int Callback = 0x8001;
    private readonly HwndSource _src;
    private readonly uint _created = RegisterWindowMessageW("TaskbarCreated");
    private readonly nint _app; // icono del ejecutable, para los avisos
    private readonly Func<byte[]> _image;
    private nint _icon;
    private string _tip;

    public event Action? Clicked;
    public event Action? MenuRequested;
    public event Action? BalloonClicked;

    /// <param name="image">Archivo .ico que toca ahora; se vuelve a pedir al cambiar el tema o reiniciarse la barra.</param>
    public TrayIcon(string tip, Func<byte[]> image)
    {
        _tip = tip; _image = image;
        var small = new nint[1];
        ExtractIconExW(Environment.ProcessPath!, 0, null, small, 1);
        _app = small[0];
        _icon = Load();
        // Ventana normal oculta, no de mensajes: así recibe TaskbarCreated si el Explorador se reinicia
        _src = new HwndSource(new HwndSourceParameters("QuickDock.Tray") { WindowStyle = 0, Width = 0, Height = 0 });
        _src.AddHook((nint h, int msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == _created) { Swap(); Add(); }
            if (msg != Callback) return 0;
            handled = true;
            switch ((int)l & 0xFFFF)
            {
                case 0x202: Clicked?.Invoke(); break;
                case 0x205: MenuRequested?.Invoke(); break;
                case 0x405: BalloonClicked?.Invoke(); break;
            }
            return 0;
        });
        Add();
    }

    /// <summary>Usa el tamaño exacto que pide la barra de tareas, para que Windows no lo reescale.</summary>
    private nint Load()
    {
        var ico = _image();
        var bar = FindWindowW("Shell_TrayWnd", null);
        var dpi = bar == 0 ? 96 : GetDpiForWindow(bar);
        var want = GetSystemMetricsForDpi(49, dpi == 0 ? 96 : dpi);
        var best = Enumerable.Range(0, BitConverter.ToUInt16(ico, 4)).Select(i => 6 + i * 16)
            .Select(o => (Size: ico[o] == 0 ? 256 : ico[o], Length: BitConverter.ToInt32(ico, o + 8), Offset: BitConverter.ToInt32(ico, o + 12)))
            .OrderBy(e => e.Size < want).ThenBy(e => Math.Abs(e.Size - want)).First();
        return CreateIconFromResourceEx(ico.AsSpan(best.Offset, best.Length).ToArray(), (uint)best.Length, true, 0x30000, want, want, 0);
    }
    private void Swap() { var old = _icon; if (Load() is var n and not 0) { _icon = n; DestroyIcon(old); } }
    public void RefreshIcon() { var old = _icon; if (Load() is not (var n and not 0)) return; _icon = n; var d = New(); d.uFlags = 2; d.hIcon = n; Shell_NotifyIconW(1, ref d); DestroyIcon(old); }

    public nint Handle => _src.Handle;
    private Data New() => new() { cbSize = Marshal.SizeOf<Data>(), hWnd = _src.Handle, uID = 1, szTip = _tip, szInfo = "", szInfoTitle = "" };
    private void Add() { var d = New(); d.uFlags = 7; d.uCallbackMessage = Callback; d.hIcon = _icon; Shell_NotifyIconW(0, ref d); }
    public void SetTip(string tip) { _tip = tip; var d = New(); d.uFlags = 4; Shell_NotifyIconW(1, ref d); }
    public void Balloon(string title, string text)
    {
        var d = New(); d.uFlags = 0x10; d.szInfoTitle = title; d.szInfo = text.Length > 250 ? text[..250] : text;
        d.dwInfoFlags = 4 | 0x10; d.hBalloonIcon = _app; // icono propio, sin sonido
        Shell_NotifyIconW(1, ref d);
    }
    public void Dispose() { var d = New(); Shell_NotifyIconW(2, ref d); DestroyIcon(_icon); DestroyIcon(_app); _src.Dispose(); }
}
