using System.Globalization;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Text;

namespace QuickDock.Windows;

/// <summary>Une el gancho de teclado, las reglas y la inserción.</summary>
public sealed class ExpansionService
{
    private sealed record Last(nint Hwnd, string Typed, string Inserted, int CursorBack);

    private readonly TriggerMatcher _matcher = new();
    private readonly KeyboardHook _hook;
    private readonly Inserter _inserter;
    private readonly ClipboardService _clipboard;
    private readonly Func<AppSettings> _settings;
    private nint _hwnd;
    private string _app = "";
    private bool _ignore;
    private volatile Last? _last;

    /// <summary>Muestra el formulario. Devuelve null si se cancela.</summary>
    public Func<string, IReadOnlyList<FieldSpec>, Task<IReadOnlyDictionary<string, string>?>> Ask { get; set; } = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
    public Func<Automation, TriggerMatch, nint, Task> RunAutomation { get; set; } = (_, _, _) => Task.CompletedTask;
    public Action<string> Notify { get; set; } = _ => { };
    /// <summary>Snippet y caracteres insertados.</summary>
    public event Action<Snippet, int>? Expanded;

    public ExpansionService(KeyboardHook hook, Inserter inserter, ClipboardService clipboard, Func<AppSettings> settings)
    {
        (_hook, _inserter, _clipboard, _settings) = (hook, inserter, clipboard, settings);
        hook.Pressed = OnKey;
        // La primera consulta de accesibilidad carga sus bibliotecas; que no le toque a la primera expansión
        _ = Task.Run(SecureField.IsFocused);
    }

    public bool Listening => _hook.Installed;

    public void Configure(IEnumerable<Snippet> snippets, IEnumerable<Automation> automations)
    {
        _matcher.SetRules(snippets.Where(s => s.Enabled).Select(s => new TriggerRule(s.Trigger, s.Options, s))
            .Concat(automations.Where(a => a.Enabled).Select(a => new TriggerRule(a.Trigger, a.Options, a))));
        _hwnd = 0; // obliga a releer app y exclusiones
        _hook.SetInstalled(_settings().ExpansionEnabled && _matcher.HasRules);
    }

