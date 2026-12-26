using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace QuickDock.Core.Tools;

/// <summary>JSON, YAML, CSV y XML. Todo pasa por JSON, así que cada formato solo necesita ida y vuelta con él.</summary>
public static partial class DataConvert
{
    public static string Run(string text, string from, string to)
    {
        var json = from switch { "json" => JsonToolkit.Parse(text), "yaml" => JsonToolkit.Parse(YamlToJson(text)), "csv" => JsonToolkit.Parse(CsvToJson(text)), "xml" => JsonToolkit.Parse(XmlToJson(text)), _ => throw new FormatException("Formato de datos desconocido: " + from) };
        return to switch { "json" => JsonToolkit.Write(json, false), "yaml" => ToYaml(json), "csv" => ToCsv(json), "xml" => ToXml(json), _ => throw new FormatException("Formato de datos desconocido: " + to) };
    }

    // ── YAML ──────────────────────────────────────────────────────────────

    public static string ToYaml(JNode root)
    {
        var w = new StringWriter { NewLine = "\n" };
        var e = new Emitter(w, new EmitterSettings().WithBestWidth(int.MaxValue).WithNewLine("\n"));
        e.Emit(new StreamStart()); e.Emit(new DocumentStart(null, null, true));
        Emit(root);
        e.Emit(new DocumentEnd(true)); e.Emit(new StreamEnd());
        return w.ToString().TrimEnd() + "\n";

        void Text(string s) => e.Emit(new Scalar(null, null, s, s.Contains('\n') && !s.Contains('\r') ? ScalarStyle.Literal : MustQuote(s) ? ScalarStyle.DoubleQuoted : ScalarStyle.Any, true, true));
        void Emit(JNode n)
        {
            switch (n.Kind)
            {
                case JKind.Object:
                    e.Emit(new MappingStart(null, null, true, n.Items.Count == 0 ? MappingStyle.Flow : MappingStyle.Block));
                    foreach (var i in n.Items) { Text(i.Key!); Emit(i); }
                    e.Emit(new MappingEnd()); break;
                case JKind.Array:
                    e.Emit(new SequenceStart(null, null, true, n.Items.Count == 0 ? SequenceStyle.Flow : SequenceStyle.Block));
                    foreach (var i in n.Items) Emit(i);
                    e.Emit(new SequenceEnd()); break;
                case JKind.String: Text(n.Value); break;
                default: e.Emit(new Scalar(null, null, n.Raw, ScalarStyle.Plain, true, false)); break;
            }
        }
    }
    /// <summary>«no», «1.0» o una fecha cambiarían de tipo sin comillas en algún lector de YAML.</summary>
    private static bool MustQuote(string s) => s.Length == 0 || s != s.Trim() || AmbiguousRx().IsMatch(s);

    public static string YamlToJson(string yaml)
    {
        var y = new YamlStream();
        try { y.Load(new StringReader(yaml)); }
        catch (YamlException e) { throw new FormatException($"YAML no válido en la línea {e.Start.Line}, columna {e.Start.Column}: {e.InnerException?.Message ?? e.Message}"); }
        if (y.Documents.Count == 0) throw new FormatException("No hay ningún YAML");
        var budget = 500_000; // un alias puede repetir un bloque enorme muchas veces
        var sb = new StringBuilder();
        if (y.Documents.Count == 1) Write(y.Documents[0].RootNode, 0);
        else { sb.Append('['); for (var i = 0; i < y.Documents.Count; i++) { if (i > 0) sb.Append(','); Write(y.Documents[i].RootNode, 0); } sb.Append(']'); }
        return JsonToolkit.Format(sb.ToString());

        void Write(YamlNode n, int depth)
        {
            if (--budget < 0 || depth > JsonToolkit.MaxDepth) throw new FormatException("El YAML se expande demasiado: revisa sus alias");
            switch (n)
            {
                case YamlMappingNode m:
                    var done = new HashSet<string>(); sb.Append('{');
                    foreach (var (k, v) in Merged(m, 0)) { var key = k is YamlScalarNode s ? s.Value ?? "" : k.ToString(); if (!done.Add(key)) continue; if (done.Count > 1) sb.Append(','); sb.Append(JsonToolkit.Quote(key)).Append(':'); Write(v, depth + 1); }
                    sb.Append('}'); break;
                case YamlSequenceNode q: sb.Append('['); var first = true; foreach (var i in q) { if (!first) sb.Append(','); first = false; Write(i, depth + 1); } sb.Append(']'); break;
                case YamlScalarNode s: sb.Append(s.Style is ScalarStyle.Plain or ScalarStyle.Any && (s.Tag.IsEmpty || s.Tag.Value != "tag:yaml.org,2002:str") ? Plain(s.Value ?? "") : JsonToolkit.Quote(s.Value ?? "")); break;
            }
        }
        static IEnumerable<KeyValuePair<YamlNode, YamlNode>> Merged(YamlMappingNode m, int level)
        {
            if (level > 20) yield break;
            foreach (var p in m.Children) if (p.Key is not YamlScalarNode { Value: "<<" }) yield return p;
            foreach (var p in m.Children)
                if (p.Key is YamlScalarNode { Value: "<<" })
                    foreach (var src in p.Value is YamlSequenceNode q ? q.OfType<YamlMappingNode>() : p.Value is YamlMappingNode one ? [one] : [])
                        foreach (var x in Merged(src, level + 1)) yield return x;
        }
    }
    private static string Plain(string v)
    {
        if (v is "" or "~" or "null" or "Null" or "NULL") return "null";
        if (v is "true" or "True" or "TRUE") return "true";
        if (v is "false" or "False" or "FALSE") return "false";
        if (JsonNumberRx().IsMatch(v)) return v;
        if (IntRx().IsMatch(v)) return System.Numerics.BigInteger.Parse(v.TrimStart('+'), CultureInfo.InvariantCulture).ToString();
        if (v.StartsWith("0x") && long.TryParse(v[2..], NumberStyles.HexNumber, null, out var h)) return h.ToString();
        if (FloatRx().IsMatch(v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)) return d.ToString("R", CultureInfo.InvariantCulture);
        return JsonToolkit.Quote(v);
    }

