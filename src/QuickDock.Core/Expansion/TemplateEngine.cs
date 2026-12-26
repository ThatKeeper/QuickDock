using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using QuickDock.Core.Text;

namespace QuickDock.Core.Expansion;

public sealed class TemplateContext
{
    public DateTime Now { get; set; } = DateTime.Now;
    public Func<string?> Clipboard { get; set; } = () => null;
    public string App { get; set; } = "";
    public string UserName { get; set; } = Environment.UserName;
    public IReadOnlyDictionary<string, string> Profile { get; set; } = new Dictionary<string, string>();
    public CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;
    /// <summary>Solo para URLs: codifica cada valor insertado.</summary>
    public Func<string, string>? Encode { get; set; }
}

public sealed record FieldSpec(string Name, string Label, bool Required, string Default, IReadOnlyList<string> Choices, bool IsProfile = false);

/// <param name="CursorBack">Caracteres visibles entre el cursor deseado y el final. 0 = al final.</param>
public sealed record TemplateResult(string Text, int CursorBack);

public static partial class TemplateEngine
{
    public static readonly IReadOnlyDictionary<string, string> ProfileFields = new Dictionary<string, string>
    {
        ["mi_nombre"] = "Nombre completo", ["mi_correo"] = "Correo electrónico", ["mi_telefono"] = "Teléfono",
        ["mi_direccion"] = "Dirección", ["mi_github"] = "URL de GitHub", ["firma"] = "Firma",
    };

    public static readonly IReadOnlyList<(string Token, string Help)> Variables =
    [
        ("{date}", "Fecha de hoy. {date:DD/MM/YYYY}, {date+7}"), ("{time}", "Hora. {time:HH:mm}"), ("{datetime}", "Fecha y hora"),
        ("{day}", "Día del mes"), ("{month}", "Nombre del mes"), ("{year}", "Año"), ("{weekday}", "Día de la semana"),
        ("{clipboard}", "Texto del portapapeles"), ("{cursor}", "Dónde queda el cursor"), ("{newline}", "Salto de línea"),
        ("{username}", "Usuario de Windows"), ("{app}", "Aplicación activa"), ("{random}", "Número al azar. {random:1-100}, {random:a|b}"),
        ("{uuid}", "Identificador único"), ("{firma}", "Tu firma"), ("{mi_correo}", "Tu correo"),
    ];

    private static readonly HashSet<string> Builtin = new(StringComparer.OrdinalIgnoreCase)
        { "date", "time", "datetime", "day", "month", "year", "weekday", "clipboard", "cursor", "newline", "username", "app", "random", "uuid" };

