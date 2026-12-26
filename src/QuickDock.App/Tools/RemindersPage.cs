using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.Core.Models;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

public sealed class RemindersPage : ToolPage
{
    private readonly TextBox _quick = new() { Tag = "30m Revisar correo · mañana 9:00 Entregar documento · cada lunes 8:00 Reunión", FontSize = 15, Padding = new(12, 10, 12, 10) }, _search = new() { Tag = "Buscar", Width = 180 }; private readonly StackPanel _guess = new(), _list = new() { Margin = new(0, 0, 12, 0) }; private readonly WrapPanel _tabs; private int _filter; private readonly Border _edit = new() { Width = 340, Padding = new(24, 0, 0, 0), BorderThickness = new(1, 0, 0, 0), Margin = new(16, 0, 0, 0), Visibility = Visibility.Collapsed }; private readonly TextBlock _warn = Ui.Text("", "Muted", new(0, 10, 0, 0)); private bool _dirty; private Func<bool> _save = () => true;

    public RemindersPage() : base("remind")
    {
        AutomationProperties.SetName(_quick, "Recordatorio rápido"); AutomationProperties.SetName(_search, "Buscar recordatorios"); _quick.TextChanged += (_, _) => Guess(); _quick.KeyDown += (_, e) => { if (e.Key == Key.Enter && ReminderParser.Parse(_quick.Text) is { Count: > 0 } r) { if (r.Count > 1) { Hub.Toast("Elige cuál de las fechas"); (_guess.Children[0] as Button)?.Focus(); } else Add(r[0]); } };
        _tabs = Ui.Chips(["Pendientes", "Vencidos", "Pospuestos", "Completados", "Todos"], 0, i => { _filter = i; Fill(); }); _tabs.VerticalAlignment = _search.VerticalAlignment = VerticalAlignment.Center; _search.TextChanged += (_, _) => Fill(); _edit.Res(Border.BorderBrushProperty, "Line");
        var prefs = Hub.State.Get<ReminderPrefs>("remind.prefs"); var top = new StackPanel { Children = { _quick, _guess, new DockPanel { Margin = new(0, 14, 0, 8), Children = { _search.Dock(Dock.Right), _tabs } } } }.Dock(Dock.Top);
        var foot = new StackPanel { Children = { _warn, Ui.Check("Mostrar también una ventana con Completar y Posponer", prefs.Window, v => Hub.State.Set("remind.prefs", new ReminderPrefs { Window = v })) } }.Dock(Dock.Bottom);
        var left = new DockPanel { Children = { top, foot, new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } }; Content = new DockPanel { Children = { Head(Ui.Button("Nuevo", () => _ = Open(New("")), "Primary")), _edit.Dock(Dock.Right), left } };
        Loaded += (_, _) => { Hub.Reminders.Changed += Changed; Hub.SettingsChanged += Changed; Fill(); }; Unloaded += (_, _) => { Hub.Reminders.Changed -= Changed; Hub.SettingsChanged -= Changed; };
        PreviewKeyDown += (_, e) => { if (Ctrl(e, Key.S) && _edit.IsVisible) { e.Handled = true; Save(); } else if (e.Key == Key.Escape && _edit.IsVisible) { e.Handled = true; _ = Close(); } };
    }
    private void Changed() => Dispatcher.BeginInvoke(Fill);
    public override void Enter(string? sub) { Fill(); if (sub?.StartsWith("new") == true) _ = Open(New(sub.Length > 4 ? sub[4..] : "")); else if (long.TryParse(sub, out var id) && Hub.Reminders.Get(id) is { } r) _ = Open(r); else Dispatcher.BeginInvoke(() => _quick.Focus()); }
    public override async Task<bool> LeaveAsync() { if (!_dirty) return true; return await ConfirmWindow.AskAsync("Hay cambios sin guardar", "Guárdalos para seguir. Con Cancelar, vuelves al editor.", "Guardar y seguir") && Save(); }

    private void Add(ParsedReminder p) { Hub.Alerts.Add(p); _quick.Clear(); if (_filter is 1 or 2 or 3) ((RadioButton)_tabs.Children[0]).IsChecked = true; }
    private void Guess()
    {
        _guess.Children.Clear(); if (_quick.Text.Trim().Length == 0) return; var all = ReminderParser.Parse(_quick.Text); if (all.Count == 0) { _guess.Children.Add(Ui.Text("Escribe cuándo: 30m, 2h, mañana 9:00, viernes 10:00, cada día 18:00…", "Muted", new(12, 6, 0, 0))); return; } if (all.Count > 1) _guess.Children.Add(Ui.Text("Esa fecha se puede leer de dos formas. ¿Cuál es?", "Muted", new(12, 8, 0, 2)));
        foreach (var p in all) { var b = Ui.Button(p.Title, () => Add(p), "Quiet"); b.Content = Ui.Row(Ui.Icon("\uEA8F", 13), Ui.Text($"{ReminderService.Describe(p.When)}{(p.Repeat.Kind == RepeatKind.None ? "" : " · " + p.Repeat.Describe().ToLower())}: {p.Title}"), Ui.Text(all.Count > 1 ? p.Note : "Enter lo crea", "Muted")); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new(0, 4, 0, 0); _guess.Children.Add(b); }
    }

