using QuickDock.App.Pages;
using QuickDock.App.Services;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Tools;

/// <param name="Command">Palabras que la abren desde el lanzador con «>». La primera es la principal.</param>
public sealed record ToolDef(string Id, string Name, string Glyph, string Category, string Help, string[] Command, string Words, Func<Page> Make);

/// <summary>Algo que se hace sin abrir ninguna ventana.</summary>
/// <param name="Hotkey">Se ofrece en Configuración para asignarle un atajo global.</param>
public sealed record ToolAction(string Id, string Tool, string Name, string Help, string Glyph, string Words, Action<Hub> Run, bool Hotkey = false);

/// <summary>Registro único de herramientas: de aquí salen el menú, el lanzador, los favoritos y los atajos.</summary>
public static class Toolbox
{
    public static readonly IReadOnlyList<string> Categories = ["Texto y documentos", "Desarrollo", "Archivos y multimedia", "Productividad"];

    public static readonly IReadOnlyList<ToolDef> All =
    [
        new("markdown", "Markdown", "\uE70F", Categories[0], "Editor con vista previa y exportación", ["markdown", "md"], "markdown studio editor notas documento nota", () => new MarkdownPage()),
        new("compare", "Comparador", "\uE89A", Categories[0], "Diferencias entre dos textos", ["compare", "comparar", "diff"], "text comparator diff diferencias comparar textos", () => new ComparePage()),
        new("templates", "Plantillas", "\uE8A5", Categories[0], "Biblioteca de textos con campos", ["templates", "template", "plantillas", "plantilla"], "template library biblioteca respuestas correo", () => new TemplatesPage()),
        new("json", "JSON", "\uE943", Categories[1], "Formatear, explorar y convertir datos", ["json"], "json toolkit yaml csv xml formatear validar", () => new JsonPage()),
        new("color", "Color", "\uE790", Categories[1], "Selector, cuentagotas, paletas y contraste", ["color"], "color lab hex rgb hsl paleta contraste cuentagotas", () => new ColorPage()),
        new("uuid", "Identificadores", "\uE928", Categories[1], "UUID, tokens y hashes", ["uuid", "id", "guid", "token"], "id generator uuid guid token hash sha md5 aleatorio", () => new IdsPage()),
        new("convert", "Convertidor", "\uE8AB", Categories[2], "Documentos, datos y archivos comprimidos", ["convert", "convertir"], "file converter pdf docx zip csv yaml archivos convertir", () => new ConvertPage()),
        new("image", "Imágenes", "\uEB9F", Categories[2], "Convertir, recortar y comprimir por lotes", ["image", "imagen", "imagenes"], "image toolkit webp png jpg ico redimensionar comprimir recortar foto", () => new ImagePage()),
        new("qr", "Códigos QR", "\uED14", Categories[2], "Crear y leer códigos", ["qr"], "qr toolkit codigo wifi contacto leer", () => new QrPage()),
        new("focus", "Enfoque", "\uE916", Categories[3], "Pomodoro y temporizador", ["focus", "enfoque", "pomodoro"], "focus timer pomodoro temporizador concentracion descanso", () => new FocusPage()),
        new("calc", "Calculadora", "\uE8EF", Categories[3], "Cálculos, unidades e historial", ["calc", "calcular", "="], "calculator calculadora unidades cientifica convertir", () => new CalcPage()),
        new("remind", "Recordatorios", "\uEA8F", Categories[3], "Avisos con fecha y repetición", ["remind", "recordar", "recordatorio"], "quick reminders recordatorio aviso alarma tarea", () => new RemindersPage()),
    ];
    public static ToolDef Get(string id) => All.First(t => t.Id == id);

