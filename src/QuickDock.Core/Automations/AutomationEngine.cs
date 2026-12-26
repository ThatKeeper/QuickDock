using System.Diagnostics;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Text;

namespace QuickDock.Core.Automations;

/// <summary>Lo que el motor necesita del sistema. La app lo implementa con Win32; las pruebas, con un doble.</summary>
public interface IAutomationHost
{
    TemplateContext CreateContext();
    Task<IReadOnlyDictionary<string, string>?> AskFieldsAsync(string title, IReadOnlyList<FieldSpec> fields);
    Task InsertAsync(string text, int cursorBack, InsertMethod method);
    Task InsertSnippetAsync(string name, IReadOnlyDictionary<string, string> values);
    string SnippetTemplate(string name);
    Task PasteClipAsync(int position);
    Task<string?> CopySelectionAsync();
    string? ClipboardText();
    Task SetClipboardAsync(string text);
    Task OpenAsync(string target, string arguments);
    Task SendKeysAsync(string combo);
    void SaveFavorite(string text);
    void Notify(string text);
}

public enum ParamKind { Text, Multiline, Tool, Snippet, Number, Keys }
public sealed record ParamSpec(string Key, string Label, ParamKind Kind = ParamKind.Text, string Hint = "", string Default = "", bool Template = false);

public sealed class AutomationContext(IAutomationHost host, AutomationStep step, IReadOnlyDictionary<string, string> values, InsertMethod method)
{
    public IAutomationHost Host => host;
    public IReadOnlyDictionary<string, string> Values => values;
    public InsertMethod Method => method;
    public int CharsInserted { get; set; }
    public string Raw(string key) => step.Get(key);
    public TemplateResult Render(string key, Func<string, string>? encode = null)
    {
        var c = host.CreateContext();
        c.Encode = encode;
        return TemplateEngine.Render(step.Get(key), c, values);
    }
}

/// <summary>Punto de extensión: una acción nueva es una entrada más en <see cref="AutomationActions.All"/>.</summary>
public interface IAutomationAction
{
    string Type { get; }
    string Name { get; }
    string Glyph { get; }
    IReadOnlyList<ParamSpec> Params { get; }
    Task RunAsync(AutomationContext c);
}

public sealed record AutomationAction(string Type, string Name, string Glyph, ParamSpec[] Specs, Func<AutomationContext, Task> Fn) : IAutomationAction
{
    public IReadOnlyList<ParamSpec> Params => Specs;
    public Task RunAsync(AutomationContext c) => Fn(c);
}

public sealed class AutomationException(string message) : Exception(message);

public static class AutomationActions
{
    public static readonly IReadOnlyList<IAutomationAction> All =
    [
        new AutomationAction("insert_text", "Insertar texto", "\uE8D2", [new("text", "Texto", ParamKind.Multiline, "Admite variables: {date}, {clipboard}, {cursor}…", Template: true)], async c =>
        {
            var r = c.Render("text");
            await c.Host.InsertAsync(r.Text, r.CursorBack, c.Method);
            c.CharsInserted += r.Text.Length;
        }),
        new AutomationAction("insert_snippet", "Insertar snippet", "\uE8F1", [new("snippet", "Snippet", ParamKind.Snippet)], c => c.Host.InsertSnippetAsync(c.Raw("snippet"), c.Values)),
        new AutomationAction("paste_clip", "Pegar del historial", "\uE77F", [new("position", "Posición (1 = el último copiado)", ParamKind.Number, Default: "1")], c =>
            c.Host.PasteClipAsync(Int(c.Raw("position"), 1, 1, 1000))),
        new AutomationAction("copy_text", "Copiar texto", "\uE8C8", [new("text", "Texto", ParamKind.Multiline, Template: true)], c => c.Host.SetClipboardAsync(c.Render("text").Text)),
        new AutomationAction("copy_selection", "Copiar la selección", "\uE8C6", [], async c =>
        {
            if (string.IsNullOrEmpty(await c.Host.CopySelectionAsync())) throw new AutomationException("No hay texto seleccionado.");
        }),
        new AutomationAction("transform_selection", "Transformar la selección", "\uE8AC", [new("tool", "Herramienta", ParamKind.Tool)], async c =>
        {
            var tool = Tool(c);
            var s = await c.Host.CopySelectionAsync();
            if (string.IsNullOrEmpty(s)) throw new AutomationException("No hay texto seleccionado.");
            await c.Host.InsertAsync(tool.Run(s), 0, InsertMethod.Paste);
        }),
        new AutomationAction("transform_clipboard", "Transformar el portapapeles", "\uE8AC", [new("tool", "Herramienta", ParamKind.Tool)], c =>
            c.Host.SetClipboardAsync(Tool(c).Run(c.Host.ClipboardText() ?? throw new AutomationException("El portapapeles no tiene texto.")))),
        new AutomationAction("save_favorite", "Guardar en favoritos", "\uE734", [], c =>
        {
            c.Host.SaveFavorite(c.Host.ClipboardText() ?? throw new AutomationException("El portapapeles no tiene texto."));
            return Task.CompletedTask;
        }),
        new AutomationAction("open_url", "Abrir una web", "\uE774", [new("url", "Dirección", Hint: "https://…  Los valores de las variables se codifican.", Template: true)], c =>
        {
            var url = c.Render("url", Uri.EscapeDataString).Text.Trim();
            if (!url.Contains("://")) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new AutomationException("La dirección no es una web válida.");
            return c.Host.OpenAsync(url, "");
        }),
        new AutomationAction("open_app", "Abrir app, archivo o carpeta", "\uE8E5", [new("path", "Ruta o programa", Hint: "notepad, C:\\Notas\\lista.txt, %USERPROFILE%\\Downloads"), new("args", "Argumentos (opcional)")], c =>
            c.Raw("path").Trim() is { Length: > 0 } p ? c.Host.OpenAsync(p, c.Raw("args")) : throw new AutomationException("Falta la ruta.")),
        new AutomationAction("send_keys", "Pulsar teclas", "\uE765", [new("keys", "Combinación", ParamKind.Keys, "Ctrl+S, Tab, Enter, Alt+F4")], c => c.Host.SendKeysAsync(c.Raw("keys"))),
        new AutomationAction("wait", "Esperar", "\uE916", [new("ms", "Milisegundos", ParamKind.Number, Default: "300")], c => Task.Delay(Int(c.Raw("ms"), 300, 0, 30000))),
        new AutomationAction("notify", "Mostrar un aviso", "\uE7E7", [new("text", "Mensaje", Template: true)], c => { c.Host.Notify(c.Render("text").Text); return Task.CompletedTask; }),
    ];

