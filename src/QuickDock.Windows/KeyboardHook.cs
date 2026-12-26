using System.Text;

namespace QuickDock.Windows;

/// <param name="Char">Carácter producido, o '\0' si la tecla no escribe.</param>
public readonly record struct KeyPress(uint Vk, char Char, bool Command);

/// <summary>
/// Gancho de teclado de bajo nivel. Solo se instala si hay algo que vigilar y no guarda nada en disco.
/// Mientras se inserta un texto retiene lo que teclea el usuario y lo entrega al terminar, en orden.
/// </summary>
public sealed unsafe class KeyboardHook : IDisposable
{
    private readonly MessageLoop _loop;
    private readonly Native.HookProc _proc; // referencia viva: el recolector no debe moverla
    private readonly Lock _gate = new();
    private readonly List<(uint, uint, bool, bool)> _held = [];
    private readonly HashSet<uint> _downBeforeHold = [];
    private readonly HashSet<uint> _down = [];
    private nint _hook;
    private bool _holding;
    private long _holdStart, _epoch;
    private (uint, uint, bool, bool) _current;
    private (uint, uint, bool, bool)? _swallowed;
    private uint _swallowUp;
    private char _dead;

    /// <summary>Devuelve true para retener la tecla. Se ejecuta en el gancho: debe ser inmediato.</summary>
    public Func<KeyPress, bool> Pressed { get; set; } = _ => false;

    public KeyboardHook()
    {
        _proc = Proc;
        _loop = new MessageLoop("QuickDock.Keyboard", (nint _, int _, nint _, nint _, ref bool _) => 0, ThreadPriority.Highest);
    }

    public bool Installed => _hook != 0;
    public void SetInstalled(bool on) => _loop.Dispatcher.Invoke(() =>
    {
        if (on == (_hook != 0)) return;
        if (on) _hook = Native.SetWindowsHookExW(13, _proc, Native.GetModuleHandleW(null), 0);
        else { Native.UnhookWindowsHookEx(_hook); _hook = 0; lock (_gate) if (_holding) Flush(true); }
    });

    /// <summary>Windows puede retirar el gancho tras suspender el equipo.</summary>
    public void Reinstall() { if (Installed) { SetInstalled(false); SetInstalled(true); } }

    /// <summary>
    /// Empieza a retener, o se suma a la retención en curso. El identificador evita que una operación que termina
    /// suelte la retención de la siguiente.
    /// </summary>
    /// <param name="swallowing">La tecla que se está procesando se va a tragar; si la retención caduca, se devuelve.</param>
    public long Hold(bool swallowing = false)
    {
        lock (_gate)
        {
            if (_holding) return _epoch;
            _holding = true; _holdStart = Environment.TickCount64;
            _swallowed = swallowing ? _current : null;
            _downBeforeHold.Clear(); _downBeforeHold.UnionWith(_down);
            return ++_epoch;
        }
    }

    /// <summary>
    /// Se va a modificar el texto. false si la retención caducó: el usuario ya recuperó sus teclas y borrar ahora
    /// se llevaría lo que no toca. 0 = operación sin retención previa.
    /// </summary>
    public bool Commit(long hold)
    {
        lock (_gate)
        {
            if (hold == 0) return true;
            if (!_holding || _epoch != hold) return false;
            _swallowed = null; _holdStart = Environment.TickCount64;
            return true;
        }
    }

    /// <returns>true si el usuario tecleó algo mientras tanto.</returns>
    public bool Release(long hold)
    {
        lock (_gate) return _holding && _epoch == hold && Flush(false);
    }

    private bool Flush(bool expired)
    {
        var any = _held.Count > 0;
        if (expired && _swallowed is { } k) { _held.Insert(0, k); _held.Insert(1, (k.Item1, k.Item2, k.Item3, true)); }
        if (_held.Count > 0) InputSender.Replay(_held);
        _held.Clear(); _swallowed = null; _holding = false;
        return any;
    }

    private nint Proc(int code, nint w, Native.KBDLLHOOKSTRUCT* k)
    {
        if (code < 0 || k->dwExtraInfo == InputSender.Signature) return Native.CallNextHookEx(_hook, code, w, k);
        var up = (k->flags & 0x80) != 0;
        lock (_gate)
        {
            if (up) _down.Remove(k->vkCode); else _down.Add(k->vkCode);
            if (_holding && Environment.TickCount64 - _holdStart > 3000) Flush(true); // nunca dejar el teclado bloqueado
            if (_holding && !(up && (_downBeforeHold.Remove(k->vkCode) || k->vkCode == _swallowUp)))
            {
                _held.Add((k->vkCode, k->scanCode, (k->flags & 1) != 0, up));
                return 1;
            }
        }
        if (up)
        {
            if (k->vkCode == _swallowUp) { _swallowUp = 0; return 1; }
            return Native.CallNextHookEx(_hook, code, w, k);
        }
        try
        {
            _current = (k->vkCode, k->scanCode, (k->flags & 1) != 0, false);
            if (Translate(k) is { } press && Pressed(press)) { _swallowUp = k->vkCode; return 1; }
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine("Teclado: " + e.Message); }
        return Native.CallNextHookEx(_hook, code, w, k);
    }

    /// <summary>null para modificadores y teclas muertas, que por sí solos no escriben.</summary>
    private KeyPress? Translate(Native.KBDLLHOOKSTRUCT* k)
    {
        var vk = k->vkCode;
        if (vk is 0x10 or 0x11 or 0x12 or 0x14 or 0x5B or 0x5C or 0x90 or (>= 0xA0 and <= 0xA5)) return null;
        if (vk == 0xE7) return new(vk, (char)k->scanCode, false);
        bool ctrl = Down(0x11), alt = Down(0x12), win = Down(0x5B) || Down(0x5C), altGr = ctrl && alt;
        if (win || ctrl != alt) { _dead = '\0'; return new(vk, '\0', true); }
        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        if (Down(0x10)) state[0x10] = 0x80;
        if (altGr) { state[0x11] = 0x80; state[0x12] = 0x80; }
        if ((Native.GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
        var buf = stackalloc char[8];
        var layout = Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _));
        var n = Native.ToUnicodeEx(vk, k->scanCode, state, buf, 8, 4, layout); // 4: no altera las teclas muertas de la app
        if (n < 0) { _dead = buf[0]; return null; }
        if (n == 0) { _dead = '\0'; return altGr ? null : new(vk, '\0', false); } // Ctrl+Alt+tecla sin carácter es un atajo
        var c = buf[0];
        if (_dead != '\0') { c = Compose(_dead, c); _dead = '\0'; }
        return new(vk, c, false);
    }

    private static bool Down(int vk) => Native.GetAsyncKeyState(vk) < 0;

    private static char Compose(char dead, char c)
    {
        var mark = dead switch { '´' or '\'' => '\u0301', '`' => '\u0300', '^' => '\u0302', '¨' or '"' => '\u0308', '~' => '\u0303', '¸' => '\u0327', _ => '\0' };
        if (mark == '\0') return c;
        var s = $"{c}{mark}".Normalize(NormalizationForm.FormC);
        return s.Length == 1 ? s[0] : c;
    }

    public void Dispose() { SetInstalled(false); _loop.Dispose(); }
}
