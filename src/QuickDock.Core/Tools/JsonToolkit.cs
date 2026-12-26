using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace QuickDock.Core.Tools;

public enum JKind { Object, Array, String, Number, Boolean, Null }

/// <summary>Nodo con su texto original: formatear no altera números, escapes ni claves repetidas.</summary>
public sealed class JNode
{
    public JKind Kind { get; set; }
    /// <summary>Clave tal como estaba escrita, con comillas. null fuera de un objeto.</summary>
    public string? RawKey { get; set; }
    /// <summary>Literal original de un valor simple.</summary>
    public string Raw { get; set; } = "";
    public List<JNode> Items { get; } = [];
    public JNode? Parent { get; set; }
    public int Index { get; set; }
    /// <summary>Posición en el texto analizado.</summary>
    public int Start { get; set; }
    public int End { get; set; }

    public string? Key => RawKey is null ? null : Unquote(RawKey);
    public bool IsContainer => Kind is JKind.Object or JKind.Array;
    /// <summary>Valor legible: las cadenas, sin comillas ni escapes.</summary>
    public string Value => Kind == JKind.String ? Unquote(Raw) : IsContainer ? JsonToolkit.Write(this, true) : Raw;
    public string Path => Parent is null ? "$" : Parent.Kind == JKind.Array ? $"{Parent.Path}[{Index}]" : Parent.Path + Segment(Key!);
    public int Depth => IsContainer ? 1 + (Items.Count == 0 ? 0 : Items.Max(i => i.Depth)) : 0;
    public IEnumerable<JNode> All() { yield return this; foreach (var i in Items) foreach (var x in i.All()) yield return x; }

    private static string Segment(string k) => k.Length > 0 && (char.IsLetter(k[0]) || k[0] == '_') && k.All(c => char.IsLetterOrDigit(c) || c == '_') ? "." + k : "['" + k.Replace("\\", "\\\\").Replace("'", "\\'") + "']";
    private static string Unquote(string raw) => JsonSerializer.Deserialize<string>(raw)!;
}

public sealed record JsonError(string Message, int Line, int Column, int Offset);
public sealed record JsonChange(string Path, string Kind, string Before, string After);

public static class JsonToolkit
{
    private static readonly JsonSerializerOptions Loose = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public const int MaxDepth = 200;

