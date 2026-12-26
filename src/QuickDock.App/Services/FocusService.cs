using System.Diagnostics;
using System.Media;
using System.Windows.Threading;
using QuickDock.App.Floating;
using QuickDock.Core.Models;

namespace QuickDock.App.Services;

public sealed class FocusSettings
{
    public double Focus { get; set; } = 25;
    public double Short { get; set; } = 5;
    public double Long { get; set; } = 15;
    public int Every { get; set; } = 4;
    public bool AutoBreak { get; set; } = true;
    public bool AutoFocus { get; set; }
    public bool Notify { get; set; } = true;
    public bool Sound { get; set; } = true;
    public bool Linear { get; set; }
    public double FloatX { get; set; } = double.NaN;
    public double FloatY { get; set; } = double.NaN;
}
public sealed class FocusState { public FocusKind Kind { get; set; } public double Left { get; set; } public double Total { get; set; } public int Done { get; set; } public bool Started { get; set; } public DateTime At { get; set; } }

/// <summary>
/// Temporizador de enfoque. No cuenta segundos: guarda cuándo termina y pone un único aviso para ese momento,
/// así que en segundo plano no gasta nada. Solo las vistas visibles se refrescan cada segundo.
/// </summary>
public sealed class FocusService : IDisposable
{
    private readonly Hub _hub;
    private readonly DispatcherTimer _end = new(DispatcherPriority.Normal);
    private readonly Stopwatch _run = new();
    private TimeSpan _total, _before; // _before: lo ya transcurrido en tramos anteriores
    private DateTime _since;
    private FocusWindow? _window;

    public FocusSettings Settings { get; }
    public FocusKind Kind { get; private set; }
    public bool Running => _run.IsRunning;
    /// <summary>Empezado, aunque esté en pausa.</summary>
    public bool Started { get; private set; }
    /// <summary>Enfoques completos desde el último descanso largo.</summary>
    public int Done { get; private set; }
    public event Action? Changed;

    public FocusService(Hub hub)
    {
        _hub = hub; Settings = hub.State.Get<FocusSettings>("focus.settings"); _end.Tick += (_, _) => { _end.Stop(); if (Elapsed + TimeSpan.FromMilliseconds(40) < _total) Arm(); else Finish(); };
        var s = hub.State.Get<FocusState>("focus.state"); // lo que quedó a medias vuelve en pausa
        Kind = s.Kind; Done = s.At.Date == DateTime.Today ? s.Done : 0; _total = Planned(Kind);
        if (s.Started && s.At > DateTime.Now.AddHours(-12)) { Started = true; _total = TimeSpan.FromSeconds(s.Total); _before = _total - TimeSpan.FromSeconds(s.Left); if (Kind == FocusKind.Free) (_total, _before) = (TimeSpan.Zero, TimeSpan.FromSeconds(s.Left)); _since = s.At; }
    }

