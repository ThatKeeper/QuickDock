using QuickDock.Core.Automations;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App.Services;

public sealed class AutomationHost(Hub hub) : IAutomationHost
{
    public TemplateContext CreateContext() => hub.Expansion.Context(hub.TargetApp);
    public Task<IReadOnlyDictionary<string, string>?> AskFieldsAsync(string title, IReadOnlyList<FieldSpec> fields) => hub.AskAsync(title, fields);

    public async Task InsertAsync(string text, int cursorBack, InsertMethod method) { Check(); await hub.Inserter.InsertTextAsync(text, cursorBack, method); }

    private Snippet Snippet(string name) => hub.Snippets.All().FirstOrDefault(s => s.Name == name) ?? throw new AutomationException($"No existe el snippet «{name}».");
    public string SnippetTemplate(string name) => Snippet(name) is { Literal: false } s ? s.Content : "";
    public async Task InsertSnippetAsync(string name, IReadOnlyDictionary<string, string> values) { Check(); await hub.Expansion.RunSnippetAsync(Snippet(name), null, hub.Target, hub.TargetApp, values); }

    public async Task PasteClipAsync(int position)
    {
        Check();
        var c = hub.Clips.List(new() { Limit = 1, Offset = position - 1, PinnedFirst = false }).FirstOrDefault() ?? throw new AutomationException("El historial no tiene tantos elementos.");
        await hub.Inserter.PasteAsync(hub.Content(hub.Clips.Get(c.Id)!, false), false);
    }

    public async Task<string?> CopySelectionAsync() { Check(); return await hub.Inserter.CopySelectionAsync(restore: false); }
    public string? ClipboardText() => hub.Clipboard.GetText();
    public Task SetClipboardAsync(string text) { hub.Clipboard.Set(new() { Text = text }); return Task.CompletedTask; }
    public Task OpenAsync(string target, string arguments)
    {
        try { Shell.Open(target, arguments); }
        catch (System.ComponentModel.Win32Exception e) { throw new AutomationException($"No se pudo abrir «{target}»: {e.Message}"); }
        return Task.CompletedTask;
    }
    public Task SendKeysAsync(string combo) { Check(); return hub.Inserter.SendKeysAsync(combo); }
    public void SaveFavorite(string text) => hub.Favorites.Set(FavoriteKinds.Clip, hub.Clips.Add(new ClipCapture { Text = text, SourceApp = hub.TargetApp }).ToString(), true);
    public void Notify(string text) => hub.Toast(text);

    /// <summary>Escribir en la propia QuickDock o en una ventana elevada no haría nada: mejor decirlo.</summary>
    private static void Check()
    {
        var h = WindowInfo.Foreground;
        if (WindowInfo.IsOwn(h)) throw new AutomationException("Necesita otra ventana activa. Lánzala con su atajo, su disparador o desde el lanzador.");
        if (WindowInfo.IsOutOfReach(h)) throw new AutomationException("La ventana se ejecuta como administrador y Windows no permite escribir en ella.");
    }
}
