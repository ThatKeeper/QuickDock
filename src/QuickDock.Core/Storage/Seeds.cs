using QuickDock.Core.Models;

namespace QuickDock.Core.Storage;

/// <summary>Contenido inicial. Los datos personales son variables de perfil vacías: nunca valores inventados.</summary>
public static class Seeds
{
    public static List<Snippet> Snippets() =>
    [
        S("Correo electrónico", "mail:", "{mi_correo}", "Personal"),
        S("Teléfono", "tel:", "{mi_telefono}", "Personal"),
        S("Dirección", "dir:", "{mi_direccion}", "Personal"),
        S("Firma", "firma:", "{firma}", "Personal"),
        S("Perfil de GitHub", "github:", "{mi_github}", "Personal"),
        S("Fecha de hoy", "fecha:", "{date}", "Fecha y hora"),
        S("Hora actual", "hora:", "{time}", "Fecha y hora"),
        S("Fecha larga", "hoy:", "{weekday}, {date:D [de] MMMM [de] YYYY}", "Fecha y hora"),
        S("Agradecimiento", "gracias:", "Muchas gracias por tu tiempo.", "Escritura"),
        S("Saludo con portapapeles", "saludo:", "Buenos días, {clipboard}", "Escritura", "Usa lo último que copiaste, por ejemplo un nombre."),
        S("Correo informativo", "correo:", "Hola {nombre},\n\nTe escribo para informarte sobre {asunto}.\n{detalle?}{cursor}\n\nQuedo atento a tu respuesta.\n\nSaludos,\n{firma}", "Escritura", "Abre un formulario con los campos."),
        S("Salto de línea", "br:", "{newline}", "Símbolos"),
        S("Encogerse de hombros", "shrug:", "¯\\_(ツ)_/¯", "Símbolos"),
        S("Lorem ipsum", "lorem:", "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.", "Escritura"),
    ];

    public static List<Snippet> DeveloperSnippets() =>
    [
        S("Función JavaScript", "fn:", "function {nombre}({parametros?}) {{\n  {cursor}\n}}", "Código"),
        S("Función Python", "def:", "def {nombre}({parametros?}):\n    \"\"\"{descripcion?}\"\"\"\n    {cursor}", "Código"),
        S("Registro en consola", "log:", "console.log({cursor});", "Código"),
        S("Try/catch C#", "try:", "try\n{{\n    {cursor}\n}}\ncatch (Exception ex)\n{{\n    throw;\n}}", "Código"),
        S("Propiedad C#", "prop:", "public {tipo=string|int|bool|DateTime} {nombre} {{ get; set; }}", "Código"),
        S("Consulta SQL", "sql:", "SELECT {columnas=*}\nFROM {tabla}\nWHERE {condicion=1 = 1};", "Código"),
        S("Página HTML", "html:", "<!DOCTYPE html>\n<html lang=\"es\">\n<head>\n  <meta charset=\"utf-8\">\n  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n  <title>{titulo}</title>\n</head>\n<body>\n  {cursor}\n</body>\n</html>", "Código"),
        S("Tarea pendiente", "todo:", "// TODO({username}, {date:YYYY-MM-DD}): {cursor}", "Código"),
        S("UUID", "uuid:", "{uuid}", "Código"),
    ];

    public static List<Automation> Automations() =>
    [
        new()
        {
            Name = "Nota de reunión", Trigger = "reunion:", Description = "Inserta la fecha y una plantilla, y deja el cursor en los asistentes.",
            Steps =
            [
                Step("insert_text", ("text", "Reunión · {weekday} {date} {time}\n")),
                Step("insert_text", ("text", "Asistentes: {cursor}\nTemas:\n- \nAcuerdos:\n- \nPróximos pasos:\n- ")),
            ],
        },
        new()
        {
            Name = "Guardar selección en favoritos", Description = "Copia el texto seleccionado y lo guarda como favorito.",
            Steps = [Step("copy_selection"), Step("save_favorite"), Step("notify", ("text", "Guardado en favoritos"))],
        },
        new()
        {
            Name = "Buscar selección en la web", Description = "Busca en Google el texto seleccionado.",
            Steps = [Step("copy_selection"), Step("open_url", ("url", "https://www.google.com/search?q={clipboard}"))],
        },
    ];

    public static readonly string[] Folders = ["Trabajo", "Programación", "Correos", "Datos personales", "Recursos", "Temporal"];

    private static Snippet S(string name, string trigger, string content, string category, string description = "") =>
        new() { Name = name, Trigger = trigger, Content = content, Category = category, Description = description };
    private static AutomationStep Step(string type, params (string, string)[] p) => new() { Type = type, Params = p.ToDictionary(x => x.Item1, x => x.Item2) };

    /// <summary>Punto de partida de la biblioteca. Se crean una vez y se pueden borrar.</summary>
    public static IEnumerable<Template> Templates()
    {
        static Template T(string name, string cat, string tags, string text, string help = "") => new() { Name = name, Category = cat, Tags = tags, Content = text, Description = help };
        yield return T("Seguimiento", "Correos electrónicos", "cliente, correo", "Hola, {nombre}:\n\nTe escribo para dar seguimiento a {asunto}. ¿Has podido revisarlo?\n\n{cursor}\n\nQuedo atento.\n\n{firma}");
        yield return T("Envío de documento", "Correos electrónicos", "adjunto, correo", "Hola, {nombre}:\n\nTe adjunto {documento}. Si ves algo que cambiar, dímelo antes del {date+3:dddd D [de] MMMM}.\n\n{firma}");
        yield return T("Gracias, lo reviso", "Respuestas frecuentes", "soporte", "Gracias por avisar, {nombre}. Lo reviso y te respondo {plazo=hoy mismo|mañana|esta semana}.");
        yield return T("Acta de reunión", "Trabajo", "reunión, notas", "# Reunión: {tema}\n\n**Fecha:** {date} {time}\n**Asistentes:** {asistentes}\n\n## Acuerdos\n\n- {cursor}\n\n## Pendientes\n\n| Tarea | Responsable | Fecha |\n|---|---|---|\n|  |  |  |\n");
        yield return T("README de proyecto", "Documentación", "markdown", "# {proyecto}\n\n{descripcion}\n\n## Instalación\n\n```\n{instalacion?}\n```\n\n## Uso\n\n{cursor}\n");
        yield return T("Informe de error", "Programación", "bug, soporte", "**Qué pasa:** {resumen}\n**Versión:** {version}\n**Frecuencia:** {frecuencia=siempre|a veces|una vez}\n\n**Pasos**\n1. {cursor}\n\n**Se esperaba:** {esperado}\n");
        yield return T("Ficha de contacto", "Formularios", "datos", "Nombre: {nombre}\nTeléfono: {telefono}\nCorreo: {correo?}\nDirección: {direccion?}\nRegistrado: {datetime}\n");
        yield return T("Lista de la semana", "Personal", "tareas", "# Semana del {date}\n\n- [ ] {cursor}\n- [ ] \n- [ ] \n");
    }
}