    private bool OnKey(KeyPress k)
    {
        var fg = WindowInfo.Foreground;
        if (fg != _hwnd) Enter(fg);
        if (_ignore) return false;
        // Bit bajo: «pulsado desde la última consulta». Un clic mueve el cursor y evita un gancho de ratón.
        if (((Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2)) & 1) != 0) Forget();
        if (k.Vk == 0x08 && !k.Command)
        {
            if (_last is { } l && _settings().BackspaceUndo) { _last = null; var h = _hook.Hold(true); _ = Guard(() => Revert(l, h), h); return true; }
            _matcher.Backspace();
            return false;
        }
        _last = null;
        if (k.Command || k.Char == '\0' || k.Char < ' ' && k.Char is not ('\r' or '\n' or '\t')) { _matcher.Reset(); return false; }
        if (_matcher.Push(k.Char, _app) is not { } m) return false;
        var hold = _hook.Hold(true);
        var app = _app;
        _ = Guard(() => Task.Run(() => Handle(m, fg, app, hold)), hold);
        return true;
    }

    private void Enter(nint hwnd)
    {
        _app = WindowInfo.AppName(hwnd);
        _ignore = WindowInfo.IsOwn(hwnd) || AppList.Contains(_settings().ExpansionExcludedApps, _app);
        Forget();
        _hwnd = hwnd;
    }

    private void Forget() { _matcher.Reset(); _last = null; }

    private async Task Guard(Func<Task> work, long hold = 0)
    {
        try { await work().ConfigureAwait(false); }
        catch (Exception e) when (e is FocusLostException or TooLateException) { Notify(e.Message); }
        catch (Exception e) { Notify("No se pudo expandir: " + e.Message); }
        finally { _hook.Release(hold); }
    }

    private async Task Handle(TriggerMatch m, nint hwnd, string app, long hold)
    {
        if (SecureField.IsFocused()) { if (_hook.Commit(hold)) GiveBack(m); return; }
        if (m.Rule.Target is Automation a) 
        {
            if (!_hook.Commit(hold)) throw new TooLateException();
            _hook.Release(hold);
            await RunAutomation(a, m, hwnd).ConfigureAwait(false);
        }
        else await RunSnippetAsync((Snippet)m.Rule.Target, m, hwnd, app, hold: hold).ConfigureAwait(false);
    }

    /// <summary>Devuelve la tecla retenida: la app queda como si QuickDock no existiera.</summary>
    public static void GiveBack(TriggerMatch m)
    {
        if (m.Delimiter != '\0') InputSender.Key(m.Delimiter switch { '\t' => 0x09u, ' ' => 0x20u, _ => 0x0Du });
        else InputSender.Text(m.Typed[^1..]);
    }

    public static int EraseCount(TriggerMatch? m) => m is null ? 0 : TextNormalizer.Graphemes(m.Delimiter != '\0' ? m.Typed : m.Typed[..^1]);

    public TemplateContext Context(string app) => new()
    {
        App = app, Profile = _settings().Profile, Culture = CultureInfo.CurrentCulture, Clipboard = _clipboard.GetText,
    };

    /// <param name="match">null si viene del lanzador, de un atajo o del panel de inserción.</param>
    public async Task<bool> RunSnippetAsync(Snippet s, TriggerMatch? match, nint hwnd, string app, IReadOnlyDictionary<string, string>? values = null, long hold = 0)
    {
        if (match is null && WindowInfo.IsOutOfReach(hwnd))
        {
            if (s.Image is null) _clipboard.Set(new ClipboardContent { Text = TemplateEngine.Render(s.Content, Context(app), values).Text });
            Notify("Esa ventana se ejecuta como administrador. El texto está copiado: pégalo con Ctrl+V.");
            return false;
        }
        if (s.Image is not null)
        {
            await _inserter.PasteAsync(new ClipboardContent { Png = s.Image, Private = true }, true, EraseCount(match), hold).ConfigureAwait(false);
            Expanded?.Invoke(s, 0);
            return true;
        }
        TemplateResult r;
        if (s.Literal) r = new(s.Content, 0);
        else
        {
            var fields = values is null ? TemplateEngine.Fields(s.Content, _settings().Profile) : [];
            if (fields.Count > 0)
            {
                if (!_hook.Commit(hold)) throw new TooLateException();
                _hook.Release(hold); hold = 0;
                values = await Ask(s.Name, fields).ConfigureAwait(false);
                await WindowInfo.ActivateAsync(hwnd).ConfigureAwait(false);
                if (values is null) { if (match is not null) GiveBack(match); return false; }
            }
            r = TemplateEngine.Render(s.Content, Context(app), values);
        }
        if (match is { Delimiter: ' ' } && s.Options.KeepDelimiter) r = new(r.Text + " ", r.CursorBack == 0 ? 0 : r.CursorBack + 1);
        await _inserter.InsertTextAsync(r.Text, r.CursorBack, s.Options.Method, EraseCount(match), s.Options.DelayMs, hold).ConfigureAwait(false);
        if (match is not null && !_inserter.TypedMeanwhile)
        {
            if (_hwnd != hwnd) Enter(hwnd); // el formulario fue la última ventana vista
            _last = new(hwnd, match.Typed, r.Text, r.CursorBack);
        }
        Expanded?.Invoke(s, Math.Max(0, r.Text.Length - (match?.Typed.Length ?? 0)));
        return true;
    }

    public bool CanUndo => _last is { } l && l.Hwnd == WindowInfo.Foreground;
    public Task UndoAsync()
    {
        if (_last is not { } l || l.Hwnd != WindowInfo.Foreground) { Notify("No hay ninguna expansión reciente que deshacer."); return Task.CompletedTask; }
        _last = null;
        return Guard(() => Revert(l));
    }
    private Task Revert(Last l, long hold = 0) => _inserter.RevertAsync(l.Inserted, l.CursorBack, l.Typed, hold);
}
