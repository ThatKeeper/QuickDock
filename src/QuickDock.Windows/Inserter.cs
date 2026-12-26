using QuickDock.Core.Models;
using QuickDock.Core.Text;

namespace QuickDock.Windows;

/// <summary>El usuario cambió de ventana a mitad de una inserción. El texto queda en el portapapeles.</summary>
public sealed class FocusLostException() : Exception("Cambiaste de ventana. El texto está copiado: pégalo donde quieras.");

/// <summary>El equipo tardó tanto que el usuario ya recuperó sus teclas. No se toca nada.</summary>
public sealed class TooLateException() : Exception("El equipo tardó demasiado en responder. Dejé lo que escribiste tal cual.");

/// <summary>Escribe y pega en la app activa. Una sola operación a la vez.</summary>
public sealed class Inserter(ClipboardService clipboard, KeyboardHook hook, Func<AppSettings> settings)
{
    private readonly SemaphoreSlim _gate = new(1);
    private static readonly KeyCombo Copy = new(Native.MOD_CONTROL, 'C'), PasteKeys = new(Native.MOD_CONTROL, 'V'), Undo = new(Native.MOD_CONTROL, 'Z');

    private async Task<T> Exclusive<T>(Func<T> work)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        var held = hook.Hold();
        try { return await Task.Run(work).ConfigureAwait(false); }
        finally { TypedMeanwhile = hook.Release(held); _gate.Release(); }
    }

    /// <summary>Nada se escribe si la ventana activa ya no es la del principio.</summary>
    private void Ensure(nint window, ClipboardContent content)
    {
        if (WindowInfo.Foreground == window) return;
        clipboard.Set(content);
        throw new FocusLostException();
    }

    /// <summary>El usuario siguió escribiendo durante la última inserción.</summary>
    public bool TypedMeanwhile { get; private set; }

    public static bool WouldPaste(string text, InsertMethod method, int typeLimit) => method switch
    {
        InsertMethod.Type => false,
        InsertMethod.Paste => true,
        // Se pega lo que el teclado no puede escribir. También los saltos de línea: tecleados son Enter y en un chat enviarían el mensaje.
        _ => text.Length > typeLimit || !InputSender.CanType(text),
    };

    public Task InsertTextAsync(string text, int cursorBack = 0, InsertMethod method = InsertMethod.Auto, int erase = 0, int delayMs = 0, long hold = 0) => Exclusive(() =>
    {
        var window = WindowInfo.Foreground;
        var content = new ClipboardContent { Text = text, Private = true };
        if (delayMs > 0) Thread.Sleep(Math.Min(delayMs, 2000));
        InputSender.ReleaseModifiers();
        if (!hook.Commit(hold)) throw new TooLateException();
        if (text.Length > 0) Ensure(window, content);
        if (erase > 0) InputSender.Key(0x08, erase);
        if (text.Length > 0)
        {
            Ensure(window, content);
            if (WouldPaste(text, method, settings().TypeLimit)) PasteCore(content, true, window);
            else InputSender.Type(text);
        }
        if (WindowInfo.Foreground != window) return true;
        if (cursorBack > 0) InputSender.Key(0x25, cursorBack);
        return true;
    });

    public Task PasteAsync(ClipboardContent content, bool restore, int erase = 0, long hold = 0) => Exclusive(() =>
    {
        if (!hook.Commit(hold)) throw new TooLateException();
        var window = WindowInfo.Foreground;
        InputSender.ReleaseModifiers();
        if (erase > 0) InputSender.Key(0x08, erase);
        PasteCore(content, restore, window);
        return true;
    });

    public Task PasteManyAsync(IReadOnlyList<ClipboardContent> items, string separator) => Exclusive(() =>
    {
        var window = WindowInfo.Foreground;
        InputSender.ReleaseModifiers();
        for (var i = 0; i < items.Count; i++)
        {
            Ensure(window, items[i]);
            if (i > 0 && separator.Length > 0) InputSender.Type(separator);
            clipboard.Offer(items[i], window);
            InputSender.Chord(PasteKeys);
            if (!clipboard.WaitRead(ReadTimeout)) throw new InvalidOperationException("La app no aceptó el pegado.");
        }
        if (items.Count > 0) clipboard.Set(items[^1]);
        return true;
    });

    private void PasteCore(ClipboardContent content, bool restore, nint window)
    {
        var before = restore && settings().RestoreClipboard ? clipboard.Snapshot() : null;
        if (before is null) clipboard.Set(content); else clipboard.Offer(content, window);
        if (WindowInfo.Foreground != window) { clipboard.Set(content); throw new FocusLostException(); }
        InputSender.Chord(PasteKeys);
        if (before is null) return;
        // Si no llega a leerlo no se restaura: pegaría lo anterior en vez del texto pedido
        if (clipboard.WaitRead(ReadTimeout)) clipboard.Restore(before); else clipboard.Set(content);
    }

    private const int ReadTimeout = 2500; // por debajo de lo que el gancho retiene el teclado

    /// <summary>Copia la selección de la app activa. Con <paramref name="restore"/>, el portapapeles queda como estaba.</summary>
    public Task<string?> CopySelectionAsync(bool restore) => Exclusive(() =>
    {
        clipboard.Suppress(true);
        try
        {
            var before = restore ? clipboard.Snapshot() : null;
            var seq = ClipboardService.Sequence;
            InputSender.ReleaseModifiers();
            InputSender.Chord(Copy);
            var until = Environment.TickCount64 + 500;
            while (ClipboardService.Sequence == seq && Environment.TickCount64 < until) Thread.Sleep(10);
            if (ClipboardService.Sequence == seq) return null;
            Thread.Sleep(40);
            var text = clipboard.GetText();
            if (before is not null) clipboard.Restore(before);
            return text;
        }
        finally { clipboard.Suppress(false); }
    });

    public Task SendKeysAsync(string combos) => Exclusive(() =>
    {
        InputSender.ReleaseModifiers();
        foreach (var part in combos.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!KeyCombo.TryParse(part, out var k)) throw new FormatException($"No reconozco la tecla «{part}».");
            InputSender.Chord(k);
            Thread.Sleep(30);
        }
        return true;
    });

    public Task RevertAsync(string inserted, int cursorBack, string typed, long hold = 0) => Exclusive(() =>
    {
        if (!hook.Commit(hold)) throw new TooLateException();
        var window = WindowInfo.Foreground;
        InputSender.ReleaseModifiers();
        if (cursorBack > 0) InputSender.Key(0x27, cursorBack);
        var n = TextNormalizer.Graphemes(inserted);
        if (n > 1000) InputSender.Chord(Undo); else InputSender.Key(0x08, n);
        if (WindowInfo.Foreground == window) InputSender.Type(typed);
        return true;
    });
}
