using System.Runtime.InteropServices;
using System.Text;

namespace QuickDock.Windows;

internal static unsafe partial class Native
{
    public const int WM_CLIPBOARDUPDATE = 0x031D, WM_RENDERFORMAT = 0x0305, WM_RENDERALLFORMATS = 0x0306, WM_HOTKEY = 0x0312, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
    public const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4;
    public const uint CF_BITMAP = 2, CF_METAFILEPICT = 3, CF_DIB = 8, CF_PALETTE = 9, CF_UNICODETEXT = 13, CF_ENHMETAFILE = 14, CF_HDROP = 15;
    public static readonly nint HWND_MESSAGE = -3;

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public nuint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nuint dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] public struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int cbSize, flags; public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(nint h);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(nint h);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(nint h);
    [DllImport("user32.dll")] public static extern bool CloseClipboard();
    [DllImport("user32.dll")] public static extern bool EmptyClipboard();
    [DllImport("user32.dll")] public static extern nint GetClipboardData(uint f);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetClipboardData(uint f, nint h);
    [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(uint f);
    [DllImport("user32.dll")] public static extern uint EnumClipboardFormats(uint f);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] public static extern nint GetOpenClipboardWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormatW(string n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClipboardFormatNameW(uint f, StringBuilder s, int n);
    [DllImport("kernel32.dll")] public static extern nint GlobalAlloc(uint f, nuint n);
    [DllImport("kernel32.dll")] public static extern nint GlobalFree(nint h);
    [DllImport("kernel32.dll")] public static extern void* GlobalLock(nint h);
    [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(nint h);
    [DllImport("kernel32.dll")] public static extern nuint GlobalSize(nint h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint DragQueryFileW(nint h, uint i, char* s, uint n);

    public delegate nint HookProc(int code, nint w, KBDLLHOOKSTRUCT* l);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetWindowsHookExW(int id, HookProc p, nint mod, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint h, int code, nint w, KBDLLHOOKSTRUCT* l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? n);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] public static extern int ToUnicodeEx(uint vk, uint sc, byte* state, char* buf, int n, uint flags, nint hkl);
    [DllImport("user32.dll")] public static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] public static extern uint MapVirtualKeyW(uint c, uint t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern short VkKeyScanW(char c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern short VkKeyScanExW(char c, nint layout);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT* p, int size);

    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(nint h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint h, uint cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int a, out int v, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(nint h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLongPtr(nint h, int i, nint v);
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint t, ref GUITHREADINFO i);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    public delegate bool EnumProc(nint h, nint l);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(nint h, EnumProc p, nint l);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(nint h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(POINT p, uint f);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfoW(nint m, ref MONITORINFO i);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint m, int t, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint f);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);

    [DllImport("kernel32.dll", SetLastError = true)] public static extern nint OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(nint p, uint f, StringBuilder s, ref int n);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool OpenProcessToken(nint p, uint a, out nint t);
    [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(nint t, int c, out int v, int n, out int r);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern void SHCreateItemFromParsingName(string path, nint ctx, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(long size, int flags, out nint bmp); }
}