    /// <summary>Campos que hay que preguntar, en orden y sin repetir. Incluye datos de perfil aún vacíos.</summary>
    public static List<FieldSpec> Fields(string template, IReadOnlyDictionary<string, string> profile)
    {
        var list = new List<FieldSpec>();
        foreach (Match m in TokenRx().Matches(template))
        {
            if (!m.Groups["n"].Success) continue;
            var name = m.Groups["n"].Value.Trim();
            if (IsBuiltin(m, name) || list.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (ProfileFields.TryGetValue(name.ToLowerInvariant(), out var label))
            {
                if (!profile.TryGetValue(name.ToLowerInvariant(), out var v) || v.Length == 0)
                    list.Add(new FieldSpec(name.ToLowerInvariant(), label, true, "", [], true));
                continue;
            }
            if (m.Groups["a"].Success || m.Groups["o"].Success) continue; // {x:y} no es un campo
            if (profile.TryGetValue(name.ToLowerInvariant(), out var own) && own.Length > 0) continue; // variable propia, definida en Configuración
            var def = m.Groups["d"].Success ? m.Groups["d"].Value : "";
            string[] choices = def.Contains('|') ? def.Split('|', StringSplitOptions.TrimEntries) : [];
            list.Add(new FieldSpec(name, Label(name), !m.Groups["q"].Success, choices.Length > 0 ? choices[0] : def, choices));
        }
        return list;
    }

    public static TemplateResult Render(string template, TemplateContext ctx, IReadOnlyDictionary<string, string>? values = null)
    {
        var sb = new StringBuilder();
        var pos = 0;
        var cursor = -1;
        foreach (Match m in TokenRx().Matches(template))
        {
            sb.Append(template, pos, m.Index - pos);
            pos = m.Index + m.Length;
            if (m.Value == "{{") { sb.Append('{'); continue; }
            if (m.Value == "}}") { sb.Append('}'); continue; }
            var name = m.Groups["n"].Value.Trim();
            var key = name.ToLowerInvariant();
            if (key == "cursor" && IsBuiltin(m, name)) { if (cursor < 0) cursor = sb.Length; continue; }
            var arg = m.Groups["a"].Success ? m.Groups["a"].Value : null;
            string? value = null;
            if (IsBuiltin(m, name)) value = Resolve(key, arg, m.Groups["o"].Success ? int.Parse(m.Groups["o"].Value) : 0, ctx);
            else if (values is not null && values.FirstOrDefault(v => v.Key.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Key: not null } hit) value = hit.Value;
            else if (ctx.Profile.TryGetValue(key, out var p)) value = p;
            else if (m.Groups["d"].Success) value = m.Groups["d"].Value.Split('|')[0].Trim();
            else if (m.Groups["q"].Success) value = "";
            sb.Append(value is null ? m.Value : ctx.Encode?.Invoke(value) ?? value);
        }
        sb.Append(template, pos, template.Length - pos);
        var text = sb.ToString();
        return new TemplateResult(text, cursor < 0 ? 0 : TextNormalizer.Graphemes(text[cursor..]));
    }

    private static bool IsBuiltin(Match m, string name) => Builtin.Contains(name) && !m.Groups["q"].Success && !m.Groups["d"].Success;

    private static string? Resolve(string key, string? arg, int offset, TemplateContext c)
    {
        var d = c.Now.AddDays(offset);
        return key switch
        {
            "date" => FormatDate(d, arg ?? "DD/MM/YYYY", c.Culture),
            "time" => FormatDate(d, arg ?? "HH:mm", c.Culture),
            "datetime" => FormatDate(d, arg ?? "DD/MM/YYYY HH:mm", c.Culture),
            "day" => d.Day.ToString(),
            "month" => d.ToString("MMMM", c.Culture),
            "year" => d.Year.ToString(),
            "weekday" => d.ToString("dddd", c.Culture),
            "clipboard" => c.Clipboard() ?? "",
            "newline" => "\n",
            "username" => c.UserName,
            "app" => c.App,
            "random" => Rand(arg),
            "uuid" => Guid.NewGuid().ToString(),
            _ => null,
        };
    }

    private static string Rand(string? arg)
    {
        if (arg is null) return Random.Shared.Next(0, 10000).ToString();
        if (arg.Contains('|')) { var o = arg.Split('|'); return o[Random.Shared.Next(o.Length)].Trim(); }
        var r = RangeRx().Match(arg);
        if (!r.Success || !long.TryParse(r.Groups[1].Value, out var a) || !long.TryParse(r.Groups[2].Value, out var b)) return arg;
        return Random.Shared.NextInt64(Math.Min(a, b), Math.Max(a, b) + 1).ToString();
    }

    /// <summary>Formatos al estilo DD/MM/YYYY. El texto entre corchetes sale literal: [de].</summary>
    public static string FormatDate(DateTime d, string format, CultureInfo culture)
    {
        return DateRx().Replace(format, m => m.Value switch
        {
            "YYYY" or "yyyy" => d.Year.ToString("0000"), "YY" or "yy" => (d.Year % 100).ToString("00"),
            "MMMM" => d.ToString("MMMM", culture), "MMM" => d.ToString("MMM", culture), "MM" => d.Month.ToString("00"), "M" => d.Month.ToString(),
            "DDDD" or "dddd" => d.ToString("dddd", culture), "DDD" or "ddd" => d.ToString("ddd", culture),
            "DD" or "dd" => d.Day.ToString("00"), "D" or "d" => d.Day.ToString(),
            "HH" => d.Hour.ToString("00"), "H" => d.Hour.ToString(),
            "hh" => ((d.Hour + 11) % 12 + 1).ToString("00"), "h" => ((d.Hour + 11) % 12 + 1).ToString(),
            "mm" => d.Minute.ToString("00"), "m" => d.Minute.ToString(), "ss" => d.Second.ToString("00"), "s" => d.Second.ToString(),
            "A" => d.Hour < 12 ? "AM" : "PM", "a" => d.Hour < 12 ? "am" : "pm",
            _ => m.Value.Trim('[', ']'),
        });
    }

    private static string Label(string name)
    {
        var s = name.Replace('_', ' ');
        return char.ToUpper(s[0]) + s[1..];
    }

    [GeneratedRegex(@"\{\{|\}\}|\{(?<n>[\p{L}_][\p{L}\p{N}_ -]*?)(?<o>[+-]\d{1,5})?(?<q>\?)?(:(?<a>[^{}\r\n]*)|=(?<d>[^{}]*))?\}")] private static partial Regex TokenRx();
    [GeneratedRegex(@"^\s*(-?\d+)\s*-\s*(-?\d+)\s*$")] private static partial Regex RangeRx();
    [GeneratedRegex(@"\[[^\]]*\]|YYYY|yyyy|YY|yy|M{1,4}|D{1,4}|d{1,4}|HH?|hh?|mm?|ss?|A|a")] private static partial Regex DateRx();
}