    // ── CSV ───────────────────────────────────────────────────────────────

    public static string ToCsv(JNode root, char sep = ',')
    {
        // {"datos":[…]} es la forma más común de una respuesta: se usa su única lista
        if (root.Kind == JKind.Object && root.Items.Where(i => i.Kind == JKind.Array && i.Items.Any(x => x.Kind == JKind.Object)).ToList() is [var only]) root = only;
        var rows = root.Kind == JKind.Array ? root.Items : root.Kind == JKind.Object ? [root] : throw new FormatException("Para CSV hace falta una lista de objetos");
        if (rows.Count == 0) return "";
        var cols = new List<string>(); var seen = new HashSet<string>(); var data = new List<Dictionary<string, string>>();
        foreach (var r in rows)
        {
            var d = new Dictionary<string, string>();
            if (r.Kind == JKind.Object) Flat(r, "", d); else d[rows.All(x => x.Kind != JKind.Object) ? "valor" : throw new FormatException("La lista mezcla objetos y valores sueltos: no cabe en una tabla")] = Cell(r);
            foreach (var k in d.Keys) if (seen.Add(k)) cols.Add(k);
            data.Add(d);
        }
        var sb = new StringBuilder().AppendJoin(sep, cols.Select(c => Esc(c, sep))).Append("\r\n");
        foreach (var d in data) sb.AppendJoin(sep, cols.Select(c => Esc(d.GetValueOrDefault(c, ""), sep))).Append("\r\n");
        return sb.ToString();
        static void Flat(JNode n, string pre, Dictionary<string, string> d) { foreach (var i in n.Items) { var k = pre + i.Key; if (i.Kind == JKind.Object && i.Items.Count > 0) Flat(i, k + ".", d); else d[k] = Cell(i); } }
        static string Cell(JNode n) => n.Kind == JKind.Null ? "" : n.Kind == JKind.Array && n.Items.All(i => !i.IsContainer) ? string.Join("; ", n.Items.Select(i => i.Value)) : n.Value;
    }
    public static string Esc(string s, char sep = ',') => s.AsSpan().IndexOfAny([sep, '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    public static List<List<string>> ReadCsv(string text, char? separator = null)
    {
        text = text.TrimStart('\uFEFF');
        var head = text.Split('\n')[0];
        var sep = separator ?? new[] { ',', ';', '\t', '|' }.MaxBy(c => head.Count(x => x == c));
        var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder(); var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == sep) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') { row.Add(cell.ToString().TrimEnd('\r')); cell.Clear(); if (row.Count > 1 || row[0].Length > 0) rows.Add(row); row = []; }
            else cell.Append(c);
        }
        if (quoted) throw new FormatException("El CSV termina con unas comillas sin cerrar");
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }
    public static string CsvToJson(string text)
    {
        var rows = ReadCsv(text);
        if (rows.Count == 0) throw new FormatException("El CSV está vacío");
        var head = rows[0].Select((h, i) => h.Trim().Length > 0 ? h.Trim() : $"columna{i + 1}").ToList();
        for (var i = 0; i < head.Count; i++) { var n = 2; var h = head[i]; while (head.IndexOf(head[i]) < i) head[i] = $"{h}_{n++}"; }
        var sb = new StringBuilder("[");
        foreach (var (r, y) in rows.Skip(1).Select((r, y) => (r, y)))
            sb.Append(y > 0 ? "," : "").Append('{').AppendJoin(',', head.Select((h, i) => JsonToolkit.Quote(h) + ":" + Typed(i < r.Count ? r[i] : ""))).Append('}');
        return JsonToolkit.Format(sb.Append(']').ToString());
        // «007» y los teléfonos con + se quedan como texto
        static string Typed(string v) => v is "true" or "false" ? v : v.Length is > 0 and <= 17 && JsonNumberRx().IsMatch(v) ? v : JsonToolkit.Quote(v);
    }

