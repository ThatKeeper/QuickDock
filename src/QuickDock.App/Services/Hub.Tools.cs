using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using QuickDock.App.Floating;
using QuickDock.App.Tools;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Services;

/// <summary>Lo que comparten las herramientas: sus datos, el envío de resultados al portapapeles y los servicios que siguen vivos sin ventana.</summary>
public sealed partial class Hub
{
    public DocumentRepository Documents { get; private set; } = null!;
    public TemplateRepository Templates { get; private set; } = null!;
    public ReminderRepository Reminders { get; private set; } = null!;
    public FocusRepository FocusLog { get; private set; } = null!;
    public HistoryRepository History { get; private set; } = null!;
    public StateStore State { get; private set; } = null!;
    public FocusService Focus { get; private set; } = null!;
    public ReminderService Alerts { get; private set; } = null!;
    public Eyedropper Eyedropper { get; private set; } = null!;

    private void InitTools()
    {
        Documents = new(Db); Templates = new(Db); Reminders = new(Db); FocusLog = new(Db); History = new(Db); State = new(Db);
        if (!State.Get<HashSet<string>>("seeded").Contains("templates")) { Db.Transaction(() => { foreach (var t in Seeds.Templates()) Templates.Save(t); }); State.Set("seeded", new HashSet<string> { "templates" }); }
        Focus = new(this); Alerts = new(this); Eyedropper = new(this);
    }
    private void StartTools() { SystemEvents.TimeChanged += OnTime; _ui.BeginInvoke(DispatcherPriority.Background, Alerts.Start); }
    private void OnTime(object? s, EventArgs e) => _ui.BeginInvoke(Alerts.Check);
    private void DisposeTools() { SystemEvents.TimeChanged -= OnTime; Focus.Dispose(); Alerts.Dispose(); Eyedropper.Dispose(); }

    private void BindTools()
    {
        foreach (var t in Toolbox.All) Bind("module:" + t.Id, () => OpenTool(t.Id));
        foreach (var a in Toolbox.Actions.Where(a => a.Hotkey)) Bind("action:" + a.Id, () => { CaptureTarget(); a.Run(this); });
    }
    private void AddToolItems(ContextMenu m)
    {
        m.Items.Add(new Separator());
        m.Items.Add(Controls.Ui.Item("Cuentagotas", () => Eyedropper.Pick()));
        m.Items.Add(Controls.Ui.Item(Focus.Running ? $"Pausar enfoque ({FocusService.Clock(Focus.Shown)})" : Focus.Started ? $"Reanudar enfoque ({FocusService.Clock(Focus.Shown)})" : "Empezar enfoque", Focus.Toggle));
        m.Items.Add(Controls.Ui.Item("Nuevo recordatorio", () => OpenTool("remind", "new")));
    }

    /// <summary>Snippets activos y plantillas, para insertar desde la paleta.</summary>
    public IEnumerable<Snippet> Insertable() => Snippets.All().Concat(Templates.All().Select(t => t.AsSnippet()));

    /// <param name="arg">Lo interpreta cada herramienta: «clip», «new», un identificador…</param>
    public void OpenTool(string id, string? arg = null) => OpenMain(arg is null ? id : $"{id}/{arg}");

    /// <summary>Copia un resultado y lo deja también en el historial de QuickDock, con las mismas reglas que lo copiado en cualquier app.</summary>
    /// <param name="secret">No entra en ningún historial, tampoco en el de Windows.</param>
    public void Publish(string text, string toast = "Copiado", bool secret = false, string? html = null)
    {
        if (text.Length == 0) { Toast("No hay nada que copiar"); return; }
        try { Clipboard.Set(new() { Text = text, Private = secret, Html = html is null ? null : ClipboardService.HtmlFormat(html) }); }
        catch (System.Runtime.InteropServices.ExternalException e) { Toast(e.Message); return; }
        Toast(toast);
        if (!secret && !Paused && Settings.ClipboardEnabled && text.Length <= 5_000_000) Task.Run(() => OnCaptured(new() { Text = text, SourceApp = "QuickDock" }));
    }

    /// <summary>Inserta en la app que está detrás de la ventana principal. Sin ninguna, lo copia.</summary>
    public Task InsertBehindAsync(Snippet s) { Target = WindowInfo.Behind(WindowInfo.Foreground); TargetApp = Target == 0 ? "" : WindowInfo.AppName(Target); return RunSnippetAsync(s); }
    /// <summary>Rellena los campos y deja el resultado en el portapapeles.</summary>
    public Task CopySnippetAsync(Snippet s) { Target = 0; TargetApp = ""; return RunSnippetAsync(s); }

    public void PublishImage(byte[] png, string toast = "Imagen copiada")
    {
        try { Clipboard.Set(new() { Png = png }); }
        catch (System.Runtime.InteropServices.ExternalException e) { Toast(e.Message); return; }
        Toast(toast);
        if (Paused || !Settings.ClipboardEnabled || !Settings.CaptureImages) return;
        Task.Run(() => { var c = new ClipCapture { ImagePng = png, SourceApp = "QuickDock" }; if (ClipboardService.FinishImage(c, Settings.MaxImageMb)) OnCaptured(c); });
    }
}
