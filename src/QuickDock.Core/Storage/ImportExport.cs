using System.Text.Json;
using QuickDock.Core.Models;

namespace QuickDock.Core.Storage;

public sealed class ExportPackage
{
    public string Format { get; set; } = "quickdock";
    public int Version { get; set; } = 1;
    public List<Snippet>? Snippets { get; set; }
    public List<Automation>? Automations { get; set; }
    public List<Template>? Templates { get; set; }
    public AppSettings? Settings { get; set; }
}

public sealed record ImportResult(int Snippets, int Automations, int Skipped, AppSettings? Settings, int Templates = 0);

public static class ImportExport
{
    public static string Export(SnippetRepository sn, AutomationRepository au, AppSettings? settings, bool includeProfile, TemplateRepository? te = null)
    {
        var pack = new ExportPackage { Snippets = sn.All(), Automations = au.All(), Templates = te?.All() };
        if (settings is not null)
        {
            pack.Settings = Json.Read<AppSettings>(Json.Write(settings))!;
            if (!includeProfile) pack.Settings.Profile = [];
        }
        return JsonSerializer.Serialize(pack, Json.Options);
    }

    public static string Export(IEnumerable<Template> templates) => JsonSerializer.Serialize(new ExportPackage { Templates = [.. templates] }, Json.Options);

    /// <summary>
    /// Nunca sobrescribe: lo que repite disparador (o nombre, si no tiene) se omite.
    /// Las automatizaciones entran desactivadas porque pueden abrir programas.
    /// </summary>
    public static ImportResult Import(string json, SnippetRepository sn, AutomationRepository au, TemplateRepository? te = null)
    {
        ExportPackage pack;
        try { pack = JsonSerializer.Deserialize<ExportPackage>(json, Json.Options) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FormatException("El archivo no es un JSON válido de QuickDock.", e); }
        if (pack.Format != "quickdock") throw new FormatException("El archivo no es una exportación de QuickDock.");
        if (pack.Version > 1) throw new FormatException("El archivo procede de una versión más nueva de QuickDock.");
        int s = 0, a = 0, t = 0, skipped = 0;
        var triggers = sn.All().Select(x => x.Trigger).Concat(au.All().Select(x => x.Trigger)).Concat(te?.All().Select(x => x.Trigger) ?? []).Where(t => t.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var snNames = sn.All().Select(x => x.Name).ToHashSet();
        var auNames = au.All().Select(x => x.Name).ToHashSet();
        foreach (var x in pack.Snippets ?? [])
        {
            if (x.Trigger.Length > 0 ? !triggers.Add(x.Trigger) : !snNames.Add(x.Name)) { skipped++; continue; }
            x.Id = 0; sn.Save(x); s++;
        }
        foreach (var x in pack.Automations ?? [])
        {
            if (x.Trigger.Length > 0 ? !triggers.Add(x.Trigger) : !auNames.Add(x.Name)) { skipped++; continue; }
            x.Id = 0; x.Enabled = false; au.Save(x); a++;
        }
        var teNames = te?.All().Select(x => x.Name).ToHashSet();
        foreach (var x in te is null ? [] : pack.Templates ?? [])
        {
            if (!teNames!.Add(x.Name)) { skipped++; continue; }
            if (x.Trigger.Length > 0 && !triggers.Add(x.Trigger)) x.Trigger = ""; // la plantilla sirve aunque su disparador esté cogido
            x.Id = 0; te!.Save(x); t++;
        }
        return new ImportResult(s, a, skipped, pack.Settings?.Upgrade(), t);
    }
}
