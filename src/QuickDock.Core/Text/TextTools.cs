using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QuickDock.Core.Text;

/// <summary>Punto de extensión: una herramienta nueva es una entrada más en <see cref="TextTools.All"/>.</summary>
public interface ITextTool
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    string Group { get; }
    string Keywords { get; }
    bool DeveloperOnly { get; }
    /// <summary>Informa sobre el texto en lugar de sustituirlo.</summary>
    bool IsInfo { get; }
    /// <exception cref="FormatException">La entrada no es válida; el mensaje se muestra al usuario.</exception>
    string Run(string input);
}

public sealed record TextTool(string Id, string Name, string Description, string Group, Func<string, string> Fn,
    string Keywords = "", bool DeveloperOnly = false, bool IsInfo = false) : ITextTool
{
    public string Run(string input) => Fn(input);
}

public static partial class TextTools
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Mini = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static readonly IReadOnlyList<ITextTool> All =
    [
        new TextTool("upper", "MAYÚSCULAS", "Todo en mayúsculas", "Letras", s => s.ToUpper(Es), "mayusculas upper"),
        new TextTool("lower", "minúsculas", "Todo en minúsculas", "Letras", s => s.ToLower(Es), "minusculas lower"),
        new TextTool("title", "Capitalizar Palabras", "Primera letra de cada palabra", "Letras", s => WordRx().Replace(s.ToLower(Es), m => Cap(m.Value)), "title"),
        new TextTool("sentence", "Capitalizar oraciones", "Mayúscula tras cada punto", "Letras", s => SentenceRx().Replace(s.ToLower(Es), m => m.Value.ToUpper(Es)), "sentence"),
        new TextTool("reverse", "Invertir texto", "De atrás hacia delante", "Letras", Reverse, "reverse"),

        new TextTool("spaces", "Quitar espacios duplicados", "Deja un solo espacio entre palabras", "Limpieza", s => string.Join('\n', Lines(s).Select(l => SpacesRx().Replace(l, " ").Trim())), "limpiar trim"),
        new TextTool("unwrap", "Quitar saltos de línea", "Une todo en una línea", "Limpieza", s => SpacesRx().Replace(string.Join(' ', Lines(s).Select(l => l.Trim()).Where(l => l.Length > 0)), " "), "unir lineas"),
        new TextTool("plain", "Quitar formato", "Elimina HTML, Markdown y caracteres invisibles", "Limpieza", s => InvisibleRx().Replace(Markdown.ToPlain(StripHtml(s)), "").Replace('\u00A0', ' '), "texto plano limpiar"),

        new TextTool("sort", "Ordenar líneas", "Orden alfabético", "Líneas", s => string.Join('\n', Lines(s).Order(StringComparer.Create(Es, true))), "alfabetico"),
        new TextTool("dedupe", "Quitar líneas duplicadas", "Conserva la primera de cada una", "Líneas", s => string.Join('\n', Lines(s).Distinct()), "repetidas unicas"),
        new TextTool("count", "Contar palabras y caracteres", "Palabras, caracteres, líneas y lectura", "Líneas", Count, "estadisticas longitud", IsInfo: true),

        new TextTool("urls", "Extraer URLs", "Una por línea", "Extraer", s => Extract(s, UrlRx(), "No hay URLs en el texto."), "enlaces links"),
        new TextTool("emails", "Extraer correos", "Uno por línea", "Extraer", s => Extract(s, EmailRx(), "No hay correos en el texto."), "email mail"),

        new TextTool("slug", "Convertir a slug", "para-usar-en-una-url", "Convertir", s => Kebab(s), "url"),
        new TextTool("urlenc", "Codificar URL", "Escapa caracteres para una URL", "Convertir", Uri.EscapeDataString, "encode"),
        new TextTool("urldec", "Decodificar URL", "Deshace la codificación", "Convertir", s => Uri.UnescapeDataString(s.Replace('+', ' ')), "decode"),
        new TextTool("b64enc", "Codificar Base64", "Texto UTF-8 a Base64", "Convertir", s => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)), "encode"),
        new TextTool("b64dec", "Decodificar Base64", "Base64 a texto UTF-8", "Convertir", FromBase64, "decode"),
        new TextTool("mdhtml", "Markdown a HTML", "Encabezados, listas, énfasis, enlaces y código", "Convertir", Markdown.ToHtml, "md"),
        new TextTool("mdplain", "Markdown a texto", "Quita las marcas de Markdown", "Convertir", Markdown.ToPlain, "md plano"),

        new TextTool("json", "Formatear JSON", "Sangría y saltos de línea", "Código", s => ReJson(s, Pretty), "pretty format"),
        new TextTool("jsonmin", "Minificar JSON", "Quita espacios", "Código", s => ReJson(s, Mini), "minify"),

        new TextTool("camel", "camelCase", "nombreDeVariable", "Código", s => Pascal(s) is { Length: > 0 } p ? char.ToLowerInvariant(p[0]) + p[1..] : "", "variable", true),
        new TextTool("pascal", "PascalCase", "NombreDeClase", "Código", Pascal, "clase", true),
        new TextTool("snake", "snake_case", "nombre_de_variable", "Código", s => string.Join('_', Words(s)).ToLowerInvariant(), "variable", true),
        new TextTool("htmlenc", "Escapar HTML", "Convierte < > & en entidades", "Código", Markdown.Escape, "entidades", true),
        new TextTool("htmldec", "Desescapar HTML", "Convierte entidades en caracteres", "Código", s => WebUtility.HtmlDecode(s), "entidades", true),
        new TextTool("sha256", "SHA-256", "Huella hexadecimal", "Código", s => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s))), "hash", true),
        new TextTool("jwt", "Leer JWT", "Muestra cabecera y contenido sin validar la firma", "Código", Jwt, "token", true, true),
        new TextTool("epoch", "Fecha Unix", "Convierte segundos o milisegundos en fecha, y al revés", "Código", Epoch, "timestamp", true),
        new TextTool("numbase", "Hexadecimal y decimal", "0xFF ↔ 255", "Código", NumBase, "hex", true),
    ];

    public static ITextTool? Find(string id) => All.FirstOrDefault(t => t.Id == id);

    private static string[] Lines(string s) => s.ReplaceLineEndings("\n").Split('\n');
    private static string Cap(string w) => char.ToUpper(w[0], Es) + w[1..];

    private static string Reverse(string s)
    {
        var parts = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) parts.Add(e.GetTextElement());
        parts.Reverse();
        return string.Concat(parts);
    }

    public static string Count(string s)
    {
        var words = CountRx().Count(s);
        var chars = TextNormalizer.Graphemes(s);
        var minutes = Math.Max(1, (int)Math.Ceiling(words / 200.0));
        return $"Palabras: {words}\nCaracteres: {chars}\nSin espacios: {TextNormalizer.Graphemes(string.Concat(s.Where(c => !char.IsWhiteSpace(c))))}\nLíneas: {Lines(s).Length}\nLectura: {minutes} min (a 200 palabras por minuto)";
    }

    private static string Extract(string s, Regex rx, string none)
    {
        var hits = rx.Matches(s).Select(m => m.Value.TrimEnd('.', ',', ';', ')', ']')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return hits.Count > 0 ? string.Join('\n', hits) : throw new FormatException(none);
    }

    private static IEnumerable<string> Words(string s) =>
        WordsRx().Matches(Unaccent(s)).Select(m => m.Value);
    private static string Unaccent(string s) =>
        string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    private static string Kebab(string s) => string.Join('-', SlugRx().Matches(Unaccent(s).ToLowerInvariant()).Select(m => m.Value));
    private static string Pascal(string s) => string.Concat(Words(s).Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));

    private static string StripHtml(string s) => TagRx().IsMatch(s)
        ? WebUtility.HtmlDecode(TagRx().Replace(BreakRx().Replace(ScriptRx().Replace(s, ""), "\n"), "")).Trim() : s;

    private static string FromBase64(string s)
    {
        var t = string.Concat(s.Where(c => !char.IsWhiteSpace(c))).Replace('-', '+').Replace('_', '/').TrimEnd('=');
        t = t.PadRight(t.Length + (4 - t.Length % 4) % 4, '=');
        try { return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(t)); }
        catch (Exception e) when (e is FormatException or DecoderFallbackException) { throw new FormatException("No es Base64 de un texto válido."); }
    }

    private static string ReJson(string s, JsonSerializerOptions o)
    {
        try
        {
            using var d = JsonDocument.Parse(s, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return JsonSerializer.Serialize(d.RootElement, o);
        }
        catch (JsonException e) { throw new FormatException($"JSON no válido en la línea {e.LineNumber + 1}, posición {e.BytePositionInLine + 1}."); }
    }

    private static string Jwt(string s)
    {
        var p = s.Trim().Split('.');
        if (p.Length != 3) throw new FormatException("Un JWT tiene tres partes separadas por puntos.");
        return ReJson(FromBase64(p[0]), Pretty) + "\n" + ReJson(FromBase64(p[1]), Pretty);
    }

    private static string Epoch(string s)
    {
        s = s.Trim();
        if (long.TryParse(s, out var n))
        {
            try { return (Math.Abs(n) > 99_999_999_999 ? DateTimeOffset.FromUnixTimeMilliseconds(n) : DateTimeOffset.FromUnixTimeSeconds(n)).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"); }
            catch (ArgumentOutOfRangeException) { throw new FormatException("Fuera del rango de fechas."); }
        }
        return DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var d)
            ? new DateTimeOffset(d).ToUnixTimeSeconds().ToString() : throw new FormatException("Escribe una fecha o un número Unix.");
    }

    private static string NumBase(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(s[2..], NumberStyles.HexNumber, null, out var h)) return h.ToString();
        return ulong.TryParse(s, out var n) ? "0x" + n.ToString("X") : throw new FormatException("Escribe un entero o un hexadecimal con 0x.");
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")] private static partial Regex WordRx();
    [GeneratedRegex(@"(?:^|[.!?…]\s+|\n\s*)[¿¡""«(\s]*\p{L}")] private static partial Regex SentenceRx();
    [GeneratedRegex(@"[ \t\u00A0]{2,}|\t")] private static partial Regex SpacesRx();
    [GeneratedRegex(@"[\u200B-\u200F\u2060\uFEFF\u00AD]")] private static partial Regex InvisibleRx();
    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*")] private static partial Regex CountRx();
    [GeneratedRegex(@"(?:https?://|www\.)[^\s<>""'«»]+", RegexOptions.IgnoreCase)] private static partial Regex UrlRx();
    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")] private static partial Regex EmailRx();
    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+")] private static partial Regex WordsRx();
    [GeneratedRegex(@"[a-z0-9]+")] private static partial Regex SlugRx();
    [GeneratedRegex(@"</?[a-z][^<>]*>", RegexOptions.IgnoreCase)] private static partial Regex TagRx();
    [GeneratedRegex(@"<br\s*/?>|</(p|div|li|h[1-6]|tr)>", RegexOptions.IgnoreCase)] private static partial Regex BreakRx();
    [GeneratedRegex(@"<(script|style)\b.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex ScriptRx();
}