    public static readonly IReadOnlyList<ToolAction> Actions =
    [
        new("eyedropper", "color", "Cuentagotas", "Captura el color de cualquier píxel", "\uEF3C", "eyedropper capturar pixel color picker", h => h.Eyedropper.Pick(), true),
        new("new-doc", "markdown", "Nuevo documento", "Markdown en blanco", "\uE710", "new markdown documento nota", h => h.OpenTool("markdown", "new"), true),
        new("clip-doc", "markdown", "Editar lo copiado como Markdown", "Documento nuevo con el portapapeles", "\uE70F", "markdown portapapeles pegar", h => h.OpenTool("markdown", "clip")),
        new("compare-clips", "compare", "Comparar los dos últimos textos copiados", "Del historial de QuickDock", "\uE8F4", "compare diff ultimos portapapeles", h => h.OpenTool("compare", "clips"), true),
        new("json-format", "json", "Formatear JSON copiado", "Copia el resultado", "\uE943", "json format formatear indentar beautify", h => Json(h, s => JsonToolkit.Format(s), "JSON formateado y copiado"), true),
        new("json-minify", "json", "Minificar JSON copiado", "Copia el resultado", "\uE943", "json minify minificar compactar", h => Json(h, JsonToolkit.Minify, "JSON minificado y copiado")),
        new("json-check", "json", "Validar JSON copiado", "Dice si es válido y dónde falla", "\uE73E", "json validate validar comprobar", h => Json(h, s => { JsonToolkit.Parse(s); return null; }, "El JSON es válido")),
        new("json-yaml", "json", "JSON copiado a YAML", "Copia el resultado", "\uE943", "json yaml convertir", h => Json(h, s => DataConvert.Run(s, "json", "yaml"), "YAML copiado")),
        new("yaml-json", "json", "YAML copiado a JSON", "Copia el resultado", "\uE943", "yaml json convertir", h => Json(h, s => DataConvert.Run(s, "yaml", "json"), "JSON copiado")),
        new("json-csv", "json", "JSON copiado a CSV", "Copia el resultado", "\uE943", "json csv convertir tabla", h => Json(h, s => DataConvert.Run(s, "json", "csv"), "CSV copiado")),
        new("uuid-copy", "uuid", "Copiar un UUID nuevo", "Versión 4, aleatorio", "\uE928", "uuid guid id generar nuevo", h => { var id = Guid.NewGuid().ToString(); h.History.Add("ids", "UUID v4", id); h.Publish(id, "Copiado: " + id); }, true),
        new("token-copy", "uuid", "Copiar un token seguro", "32 caracteres. No se guarda en ningún historial", "\uE72E", "token clave contraseña secreto generar password", h => h.Publish(IdGenerator.Generate(new() { Kind = IdKind.Token, Length = 32 })[0], "Token copiado. No queda en el historial", secret: true)),
        new("sha256", "uuid", "SHA-256 de lo copiado", "Huella del texto del portapapeles", "\uE928", "hash sha256 huella", h => { if (h.Clipboard.GetText() is { Length: > 0 } s) h.Publish(Hashes.Of("SHA-256", s), "SHA-256 copiado"); else h.Toast("El portapapeles no tiene texto"); }),
        new("qr-clip", "qr", "QR de lo copiado", "Copia el código como imagen", "\uED14", "qr codigo generar portapapeles", h =>
        {
            if (h.Clipboard.GetText() is not { Length: > 0 } s) { h.Toast("El portapapeles no tiene texto"); return; }
            try { h.PublishImage(Images.DrawQr(QrCode.Matrix(s, QrLevel.M), 600, 4, new(0, 0, 0), new(255, 255, 255)), "Código QR copiado como imagen"); } catch (FormatException e) { h.Toast(e.Message); }
        }, true),
        new("qr-read", "qr", "Leer el QR de la imagen copiada", "Muestra el contenido, no lo abre", "\uED14", "qr leer escanear captura", h => h.OpenTool("qr", "read-clip"), true),
        new("image-clip", "image", "Editar la imagen copiada", "Convertir, recortar o comprimir", "\uEB9F", "imagen editar portapapeles captura", h => h.OpenTool("image", "clip")),
        new("focus-toggle", "focus", "Empezar o pausar el enfoque", "Sigue aunque cierres la ventana", "\uE916", "focus start pausar reanudar pomodoro empezar", h => h.Focus.Toggle(), true),
        new("focus-skip", "focus", "Saltar a la siguiente fase", "Enfoque o descanso", "\uE893", "focus skip saltar descanso", h => h.Focus.Skip()),
        new("focus-float", "focus", "Temporizador flotante", "Una ventana pequeña siempre visible", "\uE8A7", "focus flotante mini ventana", h => h.Focus.ToggleWindow(), true),
        new("new-reminder", "remind", "Nuevo recordatorio", "Abre el editor", "\uE710", "recordatorio nuevo aviso", h => h.OpenTool("remind", "new"), true),
        new("new-template", "templates", "Nueva plantilla", "Abre el editor", "\uE710", "plantilla nueva", h => h.OpenTool("templates", "new")),
    ];

    private static void Json(Hub h, Func<string, string?> work, string done)
    {
        if (h.Clipboard.GetText() is not { Length: > 0 } s) { h.Toast("El portapapeles no tiene texto"); return; }
        try { if (work(s) is { } r) h.Publish(r, done); else h.Toast(done); }
        catch (FormatException e) { h.Toast(e.Message, "Abrir", () => h.OpenTool("json", "clip")); }
    }
}