    public static IAutomationAction? Find(string type) => All.FirstOrDefault(a => a.Type == type);

    private static ITextTool Tool(AutomationContext c) => TextTools.Find(c.Raw("tool")) ?? throw new AutomationException("Elige una herramienta.");
    private static int Int(string s, int def, int min, int max) => int.TryParse(s, out var n) ? Math.Clamp(n, min, max) : def;
}

public sealed record AutomationOutcome(bool Ok, bool Cancelled, string Message, int DurationMs, int Chars);

public sealed class AutomationEngine(IAutomationHost host)
{
    /// <param name="beforeFirstStep">Se llama tras rellenar los campos: ahí se borra el disparador escrito.</param>
    public async Task<AutomationOutcome> RunAsync(Automation a, Func<Task>? beforeFirstStep = null)
    {
        var sw = Stopwatch.StartNew();
        var index = 0;
        var chars = 0;
        try
        {
            if (a.Steps.Count == 0) throw new AutomationException("No tiene acciones.");
            // Un solo formulario para todos los pasos
            var profile = host.CreateContext().Profile;
            var fields = a.Steps.SelectMany(Templates).SelectMany(t => TemplateEngine.Fields(t, profile))
                .DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
            IReadOnlyDictionary<string, string> values = new Dictionary<string, string>();
            if (fields.Count > 0)
            {
                var answer = await host.AskFieldsAsync(a.Name, fields);
                if (answer is null) return new(false, true, "Cancelada", (int)sw.ElapsedMilliseconds, 0);
                values = answer;
            }
            if (beforeFirstStep is not null) await beforeFirstStep();
            foreach (var step in a.Steps)
            {
                index++;
                var action = AutomationActions.Find(step.Type) ?? throw new AutomationException($"Acción desconocida: {step.Type}.");
                var ctx = new AutomationContext(host, step, values, a.Options.Method);
                await action.RunAsync(ctx);
                chars += ctx.CharsInserted;
            }
            return new(true, false, $"{a.Steps.Count} {(a.Steps.Count == 1 ? "acción" : "acciones")}", (int)sw.ElapsedMilliseconds, chars);
        }
        catch (Exception e)
        {
            return new(false, false, index == 0 ? e.Message : $"Paso {index}: {e.Message}", (int)sw.ElapsedMilliseconds, chars);
        }
    }

    private IEnumerable<string> Templates(AutomationStep s)
    {
        if (s.Type == "insert_snippet") return [host.SnippetTemplate(s.Get("snippet"))];
        return AutomationActions.Find(s.Type)?.Params.Where(p => p.Template).Select(p => s.Get(p.Key)) ?? [];
    }
}
