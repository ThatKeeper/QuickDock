namespace QuickDock.Windows;

public readonly record struct KeyCombo(uint Modifiers, uint Vk)
{
    private static readonly Dictionary<string, uint> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["Espacio"] = 0x20, ["Enter"] = 0x0D, ["Intro"] = 0x0D, ["Tab"] = 9, ["Esc"] = 0x1B, ["Backspace"] = 8, ["Retroceso"] = 8,
        ["Delete"] = 0x2E, ["Supr"] = 0x2E, ["Insert"] = 0x2D, ["Home"] = 0x24, ["Inicio"] = 0x24, ["End"] = 0x23, ["Fin"] = 0x23,
        ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["PrintScreen"] = 0x2C, ["Pause"] = 0x13,
    };

    public static bool TryParse(string? text, out KeyCombo combo)
    {
        combo = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint mods = 0, vk = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var p = raw.ToLowerInvariant();
            if (p is "ctrl" or "control") mods |= Native.MOD_CONTROL;
            else if (p is "alt") mods |= Native.MOD_ALT;
            else if (p is "shift" or "mayús" or "mayus") mods |= Native.MOD_SHIFT;
            else if (p is "win") mods |= Native.MOD_WIN;
            else if (vk != 0) return false;
            else if (Names.TryGetValue(raw, out var n)) vk = n;
            else if (raw.Length == 1 && char.IsAsciiLetterOrDigit(raw[0])) vk = char.ToUpperInvariant(raw[0]);
            else if (p[0] == 'f' && int.TryParse(p[1..], out var f) && f is >= 1 and <= 24) vk = (uint)(0x6F + f);
            else if (raw.Length == 1 && Native.VkKeyScanW(raw[0]) is var k and not -1) vk = (uint)(k & 0xFF);
            else return false;
        }
        combo = new(mods, vk);
        return vk != 0;
    }

    /// <summary>Un atajo global necesita modificador, salvo las teclas de función.</summary>
    public bool IsValidGlobal => (Modifiers & ~Native.MOD_SHIFT) != 0 || Vk is >= 0x70 and <= 0x87;
}

public enum HotkeyState { Active, Empty, Invalid, Duplicate, Taken }

/// <summary>Atajos globales. Debe usarse desde el hilo de la interfaz.</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly System.Windows.Interop.HwndSource _src;
    private readonly Dictionary<int, Action> _actions = [];
    private readonly HashSet<KeyCombo> _used = [];
    private int _next = 1;

    public HotkeyManager()
    {
        _src = new(new System.Windows.Interop.HwndSourceParameters("QuickDock.Hotkeys") { ParentWindow = Native.HWND_MESSAGE, WindowStyle = 0 });
        _src.AddHook((nint h, int msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == Native.WM_HOTKEY && _actions.TryGetValue((int)w, out var a)) { handled = true; a(); }
            return 0;
        });
    }

    public HotkeyState Register(string text, Action action)
    {
        if (string.IsNullOrWhiteSpace(text)) return HotkeyState.Empty;
        if (!KeyCombo.TryParse(text, out var k) || !k.IsValidGlobal) return HotkeyState.Invalid;
        if (_used.Contains(k)) return HotkeyState.Duplicate;
        if (!Native.RegisterHotKey(_src.Handle, _next, k.Modifiers | Native.MOD_NOREPEAT, k.Vk)) return HotkeyState.Taken;
        _used.Add(k);
        _actions[_next++] = action;
        return HotkeyState.Active;
    }

    public void Clear()
    {
        foreach (var id in _actions.Keys) Native.UnregisterHotKey(_src.Handle, id);
        _actions.Clear(); _used.Clear(); _next = 1;
    }

    public void Dispose() { Clear(); _src.Dispose(); }
}

/// <summary>Entrada sintética. Cada evento lleva una firma para que el gancho propio lo ignore.</summary>
public static unsafe class InputSender
{
    public static readonly nuint Signature = 0x51_44_4B_31; // «QDK1»
    private const ushort Mask = 0xE8; // tecla sin asignar: evita que soltar Alt o Win abra menús

    internal static void Nudge() => Send([Vk(Mask, false), Vk(Mask, true)], int.MaxValue);

