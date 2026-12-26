using System.Text;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using QuickDock.Core.Text;

namespace QuickDock.Core.Tools;

public enum MdKind { Paragraph, Heading, Item, Code, Table, Rule }
public sealed record MdRun(string Text, bool Bold = false, bool Italic = false, bool Strike = false, bool Code = false, string? Link = null, string? Image = null);

/// <summary>Un bloque ya aplanado. La vista previa, el PDF y el DOCX recorren la misma lista, así que muestran lo mismo.</summary>
public sealed class MdBlock
{
    public MdKind Kind { get; init; }
    public List<MdRun> Runs { get; init; } = [];
    /// <summary>Nivel del encabezado, o de anidamiento en listas (1 = primer nivel).</summary>
    public int Level { get; init; }
    public int Quote { get; init; }
    /// <summary>Número del elemento; 0 en listas con viñetas.</summary>
    public int Number { get; init; }
    public bool? Checked { get; init; }
    public string Text { get; init; } = "";
    public string Language { get; init; } = "";
    /// <summary>Filas de celdas; la primera es la cabecera.</summary>
    public List<List<List<MdRun>>> Rows { get; init; } = [];
    public List<int> Align { get; init; } = [];
    /// <summary>Línea del texto original, desde 0. Sirve para sincronizar el desplazamiento.</summary>
    public int Line { get; init; }
}

public static class MdModel
{
    public static List<MdBlock> Parse(string md)
    {
        var list = new List<MdBlock>(); Walk(Markdig.Markdown.Parse(md, Markdown.Pipeline), 0, 0); return list;
        void Walk(ContainerBlock box, int quote, int level)
        {
            foreach (var b in box)
                switch (b)
                {
                    case HeadingBlock h: list.Add(new() { Kind = MdKind.Heading, Level = h.Level, Runs = Runs(h.Inline), Quote = quote, Line = h.Line }); break;
                    case ParagraphBlock p: list.Add(new() { Kind = MdKind.Paragraph, Level = level, Runs = Runs(p.Inline), Quote = quote, Line = p.Line }); break;
                    case ThematicBreakBlock: list.Add(new() { Kind = MdKind.Rule, Quote = quote, Line = b.Line }); break;
                    case CodeBlock c: list.Add(new() { Kind = MdKind.Code, Level = level, Text = c.Lines.ToString().TrimEnd('\n', '\r'), Language = (c as FencedCodeBlock)?.Info ?? "", Quote = quote, Line = c.Line }); break;
                    case QuoteBlock q: Walk(q, quote + 1, level); break;
                    case ListBlock l:
                        var n = l.IsOrdered && int.TryParse(l.OrderedStart, out var from) ? from : 1;
                        foreach (var it in l.OfType<ListItemBlock>())
                        {
                            var first = it.Count > 0 && it[0] is ParagraphBlock ? (ParagraphBlock)it[0] : null;
                            list.Add(new() { Kind = MdKind.Item, Level = level + 1, Number = l.IsOrdered ? n++ : 0, Quote = quote, Line = it.Line, Checked = first?.Inline?.FirstChild is TaskList t ? t.Checked : null, Runs = first is null ? [] : Runs(first.Inline) });
                            if (first is not null) it.RemoveAt(0);
                            Walk(it, quote, level + 1);
                        }
                        break;
                    case Table t:
                        list.Add(new() { Kind = MdKind.Table, Quote = quote, Line = t.Line, Align = [.. t.ColumnDefinitions.Select(c => c.Alignment is { } a ? (int)a : 0)],
                            Rows = [.. t.OfType<TableRow>().Select(r => r.OfType<TableCell>().Select(c => c.OfType<ParagraphBlock>().SelectMany(p => Runs(p.Inline)).ToList()).ToList())] });
                        break;
                    case ContainerBlock c: Walk(c, quote, level); break;
                }
        }
    }