    private void Fill()
    {
        _list.Children.Clear(); var now = DateTime.Now; var all = Hub.Reminders.All(); var q = TextNormalizer.Fold(_search.Text.Trim()); bool Late(Reminder r) => r.DoneAt is null && r.Effective < now; var n = all.Count(Late); ((RadioButton)_tabs.Children[1]).Content = n > 0 ? $"Vencidos ({n})" : "Vencidos";
        var shown = all.Where(r => _filter switch { 0 => r.DoneAt is null, 1 => Late(r), 2 => r.DoneAt is null && r.SnoozedUntil is not null, 3 => r.DoneAt is not null, _ => true } && (q == "" || new[] { r.Title, r.Description, r.Category }.Any(t => TextNormalizer.Fold(t).Contains(q)))).ToList();
        _warn.Text = QuickDock.Windows.Autostart.Enabled ? "" : "QuickDock tiene que estar abierto para avisarte. Puedes hacer que se inicie con Windows en Configuración."; _warn.Visibility = _warn.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; if (shown.Count == 0) { _list.Children.Add(Ui.Text(q != "" ? "Nada coincide con la búsqueda." : _filter switch { 1 => "Nada vencido.", 2 => "Nada pospuesto.", 3 => "Aún no has completado ninguno.", _ => "Sin recordatorios. Escribe arriba qué y cuándo." }, "Muted", new(0, 20, 0, 0))); return; }
        string Group(Reminder r) => r.DoneAt is not null ? "Completados" : Late(r) ? "Vencidos" : r.Effective.Date == now.Date ? "Hoy" : r.Effective.Date == now.Date.AddDays(1) ? "Mañana" : r.Effective.Date < now.Date.AddDays(7) ? "Esta semana" : "Más adelante";
        foreach (var g in shown.Take(300).GroupBy(Group)) { _list.Children.Add(Ui.Text(g.Key, "Muted", new(0, _list.Children.Count == 0 ? 0 : 16, 0, 4))); foreach (var r in g) _list.Children.Add(Row(r, Late(r))); }
    }
    private FrameworkElement Row(Reminder r, bool late)
    {
        var check = Ui.Button(r.DoneAt is null ? "\uEA3A" : "\uE930", () => { }, "IconButton", r.Repeats && r.DoneAt is null ? "Completar y pasar al siguiente" : r.DoneAt is null ? "Completar" : "Volver a pendientes"); check.FontSize = 18; check.VerticalAlignment = VerticalAlignment.Center; check.Res(ForegroundProperty, r.DoneAt is null ? "Muted" : "Good"); AutomationProperties.SetName(check, $"{check.ToolTip}: {r.Title}"); check.Click += (_, _) => { if (r.DoneAt is null) { Hub.Reminders.Complete(r); if (r.Repeats) Hub.Toast("El siguiente: " + ReminderService.Describe(r.Due).ToLower()); } else Hub.Reminders.Reopen(r); };
        var t = Ui.Text(r.Title); if (r.DoneAt is not null) { t.TextDecorations = TextDecorations.Strikethrough; t.Opacity = 0.6; } var bits = new List<string> { r.DoneAt is { } d ? "Completado " + ClipVm.Ago(d) : ReminderService.Describe(r.Effective) }; if (r.SnoozedUntil is not null && r.DoneAt is null) bits.Add("pospuesto"); if (r.Repeats) bits.Add(r.Repeat.Describe().ToLower()); if (r.Category.Length > 0) bits.Add(r.Category);
        var meta = Ui.Text(bits[0], "Muted"); if (late) meta.Inlines.FirstInline.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Danger"); foreach (var b in bits.Skip(1)) meta.Inlines.Add(new System.Windows.Documents.Run("  ·  " + b)); var body = Ui.Stack(t, meta); if (r.Description.Length > 0) { var x = Ui.Text(r.Description, "Muted"); x.MaxHeight = 34; x.TextTrimming = TextTrimming.CharacterEllipsis; body.Children.Add(x); }
        var main = Ui.Button("Editar " + r.Title, () => _ = Open(r), "Quiet"); main.Content = r.Priority == Priority.High && r.DoneAt is null ? new DockPanel { Children = { High().Dock(Dock.Right), body } } : body; main.HorizontalContentAlignment = HorizontalAlignment.Stretch; main.Padding = new(8, 7, 8, 7);
        var later = Ui.Button("\uE823", () => { }, "IconButton", "Posponer"); later.Click += (_, _) => ReminderWindow.SnoozeMenu(later, r); later.Visibility = r.DoneAt is null ? Visibility.Visible : Visibility.Hidden;
        var more = Ui.Menu("", () => [Ui.Item("Duplicar", () => _ = Open(new() { Title = r.Title, Description = r.Description, Category = r.Category, Priority = r.Priority, Start = Soon(r.Due), Due = Soon(r.Due), Repeat = r.Repeat, Sound = r.Sound, Notify = r.Notify })), Ui.Item("Copiar", () => Hub.Publish($"{r.Title} ({ReminderService.Describe(r.Effective).ToLower()})" + (r.Description.Length > 0 ? "\n" + r.Description : ""))), new Separator(), Ui.Item("Eliminar", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{r.Title}»?", r.Repeats ? "Se elimina con todas sus repeticiones." : "No se puede deshacer.", "Eliminar")) { Hub.Reminders.Delete(r.Id); if (_edit.Tag is long id && id == r.Id) { _dirty = false; _ = Close(); } } })], "IconButton", "Más acciones"); more.Content = "\uE712";
        return new DockPanel { Children = { check, Ui.Row(later, more).Dock(Dock.Right), main } };
        static TextBlock High() { var i = Ui.Text("Prioridad alta", "Muted"); i.VerticalAlignment = VerticalAlignment.Center; i.Res(TextBlock.ForegroundProperty, "Danger"); return i; }
    }
    private static DateTime Soon(DateTime d) { while (d <= DateTime.Now) d = d.AddDays(1); return d; }
    private static Reminder New(string text) { var p = ReminderParser.Parse(text).FirstOrDefault(); var at = p?.When ?? new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, 0, 0).AddHours(1); return new() { Title = p?.Title ?? text, Start = at, Due = at, Repeat = p?.Repeat ?? Repeat.Never }; }

    // ── Editor ────────────────────────────────────────────────────────────
    private bool Save() { if (!_save()) return false; _dirty = false; _edit.Visibility = Visibility.Collapsed; Hub.Toast("Guardado"); return true; }
    private async Task Close() { if (await LeaveAsync()) _edit.Visibility = Visibility.Collapsed; }
    private async Task Open(Reminder r)
    {
        if (_edit.IsVisible && !await LeaveAsync()) return; var c = CultureInfo.CurrentCulture; var title = new TextBox { Text = r.Title, Tag = "Revisar el correo" }; var desc = new TextBox { Text = r.Description, Height = 80 }.Res(StyleProperty, "Area"); var cat = new ComboBox { IsEditable = true, Text = r.Category, ItemsSource = Hub.Reminders.All().Select(x => x.Category).Concat(["Trabajo", "Personal", "Salud", "Pagos"]).Where(x => x.Length > 0).Distinct().ToList() };
        var date = new TextBox { Text = r.Start.ToString("d", c), Tag = c.DateTimeFormat.ShortDatePattern }; var time = new TextBox { Text = r.Start.ToString("t", c), Tag = "9:00" }; var when = Ui.Text("", "Muted", new(0, 6, 0, 0)); var prio = Ui.Combo(["Baja", "Normal", "Alta"], (int)r.Priority, _ => _dirty = true); var kind = Ui.Combo(["Una vez", "Cada día", "Cada semana", "Cada mes", "Cada N días"], (int)r.Repeat.Kind, _ => { }); var every = new TextBox { Text = r.Repeat.Every.ToString() }; var everyBox = Ui.Field("Cada cuántos días", every); var days = new WrapPanel { Margin = new(0, 8, 0, 0) };
        var order = Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)c.DateTimeFormat.FirstDayOfWeek + i) % 7)).ToList(); foreach (var d in order) { var b = new CheckBox { Content = c.DateTimeFormat.GetAbbreviatedDayName(d), Tag = d, IsChecked = r.Repeat.Days?.Contains(d) == true, Margin = new(0, 0, 12, 6) }; b.Click += (_, _) => Show(); days.Children.Add(b); } var notify = Ui.Check("Avisar", r.Notify, _ => _dirty = true); var sound = Ui.Check("Con sonido", r.Sound, _ => _dirty = true);
        DateTime? When() => DateTime.TryParse(date.Text, c, DateTimeStyles.None, out var d) && DateTime.TryParse(time.Text, c, DateTimeStyles.NoCurrentDateDefault, out var h) ? d.Date + h.TimeOfDay : null;
        Repeat Rep() => new((RepeatKind)kind.SelectedIndex, kind.SelectedIndex == 4 && int.TryParse(every.Text, out var n) ? Math.Clamp(n, 1, 3650) : (RepeatKind)kind.SelectedIndex == r.Repeat.Kind ? r.Repeat.Every : 1, kind.SelectedIndex == 2 && days.Children.Cast<CheckBox>().Where(x => x.IsChecked == true).Select(x => (DayOfWeek)x.Tag).ToList() is { Count: > 0 } l ? l : null);
        DateTime? First() { if (When() is not { } w) return null; var rep = Rep(); return rep.Days is { Count: > 0 } || w <= DateTime.Now ? rep.Next(w, DateTime.Now > w ? DateTime.Now : w.AddTicks(-1)) ?? (rep.Kind == RepeatKind.None ? w : null) : w; }
        void Show() { _dirty = true; everyBox.Visibility = kind.SelectedIndex == 4 ? Visibility.Visible : Visibility.Collapsed; days.Visibility = kind.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed; var f = First(); when.Text = f is null ? "No entiendo la fecha o la hora." : f <= DateTime.Now ? "Esa hora ya pasó: avisará en cuanto lo guardes." : (kind.SelectedIndex == 0 ? "" : "Primera vez: ") + ReminderService.Describe(f.Value); when.Res(TextBlock.ForegroundProperty, f is null ? "Danger" : "Muted"); }
        foreach (var t in new[] { title, desc }) t.TextChanged += (_, _) => _dirty = true; foreach (var t in new[] { date, time, every }) t.TextChanged += (_, _) => Show(); kind.SelectionChanged += (_, _) => Show(); cat.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => { if (cat.Text != r.Category) _dirty = true; }));
        var cal = Ui.Button("\uE787", () => { }, "IconButton", "Elegir en el calendario"); cal.Click += (_, _) => { var k = new System.Windows.Controls.Calendar { SelectedDate = When(), DisplayDate = When() ?? DateTime.Today }; var p = new System.Windows.Controls.Primitives.Popup { PlacementTarget = cal, StaysOpen = false, Child = k, IsOpen = true }; k.SelectedDatesChanged += (_, _) => { date.Text = k.SelectedDate?.ToString("d", c) ?? date.Text; p.IsOpen = false; Mouse.Capture(null); }; };
        _save = () =>
        {
            if (title.Text.Trim() == "") { Hub.Toast("Escribe qué hay que recordar"); title.Focus(); return false; } if (First() is not { } due) { Hub.Toast("Revisa la fecha y la hora"); date.Focus(); return false; }
            var moved = due != r.Due || r.Id == 0; r.Title = title.Text.Trim(); r.Description = desc.Text.Trim(); r.Category = cat.Text.Trim(); r.Priority = (Priority)prio.SelectedIndex; r.Repeat = Rep(); r.Start = When()!.Value; r.Notify = notify.IsChecked == true; r.Sound = sound.IsChecked == true; if (moved) { r.Due = due; r.SnoozedUntil = null; r.Notified = false; r.DoneAt = null; } r.Id = Hub.Reminders.Save(r); return true;
        };
        static Grid Two(UIElement a, UIElement b) => new() { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { a, b.At(2) } };
        var form = new StackPanel { Margin = new(0, 0, 12, 0), Children = { Ui.Text(r.Id == 0 ? "Nuevo recordatorio" : "Editar recordatorio", "Heading"), Ui.Field("Título", title), Two(Ui.Field("Fecha", new DockPanel { Children = { cal.Dock(Dock.Right), date } }), Ui.Field("Hora", time)), when, Ui.Field("Repetir", kind), everyBox, days, Two(Ui.Field("Prioridad", prio), Ui.Field("Categoría", cat)), Ui.Field("Descripción", desc), notify.Gap(0, 12, 0, 4), sound } }; AutomationProperties.SetName(date, "Fecha");
        _edit.Tag = r.Id; _edit.Child = new DockPanel { Children = { Ui.Row(Ui.Button("Guardar", () => Save(), "Primary", "Ctrl+S"), Ui.Button("Cancelar", () => { _dirty = false; _edit.Visibility = Visibility.Collapsed; })).Gap(0, 12).Dock(Dock.Bottom), new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } };
        Show(); _dirty = r.Id == 0 && r.Title.Length > 0; _edit.Visibility = Visibility.Visible; Motion.Cascade(form, x: 24, y: 0, spread: 0.3); _ = Dispatcher.BeginInvoke(() => { title.Focus(); title.CaretIndex = title.Text.Length; });
    }
}