    /// <exception cref="JsonProblem">Con la posición exacta del error.</exception>
    public static JNode Parse(string text, bool lenient = false)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new JsonProblem(new("No hay ningún JSON", 1, 1, 0));
        var bytes = Encoding.UTF8.GetBytes(text);
        var at = new Positions(text, bytes);
        var r = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = MaxDepth, AllowTrailingCommas = lenient, CommentHandling = lenient ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow });
        JNode? root = null, box = null; string? key = null;
        try
        {
            while (r.Read())
            {
                int start = at.Char((int)r.TokenStartIndex), end = at.Char((int)r.BytesConsumed);
                switch (r.TokenType)
                {
                    case JsonTokenType.PropertyName: key = Quoted(text, start); break;
                    case JsonTokenType.EndObject or JsonTokenType.EndArray: box!.End = end; box = box.Parent; break;
                    default:
                        var n = new JNode { RawKey = key, Parent = box, Start = start, End = end, Index = box?.Items.Count ?? 0, Kind = r.TokenType switch { JsonTokenType.StartObject => JKind.Object, JsonTokenType.StartArray => JKind.Array, JsonTokenType.String => JKind.String, JsonTokenType.Number => JKind.Number, JsonTokenType.Null => JKind.Null, _ => JKind.Boolean } };
                        key = null; root ??= n; box?.Items.Add(n);
                        if (n.IsContainer) box = n; else n.Raw = text[start..end];
                        break;
                }
            }
        }
        catch (JsonException e)
        {
            var offset = at.Offset((int)(e.LineNumber ?? 0), (int)(e.BytePositionInLine ?? 0));
            var before = text.AsSpan(0, Math.Min(offset, text.Length)); var nl = before.LastIndexOf('\n');
            throw new JsonProblem(new(Explain(e, text, offset), before.Count('\n') + 1, offset - nl, offset));
        }
        return root!;
    }
    private static string Quoted(string s, int start) { var i = start + 1; while (s[i] != '"') i += s[i] == '\\' ? 2 : 1; return s[start..(i + 1)]; }

    public static JsonError? Validate(string text) { try { Parse(text); return null; } catch (JsonProblem p) { return p.Error; } }

    private static string Explain(JsonException e, string text, int at)
    {
        var m = e.Message; var c = at < text.Length ? text[at] : '\0';
        if (m.Contains("trailing comma")) return "Sobra una coma antes del cierre";
        if (m.Contains("depth")) return $"Hay más de {MaxDepth} niveles anidados";
        if (c == '\'') return "Las cadenas van entre comillas dobles, no simples";
        if (c == '/') return "JSON no admite comentarios";
        if (c == '\0' || m.Contains("reached the end") || m.Contains("Expected end of string")) return "El texto termina antes de tiempo: falta cerrar algo";
        if (m.Contains("start of a property name")) return "Aquí debe ir una clave entre comillas dobles";
        if (m.Contains("after a property name")) return "Faltan los dos puntos después de la clave";
        if (m.Contains("after a value") || m.Contains("Expected either ','")) return "Falta una coma o un cierre";
        if (m.Contains("escapable") || m.Contains("escape")) return "Hay una barra invertida mal escrita dentro de una cadena";
        if (m.Contains("within a JSON string")) return "Hay un salto de línea o carácter de control dentro de una cadena";
        if (m.Contains("after a single JSON value") || m.Contains("after the end")) return "Hay contenido después del final";
        return c is '}' or ']' ? $"No se esperaba «{c}»" : $"«{c}» no es válido aquí";
    }

    public static string Format(string text, int indent = 2) => Write(Parse(text), false, indent);
    public static string Minify(string text) => Write(Parse(text), true);
    /// <summary>Quita comentarios y comas finales, que es lo que suele traer un JSON de configuración.</summary>
    public static string Repair(string text) => Write(Parse(text, true), false);

    public static string Write(JNode n, bool mini, int indent = 2) { var sb = new StringBuilder(); Write(sb, n, mini, indent, 0); return sb.ToString(); }
    private static void Write(StringBuilder sb, JNode n, bool mini, int indent, int level)
    {
        if (!n.IsContainer) { sb.Append(n.Raw); return; }
        var (a, b) = n.Kind == JKind.Object ? ('{', '}') : ('[', ']');
        sb.Append(a);
        for (var i = 0; i < n.Items.Count; i++)
        {
            if (i > 0) sb.Append(',');
            if (!mini) sb.Append('\n').Append(' ', (level + 1) * indent);
            if (n.Items[i].RawKey is { } k) sb.Append(k).Append(mini ? ":" : ": ");
            Write(sb, n.Items[i], mini, indent, level + 1);
        }
        if (!mini && n.Items.Count > 0) sb.Append('\n').Append(' ', level * indent);
        sb.Append(b);
    }

    public static string Quote(string s) => JsonSerializer.Serialize(s, Loose);

    /// <summary>Lo escrito a mano: si es JSON válido se toma tal cual; si no, es una cadena.</summary>
    public static string Literal(string typed) => typed.Trim().Length > 0 && Validate(typed) is null ? typed.Trim() : Quote(typed);

    public static List<string> Keys(JNode root) => [.. root.All().Where(n => n.RawKey is not null).Select(n => n.Key!).Distinct()];
    /// <summary>Rutas de los valores finales, con los índices tal cual.</summary>
    public static List<string> Paths(JNode root) => [.. root.All().Where(n => !n.IsContainer || n.Items.Count == 0).Select(n => n.Path)];
    public static List<JNode> Duplicates(JNode root) => [.. root.All().Where(n => n.Kind == JKind.Object).SelectMany(o => o.Items.GroupBy(i => i.Key).Where(g => g.Count() > 1).SelectMany(g => g.Skip(1)))];

    /// <summary>Compara el contenido y no el texto: el orden de las claves no cuenta.</summary>
    public static List<JsonChange> Compare(JNode a, JNode b)
    {
        var list = new List<JsonChange>(); Compare(a, b, "$", list); return list;
    }
    private static void Compare(JNode a, JNode b, string path, List<JsonChange> list)
    {
        if (a.Kind != b.Kind) { list.Add(new(path, "Cambia de tipo", Short(a), Short(b))); return; }
        if (!a.IsContainer) { if (!Same(a, b)) list.Add(new(path, "Cambia", Short(a), Short(b))); return; }
        if (a.Kind == JKind.Array)
        {
            for (var i = 0; i < Math.Max(a.Items.Count, b.Items.Count); i++) Pair(i < a.Items.Count ? a.Items[i] : null, i < b.Items.Count ? b.Items[i] : null);
            return;
        }
        // Con claves repetidas vale la última, como en la mayoría de los lectores
        var x = Last(a); var y = Last(b);
        foreach (var k in x.Keys.Union(y.Keys)) Pair(x.GetValueOrDefault(k), y.GetValueOrDefault(k));
        void Pair(JNode? p, JNode? q)
        {
            if (p is null) list.Add(new(q!.Path, "Solo en B", "", Short(q))); else if (q is null) list.Add(new(p.Path, "Solo en A", Short(p), "")); else Compare(p, q, p.Path, list);
        }
        static Dictionary<string, JNode> Last(JNode n) { var d = new Dictionary<string, JNode>(); foreach (var i in n.Items) d[i.Key!] = i; return d; }
    }
    private static bool Same(JNode a, JNode b) => a.Raw == b.Raw || a.Kind == JKind.String && a.Value == b.Value
        || a.Kind == JKind.Number && decimal.TryParse(a.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && decimal.TryParse(b.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && x == y;
    private static string Short(JNode n) { var s = Write(n, true); return s.Length > 160 ? s[..160] + "…" : s; }

    public static readonly IReadOnlyList<string> Samples = ["Usuarios", "Pedido", "Configuración", "GeoJSON", "Respuesta de API"];
    public static string Sample(string kind, int count = 3)
    {
        var r = Random.Shared; string[] first = ["Ana", "Luis", "Marta", "Iván", "Sofía", "Diego"], last = ["Pérez", "Gómez", "Ruiz", "Santos", "Vega"], things = ["Teclado", "Monitor", "Cable USB-C", "Ratón", "Soporte"];
        object Person(int i) { var (f, l) = (first[r.Next(first.Length)], last[r.Next(last.Length)]); return new { id = i, nombre = f + " " + l, correo = $"usuario{i}@example.com", activo = r.Next(2) == 0, roles = new[] { r.Next(3) == 0 ? "admin" : "editor" }, direccion = new { ciudad = "Santo Domingo", pais = "DO" } }; }
        object o = kind switch
        {
            "Pedido" => new { id = Guid.NewGuid(), fecha = DateTime.Now.ToString("s"), cliente = Person(1), lineas = Enumerable.Range(1, count).Select(i => new { sku = $"SKU-{r.Next(1000, 9999)}", producto = things[r.Next(things.Length)], cantidad = r.Next(1, 5), precio = r.Next(500, 9000) / 100m }), notas = (string?)null },
            "Configuración" => new { version = 1, depuracion = false, servidor = new { host = "localhost", puerto = 8080, tls = new { activo = true, certificado = "cert.pem" } }, registros = new { nivel = "info", destinos = new[] { "consola", "archivo" } } },
            "GeoJSON" => new { type = "FeatureCollection", features = Enumerable.Range(1, count).Select(i => new { type = "Feature", properties = new { nombre = $"Punto {i}" }, geometry = new { type = "Point", coordinates = new[] { Math.Round(-70 + r.NextDouble(), 5), Math.Round(18 + r.NextDouble(), 5) } } }) },
            "Respuesta de API" => new { ok = true, pagina = 1, total = count, datos = Enumerable.Range(1, count).Select(Person), siguiente = (string?)null },
            _ => Enumerable.Range(1, count).Select(Person),
        };
        return Format(JsonSerializer.Serialize(o, Loose));
    }

    /// <summary>De bytes UTF-8 a caracteres, avanzando una sola vez por el texto.</summary>
    private sealed class Positions(string text, byte[] bytes)
    {
        private readonly bool _ascii = bytes.Length == text.Length;
        private int _b, _c;
        public int Char(int b)
        {
            if (_ascii) return b;
            if (b < _b) (_b, _c) = (0, 0);
            _c += Encoding.UTF8.GetCharCount(bytes, _b, b - _b); _b = b;
            return _c;
        }
        public int Offset(int line, int col) { var i = 0; for (; line > 0; line--) i = Array.IndexOf(bytes, (byte)'\n', i) + 1; return Encoding.UTF8.GetCharCount(bytes, 0, Math.Min(bytes.Length, i + col)); }
    }
}

public sealed class JsonProblem(JsonError e) : FormatException($"{e.Message} (línea {e.Line}, columna {e.Column})") { public JsonError Error => e; }
