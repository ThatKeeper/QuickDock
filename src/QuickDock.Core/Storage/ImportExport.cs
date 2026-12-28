using System.Text.Json;
using System.Text.RegularExpressions;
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

/// <param name="Snippets">Los nuevos. Los que cambian uno propio van en <see cref="Replaced"/> y <see cref="Combined"/>.</param>
public sealed record ImportResult(int Snippets, int Automations, int Skipped, AppSettings? Settings, int Templates = 0, int Replaced = 0, int Combined = 0, int WithoutTrigger = 0);

public enum ImportAction { Skip, Replace, Combine, KeepBoth }

/// <summary>Un elemento del archivo. Si choca con uno propio, <see cref="Action"/> dice qué hacer.</summary>
public sealed class ImportItem
{
    internal IShareable Incoming { get; init; } = null!;
    internal IShareable? Mine { get; set; }
    /// <summary>Uno de <see cref="FavoriteKinds"/>.</summary>
    public string Kind => ImportExport.KindOf(Incoming);
    public string Name => Incoming.Name;
    public string ExistingName => Mine?.Name ?? "";
    /// <summary>false: solo coincide el disparador.</summary>
    public bool ByName => Mine is not null && ImportExport.Eq(Name, Mine.Name);
    /// <summary>Una imagen no se puede unir con texto ni con otra imagen.</summary>
    public bool CanCombine => Incoming is not Snippet { Image: not null } && Mine is not Snippet { Image: not null };
    public ImportAction Action { get; set; }
}