    public TimeSpan Elapsed => _before + _run.Elapsed;
    /// <summary>Lo que se muestra: cuenta atrás, o adelante en el temporizador libre.</summary>
    public TimeSpan Shown => Kind == FocusKind.Free ? Elapsed : _total - Elapsed is var l && l > TimeSpan.Zero ? l : TimeSpan.Zero;
    public double Progress => Kind == FocusKind.Free ? Elapsed.TotalSeconds % 3600 / 3600 : _total <= TimeSpan.Zero ? 0 : Math.Clamp(Elapsed / _total, 0, 1);
    public static string Clock(TimeSpan t) { t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds - 0.05)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes:00}:{t:ss}"; }
    public static string Name(FocusKind k) => k switch { FocusKind.Focus => "Enfoque", FocusKind.ShortBreak => "Descanso corto", FocusKind.LongBreak => "Descanso largo", _ => "Tiempo libre" };
    private TimeSpan Planned(FocusKind k) => TimeSpan.FromMinutes(k switch { FocusKind.Focus => Settings.Focus, FocusKind.ShortBreak => Settings.Short, FocusKind.LongBreak => Settings.Long, _ => 0 });

    private void Arm() { if (Kind == FocusKind.Free) return; var left = _total - Elapsed; _end.Interval = left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1); _end.Start(); }
    public void Toggle() { if (Running) Pause(); else Start(); }
    public void Start()
    {
        if (Running) return;
        if (!Started) { Started = true; _before = TimeSpan.Zero; _since = DateTime.Now; }
        _run.Restart(); Arm(); Save();
    }
    public void Pause() { if (!Running) return; _before += _run.Elapsed; _run.Reset(); _end.Stop(); Save(); }
    /// <summary>Al suspender el equipo se pausa: dormir no cuenta como trabajar.</summary>
    public void OnSleep() => Pause();
    public void Reset() { Log(false); Set(Kind); }
    public void Skip()
    {
        Log(false); var was = Kind;
        Set(was == FocusKind.Focus ? NextBreak() : FocusKind.Focus);
    }
    private FocusKind NextBreak() => Done > 0 && Done % Math.Max(1, Settings.Every) == 0 ? FocusKind.LongBreak : FocusKind.ShortBreak;
    public void Choose(FocusKind k) { if (k == Kind && !Started) return; Log(false); Set(k); }
    public void StartCustom(double minutes) { Log(false); Set(FocusKind.Focus); _total = TimeSpan.FromMinutes(minutes); Start(); _hub.Toast($"Enfoque de {minutes:0.#} minutos en marcha", "Ver", () => _hub.OpenTool("focus")); }
    /// <summary>Tras cambiar las duraciones; si ya corre, la fase actual conserva la suya.</summary>
    public void SettingsChanged() { _hub.State.Set("focus.settings", Settings); if (!Started) _total = Planned(Kind); Changed?.Invoke(); }

    private void Set(FocusKind k) { _run.Reset(); _end.Stop(); _before = TimeSpan.Zero; Started = false; if (Kind == FocusKind.LongBreak && k == FocusKind.Focus) Done = 0; Kind = k; _total = Planned(k); Save(); }

    /// <summary>Lo interrumpido también se anota si duró al menos un minuto.</summary>
    private void Log(bool completed) { if (Started && (completed || Elapsed.TotalSeconds >= 60)) _hub.FocusLog.Add(Kind, _since, (int)Math.Round((completed ? _total : Elapsed).TotalSeconds), completed || Kind == FocusKind.Free); }

    private void Finish()
    {
        Log(true); var ended = Kind; if (ended == FocusKind.Focus) Done++;
        var next = ended == FocusKind.Focus ? NextBreak() : FocusKind.Focus; Set(next);
        var auto = next == FocusKind.Focus ? Settings.AutoFocus : Settings.AutoBreak;
        if (Settings.Sound) (ended == FocusKind.Focus ? SystemSounds.Asterisk : SystemSounds.Exclamation).Play();
        if (Settings.Notify) _hub.Balloon(ended == FocusKind.Focus ? "Enfoque terminado" : "Se acabó el descanso", ended == FocusKind.Focus ? $"{Name(next)} de {Planned(next).TotalMinutes:0.#} min{(auto ? " en marcha" : ". Haz clic para empezarlo")}." : auto ? "El siguiente enfoque ya está en marcha." : "Haz clic para empezar el siguiente enfoque.", () => { if (!auto && !Running) Start(); _hub.OpenTool("focus"); });
        if (auto) Start();
    }

    private void Save() { _hub.State.Set("focus.state", new FocusState { Kind = Kind, Left = (Kind == FocusKind.Free ? Elapsed : _total - Elapsed).TotalSeconds, Total = _total.TotalSeconds, Done = Done, Started = Started, At = DateTime.Now }); Changed?.Invoke(); }

    public void ToggleWindow() { if (_window is { IsVisible: true }) { _window.Hide(); return; } (_window ??= new FocusWindow(this)).Open(); }
    public void Dispose() { if (Started) { Pause(); Save(); } _end.Stop(); }
}