    // ── XML ───────────────────────────────────────────────────────────────

    public static string ToXml(JNode root)
    {
        var top = root is { Kind: JKind.Object, Items: [{ Kind: not JKind.Array } one] } ? Element(one.Key!, one) : Element("raiz", root);
        return new XDeclaration("1.0", "utf-8", null) + "\n" + top;
        static XElement Element(string name, JNode n)
        {
            var e = new XElement(Name(name));
            if (Name(name) != name) e.SetAttributeValue("clave", Clean(name));
            if (n.Kind == JKind.Object)
                foreach (var i in n.Items)
                {
                    if (i.Key!.StartsWith('@') && !i.IsContainer && Name(i.Key[1..]) == i.Key[1..]) e.SetAttributeValue(i.Key[1..], Clean(i.Kind == JKind.Null ? "" : i.Value));
                    else if (i.Key == "#text" && !i.IsContainer) e.Add(new XText(Clean(i.Value)));
                    else if (i.Kind == JKind.Array) foreach (var x in i.Items) e.Add(Element(i.Key, x));
                    else e.Add(Element(i.Key, i));
                }
            else if (n.Kind == JKind.Array) foreach (var x in n.Items) e.Add(Element("elemento", x));
            else if (n.Kind != JKind.Null) e.Add(new XText(Clean(n.Value)));
            return e;
        }
        static string Name(string s) { s = NameRx().Replace(s, "_"); return s.Length == 0 || !(char.IsLetter(s[0]) || s[0] == '_') ? "_" + s : s; }
        static string Clean(string s) => string.Concat(s.Where((c, i) => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
    }

    public static string XmlToJson(string xml)
    {
        XDocument d;
        try { using var r = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\n', '\r', '\t')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); d = XDocument.Load(r); }
        catch (XmlException e) { throw new FormatException($"XML no válido en la línea {e.LineNumber}, columna {e.LinePosition}: {e.Message}"); }
        return JsonToolkit.Format("{" + JsonToolkit.Quote(d.Root!.Name.LocalName) + ":" + Value(d.Root, 0) + "}");
        static string Value(XElement e, int depth)
        {
            if (depth > JsonToolkit.MaxDepth - 4) throw new FormatException("El XML tiene demasiados niveles");
            var attrs = e.Attributes().Where(a => !a.IsNamespaceDeclaration).ToList();
            var text = string.Concat(e.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
            if (!e.HasElements && attrs.Count == 0) return text.Length == 0 && e.IsEmpty ? "null" : JsonToolkit.Quote(text);
            var parts = attrs.Select(a => JsonToolkit.Quote("@" + a.Name.LocalName) + ":" + JsonToolkit.Quote(a.Value)).ToList();
            if (text.Length > 0) parts.Add("\"#text\":" + JsonToolkit.Quote(text));
            parts.AddRange(e.Elements().GroupBy(x => x.Name.LocalName).Select(g => JsonToolkit.Quote(g.Key) + ":" + (g.Count() == 1 ? Value(g.First(), depth + 1) : "[" + string.Join(",", g.Select(x => Value(x, depth + 1))) + "]")));
            return "{" + string.Join(",", parts) + "}";
        }
    }

    [GeneratedRegex(@"^(~|null|true|false|yes|no|on|off|y|n|[-+]?[\d.][\d_.,:eExXoa-fA-F+-]*|[-+]?\.(inf|nan)|<<|=|\d{4}-\d.*)$", RegexOptions.IgnoreCase)] private static partial Regex AmbiguousRx();
    [GeneratedRegex(@"^-?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?$")] private static partial Regex JsonNumberRx();
    [GeneratedRegex(@"^[-+]?\d+$")] private static partial Regex IntRx();
    [GeneratedRegex(@"^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?$")] private static partial Regex FloatRx();
    [GeneratedRegex(@"[^\p{L}\p{Nd}_.-]")] private static partial Regex NameRx();
}