/// <summary>Lo que haría una importación. No se escribe nada hasta <see cref="ImportExport.Apply"/>.</summary>
public sealed class ImportPlan
{
    internal List<ImportItem> New { get; } = [];
    /// <summary>Repetidos exactos: no hay nada que decidir.</summary>
    internal int Identical { get; set; }
    public List<ImportItem> Conflicts { get; } = [];
    public AppSettings? Settings { get; internal init; }
}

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

    /// <summary>Importa sin preguntar: lo que ya existe se omite.</summary>
    public static ImportResult Import(string json, SnippetRepository sn, AutomationRepository au, TemplateRepository? te = null) => Apply(Plan(json, sn, au, te), sn, au, te);

    /// <summary>Lee el archivo y busca lo que ya existe, por nombre o por disparador.</summary>
    public static ImportPlan Plan(string json, SnippetRepository sn, AutomationRepository au, TemplateRepository? te = null)
    {
        ExportPackage pack;
        try { pack = JsonSerializer.Deserialize<ExportPackage>(json, Json.Options) ?? throw new JsonException(); }
        catch (JsonException e) { throw new FormatException("El archivo no es un JSON válido de QuickDock.", e); }
        if (pack.Format != "quickdock") throw new FormatException("El archivo no es una exportación de QuickDock.");
        if (pack.Version > 1) throw new FormatException("El archivo procede de una versión más nueva de QuickDock.");
        var plan = new ImportPlan { Settings = pack.Settings?.Upgrade() };
        Match(plan, pack.Snippets, sn.All()); Match(plan, pack.Automations, au.All());
        if (te is not null) Match(plan, pack.Templates, te.All());
        return plan;
    }

    /// <summary>
    /// Aplica el plan entero o nada. Ningún disparador ni atajo queda repetido.
    /// Las automatizaciones que entran o cambian quedan desactivadas porque pueden abrir programas.
    /// </summary>
    public static ImportResult Apply(ImportPlan plan, SnippetRepository sn, AutomationRepository au, TemplateRepository? te = null)
    {
        int s = 0, a = 0, t = 0, skipped = plan.Identical, replaced = 0, combined = 0, bare = 0;
        sn.Db.Transaction(() =>
        {
            // Se vuelve a leer: pudo cambiar mientras se elegía qué hacer
            List<IShareable> mine = [.. sn.All(), .. au.All(), .. te?.All() ?? []];
            var triggers = mine.Select(x => x.Trigger).ToList(); var hotkeys = mine.Select(x => x.Hotkey).ToList();
            void Save(IShareable x)
            {
                switch (x)
                {
                    case Snippet v: sn.Save(v); break;
                    case Automation v: v.Enabled = false; au.Save(v); break;
                    case Template v: te!.Save(v); break;
                }
                triggers.Add(x.Trigger); hotkeys.Add(x.Hotkey);
            }
            void Add(IShareable x)
            {
                if (Taken(triggers, x.Trigger)) { x.Trigger = ""; bare++; }
                if (Taken(hotkeys, x.Hotkey)) x.Hotkey = "";
                x.Id = 0; Save(x); mine.Add(x);
                if (x is Snippet) s++; else if (x is Automation) a++; else t++;
            }
            var late = new List<IShareable>(); // lo nuevo, al final: lo reemplazado puede dejar libre su disparador
            foreach (var c in plan.Conflicts)
            {
                var x = c.Incoming; var old = mine.FirstOrDefault(m => KindOf(m) == c.Kind && m.Id == c.Mine!.Id);
                if (c.Action == ImportAction.Skip || c.Action == ImportAction.Combine && !c.CanCombine) { skipped++; continue; }
                if (old is null) { late.Add(x); continue; }
                if (c.Action == ImportAction.KeepBoth)
                {
                    x.Name = FreeName(x.Name, mine.Concat(late).Where(m => KindOf(m) == c.Kind).Select(m => m.Name)); late.Add(x); continue;
                }
                triggers.Remove(old.Trigger); hotkeys.Remove(old.Hotkey);
                if (c.Action == ImportAction.Replace)
                {
                    if (Taken(triggers, x.Trigger)) { x.Trigger = old.Trigger; x.Options = old.Options; }
                    if (Taken(hotkeys, x.Hotkey)) x.Hotkey = old.Hotkey;
                    x.Id = old.Id; Save(x); mine[mine.IndexOf(old)] = x; replaced++;
                }
                else
                {
                    if (old.Trigger.Length == 0 && x.Trigger.Length > 0 && !Taken(triggers, x.Trigger)) { old.Trigger = x.Trigger; old.Options = x.Options; }
                    if (old.Hotkey.Length == 0 && !Taken(hotkeys, x.Hotkey)) old.Hotkey = x.Hotkey;
                    if (string.IsNullOrWhiteSpace(old.Description)) old.Description = x.Description;
                    Combine(old, x); Save(old); combined++;
                }
            }
            foreach (var x in plan.New.Select(i => i.Incoming).Concat(late)) Add(x);
        });
        return new ImportResult(s, a, skipped, plan.Settings, t, replaced, combined, bare);
    }

    internal static string KindOf(IShareable x) => x switch { Snippet => FavoriteKinds.Snippet, Automation => FavoriteKinds.Automation, _ => FavoriteKinds.Template };
    internal static bool Eq(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    private static bool Taken(List<string> used, string v) => v.Length > 0 && used.Contains(v, StringComparer.OrdinalIgnoreCase);

    /// <summary>Cada elemento propio casa con uno solo del archivo, primero con el que más se le parece.</summary>
    private static void Match<T>(ImportPlan plan, List<T>? incoming, List<T> mine) where T : class, IShareable
    {
        var items = (incoming ?? []).Select(x => new ImportItem { Incoming = x }).ToList(); var free = new List<T>(mine);
        static bool Trigger(IShareable a, IShareable b) => a.Trigger.Length > 0 && Eq(a.Trigger, b.Trigger);
        foreach (var same in new Func<IShareable, IShareable, bool>[] { (a, b) => Eq(a.Name, b.Name) && Eq(a.Trigger, b.Trigger), (a, b) => Eq(a.Name, b.Name), Trigger })
            foreach (var i in items.Where(i => i.Mine is null))
                if (free.FirstOrDefault(m => same(i.Incoming, m)) is { } m) { i.Mine = m; free.Remove(m); }
        foreach (var i in items)
            if (i.Mine is null) plan.New.Add(i);
            else if (Print((T)i.Incoming) == Print((T)i.Mine)) plan.Identical++;
            else plan.Conflicts.Add(i);
    }

    /// <summary>El elemento sin lo que cambia con el uso o al importar, para saber si dos son iguales.</summary>
    private static string Print<T>(T item) where T : class
    {
        var x = Json.Read<T>(Json.Write(item))!;
        switch (x)
        {
            case Snippet s: s.Id = 0; s.UseCount = 0; s.LastUsed = null; break;
            case Automation a: a.Id = 0; a.RunCount = 0; a.LastRun = null; a.Enabled = false; break;
            case Template t: t.Id = 0; t.UseCount = 0; t.LastUsed = null; t.CreatedAt = t.UpdatedAt = default; break;
        }
        return Json.Write(x);
    }

    private static string FreeName(string name, IEnumerable<string> used)
    {
        var taken = used.ToHashSet(StringComparer.OrdinalIgnoreCase); var root = Regex.Replace(name, @" \(\d+\)$", "");
        for (var n = 2; ; n++) if (!taken.Contains($"{root} ({n})")) return $"{root} ({n})";
    }

    private static void Combine(IShareable mine, IShareable other)
    {
        switch (mine, other)
        {
            case (Snippet a, Snippet b):
                static string Raw(Snippet s) => s.Literal ? s.Content.Replace("{", "{{").Replace("}", "}}") : s.Content;
                // Si solo uno es literal, sus llaves se escapan para que sigan insertándose tal cual
                if (a.Literal != b.Literal) { a.Content = Join(Raw(a), Raw(b)); a.Literal = false; } else a.Content = Join(a.Content, b.Content);
                break;
            case (Template a, Template b):
                a.Content = Join(a.Content, b.Content);
                a.Tags = string.Join(", ", (a.Tags + "," + b.Tags).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase));
                break;
            case (Automation a, Automation b):
                static string Key(AutomationStep s) => s.Type + Json.Write(s.Params.OrderBy(p => p.Key, StringComparer.Ordinal));
                static bool Has(List<AutomationStep> all, List<AutomationStep> part) => Enumerable.Range(0, Math.Max(0, all.Count - part.Count + 1)).Any(i => all.Skip(i).Take(part.Count).Select(Key).SequenceEqual(part.Select(Key)));
                if (Has(a.Steps, b.Steps)) break;
                a.Steps = Has(b.Steps, a.Steps) ? b.Steps : [.. a.Steps, .. b.Steps];
                break;
        }
    }

    /// <summary>Uno debajo del otro. Si uno ya contiene las líneas del otro, no se repiten.</summary>
    private static string Join(string a, string b)
    {
        (a, b) = (a.ReplaceLineEndings("\n"), b.ReplaceLineEndings("\n"));
        static bool Has(string all, string part) => part.Trim().Length == 0 || $"\n{all}\n".Contains($"\n{part}\n", StringComparison.Ordinal);
        return Has(a, b) ? a : Has(b, a) ? b : a + "\n" + b;
    }
}
