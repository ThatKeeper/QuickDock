using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using QuickDock.App.Floating;
using QuickDock.App.Themes;
using QuickDock.Core.Automations;
using QuickDock.Core.Clips;
using QuickDock.Core.Expansion;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;
using QuickDock.Windows;

namespace QuickDock.App.Services;

/// <summary>Raíz de composición: crea los servicios, los conecta y coordina las ventanas.</summary>
public sealed partial class Hub : IDisposable
{
    public static Hub Current { get; private set; } = null!;
    public static string DataDir { get; } = Environment.GetEnvironmentVariable("QUICKDOCK_DATA_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickDock");

    public AppSettings Settings { get; private set; }
    public Database Db { get; }
    public ClipRepository Clips { get; }
    public SnippetRepository Snippets { get; }
    public AutomationRepository Automations { get; }
    public FavoriteRepository Favorites { get; }
    public StatsRepository Stats { get; }
    public LauncherRepository LauncherData { get; }
    public ClipboardService Clipboard { get; }
    public Inserter Inserter { get; }
    public ExpansionService Expansion { get; }
    public AutomationEngine AutomationEngine { get; }
    public AppIndex Apps { get; } = new();
    public FileIndex Files { get; } = new();
    public LauncherEngine Launcher { get; }
    public Dictionary<string, HotkeyState> HotkeyStates { get; } = [];
    public List<long> Queue { get; } = [];
    /// <summary>Ventana en la que se pegará; 0 si no hay ninguna ajena.</summary>
    public nint Target { get; set; }
    public string TargetApp { get; private set; } = "";
    public bool Paused { get; private set; }

    public event Action? SettingsChanged;
    public event Action? QueueChanged;

    private readonly SettingsStore _store;
    private readonly KeyboardHook _hook = new();
    private readonly HotkeyManager _hotkeys = new();
    private readonly TrayIcon _tray;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _cleanup = new() { Interval = TimeSpan.FromHours(1) };
    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _fileTtl = new() { Interval = TimeSpan.FromMinutes(10) };
    private ClipboardPanel? _clipPanel;
    private PaletteWindow? _palette;
    private ToastWindow? _toast;
    private MainWindow? _main;
    private Action? _balloonAction;

    public Hub()
    {
        Current = this;
        Directory.CreateDirectory(DataDir);
        Db = new Database(Path.Combine(DataDir, "quickdock.db"));
        _store = new SettingsStore(Db);
        Settings = _store.Load();
        Clips = new(Db, new DpapiCipher(Path.Combine(DataDir, "key.bin")));
        Snippets = new(Db); Automations = new(Db); Favorites = new(Db); LauncherData = new(Db);
        Stats = new(Db) { Enabled = () => Settings.StatsEnabled };
        if (!Settings.FirstRunDone) Seed();
        InitTools();

        Clipboard = new ClipboardService { Settings = () => Settings, ShouldCapture = ShouldCapture };
        Clipboard.Captured += OnCaptured;
        Inserter = new(Clipboard, _hook, () => Settings);
        Expansion = new(_hook, Inserter, Clipboard, () => Settings) { Ask = AskAsync, Notify = t => Toast(t) };
        Expansion.RunAutomation = (a, m, h) => RunAutomationAsync(a, h, m);
        Expansion.Expanded += (s, saved) => { if (s.Id < 0) Templates.RecordUse(-s.Id); else Snippets.RecordUse(s.Id); Stats.Record(Metrics.Snippet, s.Trigger.Length > 0 ? s.Trigger : s.Name, saved); };
        AutomationEngine = new(new AutomationHost(this));
        Launcher = new([new CommandProvider(this), new CalcProvider(this), new SnippetProvider(this), new AutomationProvider(this), new ToolboxProvider(this), new ToolProvider(this),
            new LinkProvider(this), new AppProvider(this), new ClipProvider(this), new FileProvider(this), new WebProvider(this)])
        {
            Usage = LauncherData.Usage,
            Favorites = () => [.. Favorites.All().Select(f => $"{f.Kind}:{f.Ref}")],
        };
        _tray = new TrayIcon("QuickDock", TrayImage);
    }