    private static List<MdRun> Runs(ContainerInline? box)
    {
        var r = new List<MdRun>(); if (box is not null) Walk(box, new("")); 
        if (r.Count > 0 && r[0].Image is null) r[0] = r[0] with { Text = r[0].Text.TrimStart() };
        return r;
        void Add(MdRun x) { if (r.Count > 0 && r[^1].Image is null && x.Image is null && r[^1] with { Text = "" } == x with { Text = "" }) r[^1] = x with { Text = r[^1].Text + x.Text }; else r.Add(x); }
        void Walk(ContainerInline c, MdRun s)
        {
            foreach (var i in c)
                switch (i)
                {
                    case LiteralInline l: Add(s with { Text = l.Content.ToString() }); break;
                    case CodeInline k: Add(s with { Text = k.Content, Code = true }); break;
                    case LineBreakInline b: Add(s with { Text = b.IsHard ? "\n" : " " }); break;
                    case HtmlEntityInline e: Add(s with { Text = e.Transcoded.ToString() }); break;
                    case AutolinkInline a: Add(s with { Text = a.Url, Link = a.IsEmail ? "mailto:" + a.Url : a.Url }); break;
                    case EmphasisInline e: Walk(e, e.DelimiterChar == '~' ? s with { Strike = true } : e.DelimiterCount >= 2 ? s with { Bold = true } : s with { Italic = true }); break;
                    case LinkInline { IsImage: true } g: Add(s with { Text = Plain(g), Image = g.Url ?? "" }); break;
                    case LinkInline l: Walk(l, s with { Link = l.Url }); break;
                    case ContainerInline o: Walk(o, s); break;
                }
        }
        static string Plain(ContainerInline c) => string.Concat(c.Descendants<LiteralInline>().Select(l => l.Content.ToString()));
    }

    /// <summary>Texto sin marcas, con viñetas, números y tablas alineadas.</summary>
    public static string ToText(IReadOnlyList<MdBlock> blocks)
    {
        var o = new StringBuilder(); MdBlock? last = null;
        static string Plain(IEnumerable<MdRun> r) => string.Concat(r.Select(x => x.Image is { } i ? $"[{(x.Text.Length > 0 ? x.Text : i)}]" : x.Link is { } l && l != x.Text && l != "mailto:" + x.Text ? $"{x.Text} ({l})" : x.Text));
        foreach (var b in blocks)
        {
            if (last is not null) o.Append(last.Kind == MdKind.Item && b.Kind == MdKind.Item ? "\n" : "\n\n");
            var pad = new string(' ', Math.Max(0, b.Level - (b.Kind == MdKind.Item ? 1 : 0)) * 4 * (b.Kind == MdKind.Heading ? 0 : 1));
            o.Append(b.Kind switch
            {
                MdKind.Item => pad + (b.Checked is { } c ? c ? "[x] " : "[ ] " : b.Number > 0 ? b.Number + ". " : "• ") + Plain(b.Runs), MdKind.Code => pad + b.Text.Replace("\n", "\n" + pad), MdKind.Rule => new string('─', 40),
                MdKind.Table => Table(b), _ => pad + Plain(b.Runs).Replace("\n", "\n" + pad),
            });
            last = b;
        }
        return o.Append('\n').ToString();
        static string Table(MdBlock b)
        {
            var rows = b.Rows.Select(r => r.Select(Plain).ToList()).ToList(); var w = Enumerable.Range(0, rows.Max(r => r.Count)).Select(i => rows.Max(r => i < r.Count ? r[i].Length : 0)).ToList();
            return string.Join("\n", rows.Select(r => string.Join("   ", w.Select((n, i) => (i < r.Count ? r[i] : "").PadRight(n))).TrimEnd()));
        }
    }

    /// <summary>Solo imágenes del propio equipo: ni la vista previa ni la exportación se conectan a Internet.</summary>
    public static string? LocalImage(string url, string? baseDir)
    {
        try
        {
            url = Uri.UnescapeDataString(url);
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) url = new Uri(url).LocalPath; else if (url.Contains("://") || url.StartsWith("data:")) return null;
            var p = Path.IsPathRooted(url) ? url : baseDir is { Length: > 0 } ? Path.Combine(baseDir, url) : null;
            if (p is null || p.StartsWith(@"\\") || p.StartsWith("//")) return null; // una ruta de red enviaría credenciales a ese equipo
            return File.Exists(p) ? Path.GetFullPath(p) : null;
        }
        catch (Exception e) when (e is ArgumentException or UriFormatException or NotSupportedException or IOException) { return null; }
    }

    public static string TitleOf(string md) { var b = Parse(md.Length > 4000 ? md[..4000] : md).FirstOrDefault(x => x.Kind is MdKind.Heading or MdKind.Paragraph && x.Runs.Count > 0); var s = b is null ? "" : string.Concat(b.Runs.Select(r => r.Text)).ReplaceLineEndings(" ").Trim(); return s.Length > 48 ? s[..48].TrimEnd() + "…" : s; }

    /// <summary>Escapa lo que Markdown interpretaría, para llevar texto corriente a Markdown sin cambiarlo.</summary>
    public static string Escape(string s)
    {
        var b = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++) { if (s[i] is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '~' or '|' || s[i] is '#' or '+' or '-' or '>' && (i == 0 || s[i - 1] == '\n')) b.Append('\\'); b.Append(s[i]); }
        return System.Text.RegularExpressions.Regex.Replace(b.ToString(), @"(?m)^(\s*\d+)([.)])(?=\s)", "$1\\$2");
    }
}
