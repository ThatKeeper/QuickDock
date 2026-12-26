using System.Globalization;
using System.Media;
using System.Windows.Threading;
using QuickDock.App.Floating;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;

namespace QuickDock.App.Services;

/// <summary>Avisa a su hora con un único temporizador puesto para el próximo. No depende de la ventana principal.</summary>
public sealed class ReminderService : IDisposable
{
    private readonly Hub _hub;
    private readonly DispatcherTimer _next = new(DispatcherPriority.Normal);
    private ReminderWindow? _window;
    private bool _checking;

    public ReminderService(Hub hub) { _hub = hub; _next.Tick += (_, _) => Check(); }
    public void Start() { _hub.Reminders.Changed += Arm; Check(); }

    private void Arm()
    {
        if (!_next.Dispatcher.CheckAccess()) { _next.Dispatcher.BeginInvoke(Arm); return; }
        _next.Stop(); if (_checking || _hub.Reminders.NextDue() is not { } due) return;
        var wait = due - DateTime.Now; // como mucho una hora: así un cambio de reloj no lo despista
        _next.Interval = wait < TimeSpan.FromMilliseconds(50) ? TimeSpan.FromMilliseconds(50) : wait > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : wait; _next.Start();
    }

    public void Check()
    {
        _checking = true; List<Reminder> due;
        try { due = _hub.Reminders.ToNotify(DateTime.Now); foreach (var r in due) _hub.Reminders.MarkNotified(r.Id); } finally { _checking = false; }
        Arm();
        if (due.Count == 0) return;
        var tell = due.Where(r => r.Notify).ToList();
        if (due.Any(r => r.Sound)) SystemSounds.Exclamation.Play();
        if (tell.Count == 0) return;
        var late = tell[0].Effective < DateTime.Now.AddMinutes(-2);
        _hub.Balloon(tell.Count == 1 ? tell[0].Title : $"{tell.Count} recordatorios", tell.Count == 1 ? (late ? $"Era {Describe(tell[0].Effective).ToLower()}. " : "") + (tell[0].Description.Length > 0 ? tell[0].Description : "Haz clic para completarlo o posponerlo.") : string.Join("\n", tell.Take(4).Select(r => "• " + r.Title)), () => Show(tell));
        if (_hub.State.Get<ReminderPrefs>("remind.prefs").Window) Show(tell);
    }
    private void Show(List<Reminder> list) => (_window ??= new ReminderWindow()).Show(list);

    public void Add(ParsedReminder p)
    {
        _hub.Reminders.Save(new() { Title = p.Title, Start = p.When, Due = p.When, Repeat = p.Repeat });
        _hub.Toast($"{Describe(p.When)}: {p.Title}", "Ver", () => _hub.OpenTool("remind"));
    }

    public static string Describe(DateTime d)
    {
        var days = (d.Date - DateTime.Today).Days; var c = CultureInfo.CurrentCulture;
        var day = days switch { 0 => "Hoy", 1 => "Mañana", -1 => "Ayer", > 1 and < 7 => c.TextInfo.ToTitleCase(d.ToString("dddd", c)[..1]) + d.ToString("dddd", c)[1..], _ => d.ToString(d.Year == DateTime.Today.Year ? "ddd d MMM" : "d MMM yyyy", c) };
        return $"{day}, {d.ToString("t", c)}";
    }
    public void Dispose() { _hub.Reminders.Changed -= Arm; _next.Stop(); }
}
public sealed class ReminderPrefs { public bool Window { get; set; } = true; }