    private void Seed()
    {
        Db.Transaction(() =>
        {
            foreach (var s in Seeds.Snippets()) Snippets.Save(s);
            foreach (var a in Seeds.Automations()) Automations.Save(a);
            foreach (var f in Seeds.Folders) Clips.AddFolder(f);
        });
    }

    public void Start(bool background)
    {
        ThemeManager.Apply(Settings);
        _tray.Clicked += () => ShowClipboard();
        _tray.MenuRequested += ShowTrayMenu;
        _tray.BalloonClicked += () => _balloonAction?.Invoke();
        Snippets.Changed += Reconfigure; Automations.Changed += Reconfigure; Templates.Changed += Reconfigure;
        Reconfigure();
        _saveSoon.Tick += (_, _) => { _saveSoon.Stop(); _store.Save(Settings); };
        _cleanup.Tick += (_, _) => Cleanup();
        _cleanup.Start();
        StartTools();
        _fileTtl.Tick += (_, _) => { _fileTtl.Stop(); Files.Clear(); };
        SystemEvents.PowerModeChanged += OnPower; SystemEvents.SessionSwitch += OnSession; SystemEvents.UserPreferenceChanged += OnPreference;

        var first = !Settings.FirstRunDone;
        Settings.FirstRunDone = true;
        _store.Save(Settings);
        if (first || !background && !Settings.StartMinimized || !background && first) OpenMain(first ? "Inicio" : null);
        else if (!background) OpenMain();
        var taken = HotkeyStates.Where(h => h.Value == HotkeyState.Taken).Select(h => h.Key).ToList();
        if (first && taken.Count > 0) Balloon("Atajo ocupado", $"Otra aplicación usa {string.Join(", ", taken.Select(t => Settings.Hotkeys.GetValueOrDefault(t, t)))}. Puedes cambiarlo en Configuración.", () => OpenMain("Configuración"));
        _ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            Cleanup();
            // Dejar los paneles creados hace que el primer atajo responda igual que los demás
            (_clipPanel ??= new ClipboardPanel()).Prewarm();
            (_palette ??= new PaletteWindow()).Prewarm();
        });
    }

    // ── Ajustes ───────────────────────────────────────────────────────────

    public void SaveSettings(bool rebind = false)
    {
        _saveSoon.Stop(); _saveSoon.Start(); // un deslizador genera decenas de cambios
        ThemeManager.Apply(Settings);
        if (rebind) Reconfigure();
        SettingsChanged?.Invoke();
    }

    public void ReplaceSettings(AppSettings s)
    {
        if (s.Profile.Count == 0) s.Profile = Settings.Profile;
        s.FirstRunDone = true;
        Settings = s;
        _store.Save(s);
        SaveSettings(true);
    }

    private void Reconfigure()
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(Reconfigure); return; }
        var sn = Snippets.All(); var au = Automations.All();
        Expansion.Configure(Paused ? [] : [.. sn, .. Templates.All().Where(t => t.Trigger.Length > 0).Select(t => t.AsSnippet())], Paused ? [] : au);
        _hotkeys.Clear(); HotkeyStates.Clear();
        Bind("clipboard", ShowClipboard);
        if (Bind("launcher", () => ShowPalette(PaletteMode.Launcher)) != HotkeyState.Active) Bind("launcherAlt", () => ShowPalette(PaletteMode.Launcher));
        Bind("insert", () => ShowPalette(PaletteMode.Insert));
        Bind("tools", () => _ = ShowToolsAsync());
        Bind("newSnippet", () => _ = NewSnippetFromSelectionAsync());
        Bind("pasteQueue", () => _ = PasteNextInQueueAsync());
        Bind("undo", () => _ = Expansion.UndoAsync());
        BindTools();
        foreach (var s in sn.Where(s => s.Enabled && s.Hotkey.Length > 0))
            HotkeyStates["snippet:" + s.Id] = _hotkeys.Register(s.Hotkey, () => { CaptureTarget(); _ = RunSnippetAsync(s); });
        foreach (var a in au.Where(a => a.Enabled && a.Hotkey.Length > 0))
            HotkeyStates["automation:" + a.Id] = _hotkeys.Register(a.Hotkey, () => { CaptureTarget(); _ = RunAutomationAsync(a, Target); });
        _tray.SetTip(Paused ? "QuickDock · en pausa" : "QuickDock");
    }
    private HotkeyState Bind(string id, Action a) => HotkeyStates[id] = _hotkeys.Register(Settings.Hotkeys.GetValueOrDefault(id, ""), a);
    /// <summary>Mientras se graba un atajo nuevo, los actuales no deben dispararse.</summary>
    public void SuspendHotkeys() => _hotkeys.Clear();
    public void ResumeHotkeys() => Reconfigure();
    public string LauncherKeys => Settings.Hotkeys[HotkeyStates.GetValueOrDefault("launcher") == HotkeyState.Active ? "launcher" : "launcherAlt"];

    public void SetPaused(bool on) { Paused = on; Reconfigure(); SettingsChanged?.Invoke(); Toast(on ? "En pausa: no se registra ni se expande nada" : "QuickDock vuelve a estar activo"); }

    // ── Portapapeles ──────────────────────────────────────────────────────

    private bool ShouldCapture(string app, string title)
    {
        var s = Settings;
        return !Paused && s.ClipboardEnabled && !AppList.Contains(s.ExcludedApps, app)
            && !AppList.Contains(s.ExcludedApps, WindowInfo.AppName(WindowInfo.Foreground))
            && !s.ExcludedTitles.Any(t => t.Trim().Length > 0 && title.Contains(t.Trim(), StringComparison.CurrentCultureIgnoreCase));
    }

    private void OnCaptured(ClipCapture cap)
    {
        try
        {
            var reason = cap.Text is null || Settings.Sensitive == SensitivePolicy.Allow ? null : SensitiveDetector.Detect(cap.Text);
            if (reason is not null && Settings.Sensitive == SensitivePolicy.Skip)
            {
                Toast($"{reason}: no se ha guardado", "Guardar 10 min", () => Store(cap, true));
                return;
            }
            Store(cap, reason is not null);
        }
        catch (Exception e) { LogError(e); }
    }

    private void Store(ClipCapture cap, bool sensitive)
    {
        Clips.Add(cap, sensitive, sensitive && Settings.SensitiveMinutes > 0 ? DateTime.Now.AddMinutes(Settings.SensitiveMinutes) : null);
        Stats.Record(Metrics.Copy);
        if (sensitive || Clips.Count() > Settings.MaxClips + 50) _ui.BeginInvoke(Cleanup);
    }

    public void Cleanup()
    {
        Clips.Cleanup(Settings.MaxClips, Settings.MaxDays);
        // El temporizador se ajusta a la próxima caducidad: nada de sondeos por minuto
        var next = Clips.NextExpiry() is { } e ? e - DateTime.Now + TimeSpan.FromSeconds(1) : TimeSpan.FromHours(1);
        _cleanup.Interval = next < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : next > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : next;
    }

    public ClipboardContent Content(Clip c, bool plain) => c.Kind switch
    {
        ClipKind.Image => new() { Png = Clips.Data(c.Id, "png") },
        ClipKind.Files when !plain && c.Text.Split('\n') is var f && f.All(p => File.Exists(p) || Directory.Exists(p)) => new() { Files = f, Text = c.Text },
        _ => new()
        {
            Text = c.Text, Private = c.Sensitive,
            Html = !plain && c.HasRich && Clips.Data(c.Id, "html") is { } h ? System.Text.Encoding.UTF8.GetString(h) : null,
            Rtf = !plain && c.HasRich ? Clips.Data(c.Id, "rtf") : null,
        },
    };

    public void CopyClip(long id, bool plain = false)
    {
        if (Clips.Get(id) is not { } c) return;
        Clipboard.Set(Content(c, plain));
        Toast("Copiado");
    }

    /// <summary>Muestra el motivo si una inserción falla, en lugar de perderlo en una tarea sin esperar.</summary>
    private async Task Report(Func<Task> work)
    {
        try { await work(); }
        catch (FocusLostException e) { Toast(e.Message); }
        catch (Exception e) { LogError(e); Toast("No se pudo completar: " + e.Message); }
    }

    public Task PasteClipsAsync(IReadOnlyList<long> ids, bool plain) => Report(() => PasteClipsCore(ids, plain));
    private async Task PasteClipsCore(IReadOnlyList<long> ids, bool plain)
    {
        var items = ids.Select(Clips.Get).OfType<Clip>().ToList();
        if (items.Count == 0) return;
        var contents = items.Select(c => Content(c, plain)).ToList();
        if (!await ReadyAsync(() => Clipboard.Set(contents.Count == 1 ? contents[0] : new() { Text = Join(items) }))) return;
        if (contents.Count == 1) await Inserter.PasteAsync(contents[0], false);
        else if (items.All(c => c.Kind is not (ClipKind.Image or ClipKind.Files))) await Inserter.PasteAsync(new() { Text = Join(items), Private = items.Any(i => i.Sensitive) }, false);
        else await Inserter.PasteManyAsync(contents, Separator);
        foreach (var c in items) { Clips.RecordPaste(c.Id, TargetApp); Stats.Record(Metrics.Paste); }
    }

    public string Separator => Settings.JoinSeparator.Replace("\\n", "\n").Replace("\\t", "\t");
    public string Join(IEnumerable<Clip> items) => string.Join(Separator, items.Where(c => c.Kind != ClipKind.Image).Select(c => c.Text));

    public Task PasteTextAsync(string text, InsertMethod method = InsertMethod.Paste) => Report(async () =>
    {
        if (await ReadyAsync(() => Clipboard.Set(new() { Text = text }))) await Inserter.InsertTextAsync(text, 0, method);
    });

    /// <summary>Devuelve el foco a la app de destino. Si no se puede escribir en ella, deja el contenido copiado y lo dice.</summary>
    private async Task<bool> ReadyAsync(Action copyInstead)
    {
        var h = Target;
        if (h == 0) { copyInstead(); Toast("Copiado"); return false; }
        if (WindowInfo.IsOutOfReach(h)) { copyInstead(); Toast("Esa ventana se ejecuta como administrador. Está copiado: pégalo con Ctrl+V."); return false; }
        if (await WindowInfo.ActivateAsync(h)) return true;
        copyInstead(); Toast("No pude volver a la ventana anterior. Está copiado.");
        return false;
    }

    public void SetQueue(IEnumerable<long> ids)
    {
        Queue.Clear(); Queue.AddRange(ids); QueueChanged?.Invoke();
        if (Queue.Count > 0) Toast($"{Queue.Count} en cola. Pega cada uno con {Settings.Hotkeys["pasteQueue"]}");
    }
    private async Task PasteNextInQueueAsync()
    {
        if (Queue.Count == 0) { Toast("La cola está vacía. Marca elementos en el portapapeles y pulsa Ctrl+Q."); return; }
        CaptureTarget();
        var id = Queue[0]; Queue.RemoveAt(0); QueueChanged?.Invoke();
        await PasteClipsAsync([id], false);
        if (Queue.Count == 0) Toast("Cola terminada");
    }

    // ── Snippets, automatizaciones y herramientas ─────────────────────────

    public Task RunSnippetAsync(Snippet s) => Report(() => RunSnippetCore(s));
    private async Task RunSnippetCore(Snippet s)
    {
        if (Target == 0)
        {
            var values = await FieldsFor(s);
            if (values is null) return;
            Clipboard.Set(s.Image is not null ? new() { Png = s.Image } : new() { Text = s.Literal ? s.Content : TemplateEngine.Render(s.Content, Expansion.Context(""), values).Text });
            Toast("Copiado");
            return;
        }
        if (await WindowInfo.ActivateAsync(Target)) await Expansion.RunSnippetAsync(s, null, Target, TargetApp);
    }
    private async Task<IReadOnlyDictionary<string, string>?> FieldsFor(Snippet s)
    {
        var f = s.Literal ? [] : TemplateEngine.Fields(s.Content, Settings.Profile);
        return f.Count == 0 ? new Dictionary<string, string>() : await AskAsync(s.Name, f);
    }

    public async Task<AutomationOutcome> RunAutomationAsync(Automation a, nint hwnd, TriggerMatch? m = null)
    {
        Target = hwnd; TargetApp = WindowInfo.AppName(hwnd);
        if (hwnd != 0) await WindowInfo.ActivateAsync(hwnd);
        var r = await AutomationEngine.RunAsync(a, async () =>
        {
            if (hwnd != 0) await WindowInfo.ActivateAsync(hwnd);
            if (m is not null) await Inserter.InsertTextAsync("", 0, InsertMethod.Type, ExpansionService.EraseCount(m), a.Options.DelayMs);
        });
        if (r.Cancelled) { if (hwnd != 0) await WindowInfo.ActivateAsync(hwnd); if (m is not null) ExpansionService.GiveBack(m); return r; }
        Automations.Log(a, r.Ok, r.Message, r.DurationMs);
        if (r.Ok) Stats.Record(Metrics.Automation, a.Name, r.Chars); else Toast($"{a.Name}: {r.Message}");
        return r;
    }

    public Task<IReadOnlyDictionary<string, string>?> AskAsync(string title, IReadOnlyList<FieldSpec> fields) => _ui.InvokeAsync(async () =>
    {
        var v = await new FormWindow(title, fields).AskAsync();
        if (v is null) return v;
        // Los datos de perfil se guardan para no volver a pedirlos
        var saved = fields.Where(f => f.IsProfile && v.GetValueOrDefault(f.Name, "").Length > 0).ToList();
        foreach (var f in saved) Settings.Profile[f.Name] = v[f.Name];
        if (saved.Count > 0) SaveSettings();
        return v;
    }).Task.Unwrap();

    private Task ShowToolsAsync() => Report(ShowToolsCore);
    private async Task ShowToolsCore()
    {
        CaptureTarget();
        var text = Target != 0 && !WindowInfo.IsOutOfReach(Target) ? await Inserter.CopySelectionAsync(restore: true) : null;
        var selection = !string.IsNullOrEmpty(text);
        text ??= Clipboard.GetText();
        if (string.IsNullOrEmpty(text)) { Toast("Selecciona o copia un texto primero"); return; }
        ShowPalette(PaletteMode.Tools, text, selection);
    }

    /// <summary>Abre las herramientas con un texto concreto, por ejemplo desde un elemento del historial.</summary>
    public void ShowToolsFor(string text) => ShowPalette(PaletteMode.Tools, text, false, keepTarget: true);

    private async Task NewSnippetFromSelectionAsync()
    {
        CaptureTarget();
        var text = Target != 0 && !WindowInfo.IsOutOfReach(Target) ? await Inserter.CopySelectionAsync(restore: true) : null;
        NewSnippet(text ?? "");
    }
    public void NewSnippet(string content) => new QuickSnippetWindow(content).Open();

    // ── Ventanas ──────────────────────────────────────────────────────────

    public void CaptureTarget()
    {
        var h = WindowInfo.Foreground;
        Target = h != 0 && !WindowInfo.IsOwn(h) ? h : 0;
        TargetApp = Target == 0 ? "" : WindowInfo.AppName(Target);
    }

    public void ShowClipboard()
    {
        if (_clipPanel is { IsVisible: true }) { _clipPanel.Dismiss(); return; }
        CaptureTarget();
        (_clipPanel ??= new ClipboardPanel()).Open();
    }

    public void ShowPalette(PaletteMode mode, string? input = null, bool selection = false, bool keepTarget = false)
    {
        if (_palette is { IsVisible: true } && _palette.Mode == mode && input is null) { _palette.Dismiss(); return; }
        if (input is null && !keepTarget) CaptureTarget();
        if (mode == PaletteMode.Launcher) { Apps.Refresh(); if (Settings.FileSearchEnabled) { Files.Refresh(); _fileTtl.Stop(); _fileTtl.Start(); } }
        (_palette ??= new PaletteWindow()).Open(mode, input, selection);
    }

    public void OpenMain(string? page = null)
    {
        if (_main is null) { _main = new MainWindow(); _main.Closed += (_, _) => { _main = null; _ui.BeginInvoke(DispatcherPriority.ApplicationIdle, () => GC.Collect(2, GCCollectionMode.Optimized)); if (!Settings.CloseToTray) Application.Current.Shutdown(); }; }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        if (page is not null) _main.GoTo(page);
    }

    public void Toast(string text, string? action = null, Action? onAction = null)
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(() => Toast(text, action, onAction)); return; }
        (_toast ??= new ToastWindow()).Show(text, action, onAction);
    }
    public void Balloon(string title, string text, Action? click) { _balloonAction = click; _tray.Balloon(title, text); }

    private void ShowTrayMenu()
    {
        var m = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        m.Items.Add(Controls.Ui.Item("Abrir QuickDock", () => OpenMain()));
        m.Items.Add(Controls.Ui.Item("Portapapeles", ShowClipboard, Settings.Hotkeys["clipboard"]));
        m.Items.Add(Controls.Ui.Item("Lanzador", () => ShowPalette(PaletteMode.Launcher), LauncherKeys));
        AddToolItems(m);
        m.Items.Add(new Separator());
        m.Items.Add(Controls.Ui.Item(Paused ? "Reanudar" : "Pausar", () => SetPaused(!Paused)));
        m.Items.Add(Controls.Ui.Item("Configuración", () => OpenMain("Configuración")));
        m.Items.Add(new Separator());
        m.Items.Add(Controls.Ui.Item("Salir", () => Application.Current.Shutdown()));
        WindowInfo.BringToFront(_tray.Handle); // sin esto, el menú no se cierra al hacer clic fuera
        m.IsOpen = true;
    }

    // ── Sistema ───────────────────────────────────────────────────────────

    private void OnPower(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Suspend) _ui.Invoke(() => Focus.OnSleep()); if (e.Mode == PowerModes.Resume) { _hook.Reinstall(); _ui.BeginInvoke(() => { Cleanup(); Alerts.Check(); }); } }
    private void OnSession(object s, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionUnlock) _hook.Reinstall(); }
    private void OnPreference(object s, UserPreferenceChangedEventArgs e) { if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Accessibility) _ui.BeginInvoke(() => { ThemeManager.Apply(Settings); _tray.RefreshIcon(); }); }
    private static byte[] TrayImage()
    {
        using var s = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/QuickDock;component/Assets/quickdock-bandeja-tema-{(SystemTheme.IsTaskbarDark ? "oscuro" : "claro")}.ico")).Stream;
        using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    public static void LogError(Exception e)
    {
        try
        {
            var f = Path.Combine(DataDir, "errores.log");
            if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
            File.AppendAllText(f, $"{DateTime.Now:s} {e}\n\n");
        }
        catch (IOException) { }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPower; SystemEvents.SessionSwitch -= OnSession; SystemEvents.UserPreferenceChanged -= OnPreference;
        _store.Save(Settings); DisposeTools();
        _hotkeys.Dispose(); _hook.Dispose(); Clipboard.Dispose(); _tray.Dispose(); Db.Dispose();
    }
}