    /// <summary>
    /// Tecla y Mayús que producen el carácter en la app activa, o null si su teclado no lo tiene directo.
    /// Se descartan los que suelen ser tecla muerta: compondrían con la letra siguiente.
    /// </summary>
    private static (uint Vk, bool Shift)? KeyFor(char c, nint layout)
    {
        if (c < ' ' || "\"'`´^~¨".Contains(c)) return null;
        var k = Native.VkKeyScanExW(c, layout);
        return k == -1 || (k >> 8 & ~1) != 0 ? null : ((uint)(k & 0xFF), (k & 0x100) != 0);
    }
    private static nint Layout => Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _));

    public static bool CanType(string s) { var l = Layout; return s.All(c => KeyFor(c, l) is not null); }

    /// <summary>
    /// Escribe con pulsaciones reales. Los caracteres Unicode sintéticos se usan solo si el teclado no los tiene y de uno en uno:
    /// en ráfaga, una app que va con retraso puede recibir un carácter posterior en lugar del que tocaba.
    /// </summary>
    public static void Type(string s)
    {
        var layout = Layout;
        var caps = (Native.GetKeyState(0x14) & 1) != 0;
        var list = new List<Native.INPUT>();
        foreach (var c in s.Replace("\r\n", "\n"))
        {
            if (KeyFor(c, layout) is not { } k)
            {
                if (list.Count > 0) { Send(list, 40); list.Clear(); }
                Text(c.ToString());
                Thread.Sleep(12);
                continue;
            }
            var shift = k.Shift ^ (caps && char.IsLetter(c));
            if (shift) list.Add(Vk(0xA0, false));
            list.Add(Vk(k.Vk, false)); list.Add(Vk(k.Vk, true));
            if (shift) list.Add(Vk(0xA0, true));
        }
        if (list.Count > 0) Send(list, int.MaxValue);
    }

    public static void Text(string s)
    {
        var list = new List<Native.INPUT>();
        foreach (var c in s.Replace("\r\n", "\n"))
        {
            if (c == '\n') { list.Add(Vk(0x0D, false)); list.Add(Vk(0x0D, true)); }
            else if (c == '\t') { list.Add(Vk(9, false)); list.Add(Vk(9, true)); }
            else { list.Add(Uni(c, false)); list.Add(Uni(c, true)); }
        }
        Send(list, 40);
    }

    public static void Key(uint vk, int count = 1)
    {
        var list = new List<Native.INPUT>(count * 2);
        for (var i = 0; i < count; i++) { list.Add(Vk(vk, false)); list.Add(Vk(vk, true)); }
        Send(list, 40);
    }

    public static void Chord(KeyCombo k)
    {
        uint[] mods = [.. Mods(k.Modifiers)];
        List<Native.INPUT> list = [.. mods.Select(m => Vk(m, false)), Vk(k.Vk, false), Vk(k.Vk, true), .. mods.Reverse().Select(m => Vk(m, true))];
        Send(list, int.MaxValue);
    }

    /// <summary>Suelta los modificadores que el usuario aún mantiene; si no, Ctrl+V se convertiría en Ctrl+Mayús+V.</summary>
    public static void ReleaseModifiers()
    {
        var list = new List<Native.INPUT>();
        foreach (var vk in new uint[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C })
        {
            if (Native.GetAsyncKeyState((int)vk) >= 0) continue;
            if (vk >= 0xA4 || vk < 0x60) { list.Add(Vk(Mask, false)); list.Add(Vk(Mask, true)); }
            list.Add(Vk(vk, true));
        }
        if (list.Count > 0) Send(list, int.MaxValue);
    }

    internal static void Replay(IEnumerable<(uint Vk, uint Scan, bool Extended, bool Up)> keys) =>
        Send([.. keys.Select(k => k.Vk == 0xE7
            ? new Native.INPUT { type = 1, ki = new() { wScan = (ushort)k.Scan, dwFlags = Native.KEYEVENTF_UNICODE | (k.Up ? Native.KEYEVENTF_KEYUP : 0), dwExtraInfo = Signature } }
            : Raw((ushort)k.Vk, (ushort)k.Scan, k.Extended, k.Up))], int.MaxValue);

    private static IEnumerable<uint> Mods(uint m)
    {
        if ((m & Native.MOD_CONTROL) != 0) yield return 0xA2;
        if ((m & Native.MOD_SHIFT) != 0) yield return 0xA0;
        if ((m & Native.MOD_ALT) != 0) yield return 0xA4;
        if ((m & Native.MOD_WIN) != 0) yield return 0x5B;
    }
    private static Native.INPUT Uni(char c, bool up) => new() { type = 1, ki = new() { wScan = c, dwFlags = Native.KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0), dwExtraInfo = Signature } };
    private static Native.INPUT Vk(uint vk, bool up) =>
        Raw((ushort)vk, (ushort)Native.MapVirtualKeyW(vk, 0), vk is (>= 0x21 and <= 0x28) or 0x2D or 0x2E or 0x5B or 0x5C or 0xA3 or 0xA5, up);
    private static Native.INPUT Raw(ushort vk, ushort scan, bool ext, bool up) => new()
    {
        type = 1, ki = new() { wVk = vk, wScan = scan, dwFlags = (ext ? Native.KEYEVENTF_EXTENDEDKEY : 0) | (up ? Native.KEYEVENTF_KEYUP : 0), dwExtraInfo = Signature },
    };

    private static void Send(List<Native.INPUT> list, int chunk)
    {
        var a = list.ToArray();
        fixed (Native.INPUT* p = a)
            for (var i = 0; i < a.Length; i += Math.Min(chunk, a.Length - i))
            {
                Native.SendInput((uint)Math.Min(chunk, a.Length - i), p + i, sizeof(Native.INPUT));
                if (chunk < a.Length) Thread.Sleep(2); // algunas apps pierden ráfagas largas
            }
    }
}
