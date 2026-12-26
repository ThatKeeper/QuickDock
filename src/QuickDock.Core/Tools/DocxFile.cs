using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace QuickDock.Core.Tools;

/// <summary>Lee y escribe DOCX (un ZIP con XML) sin Word: encabezados, énfasis, listas, enlaces, tablas, código, citas e imágenes locales.</summary>
public static class DocxFile
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", P = "http://schemas.openxmlformats.org/package/2006/relationships",
        Ct = "http://schemas.openxmlformats.org/package/2006/content-types", Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing", A = "http://schemas.openxmlformats.org/drawingml/2006/main", Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";

    public static void Write(Stream output, IReadOnlyList<MdBlock> blocks, string? baseDir = null)
    {
        var rels = new List<XElement>(); var media = new List<(string Name, byte[] Data)>(); var body = new XElement(W + "body"); var orderedLists = 0; var lastNumbered = new Dictionary<int, int>();
        string Rel(string type, string target, bool external) { var id = "rId" + (rels.Count + 10); rels.Add(new XElement(P + "Relationship", new XAttribute("Id", id), new XAttribute("Type", R.NamespaceName + "/" + type), new XAttribute("Target", target), external ? new XAttribute("TargetMode", "External") : null)); return id; }
        XElement Val(string name, object v) => new(W + name, new XAttribute(W + "val", v));
        IEnumerable<XElement> Text(string s, params XElement?[] props)
        {
            var parts = s.Split('\n'); var r = new XElement(W + "r"); if (props.Any(p => p is not null)) r.Add(new XElement(W + "rPr", props));
            for (var i = 0; i < parts.Length; i++) { if (i > 0) r.Add(new XElement(W + "br")); r.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), Clean(parts[i]))); }
            yield return r;
        }
        IEnumerable<XElement> Runs(IEnumerable<MdRun> runs, bool bold = false)
        {
            foreach (var r in runs)
            {
                if (r.Image is { } url) { if (MdModel.LocalImage(url, baseDir) is { } f && Image(f, r.Text) is { } pic) yield return pic; else foreach (var x in Text($"[{(r.Text.Length > 0 ? r.Text : "imagen")}: {url}]", new XElement(W + "i"))) yield return x; continue; }
                var link = r.Link is { Length: > 0 } l && Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" ? Rel("hyperlink", r.Link!, true) : null;
                var t = Text(r.Text, link is not null ? Val("rStyle", "Hyperlink") : r.Code ? Val("rStyle", "Codigo") : null, r.Bold || bold ? new XElement(W + "b") : null, r.Italic ? new XElement(W + "i") : null, r.Strike ? new XElement(W + "strike") : null);
                if (link is not null) yield return new XElement(W + "hyperlink", new XAttribute(R + "id", link), t); else foreach (var x in t) yield return x;
            }
        }
        XElement? Image(string file, string alt)
        {
            var d = File.ReadAllBytes(file); if (Size(d) is not { } s) return null;
            var name = $"imagen{media.Count + 1}{s.Ext}"; media.Add((name, d)); var id = Rel("image", "media/" + name, false);
            var k = Math.Min(1, 600.0 / s.W); long cx = (long)(s.W * k * 9525), cy = (long)(s.H * k * 9525); var n = media.Count;
            return new XElement(W + "r", new XElement(W + "drawing", new XElement(Wp + "inline", new XElement(Wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)), new XElement(Wp + "docPr", new XAttribute("id", n), new XAttribute("name", name), new XAttribute("descr", Clean(alt))),
                new XElement(A + "graphic", new XElement(A + "graphicData", new XAttribute("uri", Pic.NamespaceName), new XElement(Pic + "pic", new XElement(Pic + "nvPicPr", new XElement(Pic + "cNvPr", new XAttribute("id", n), new XAttribute("name", name)), new XElement(Pic + "cNvPicPr")),
                    new XElement(Pic + "blipFill", new XElement(A + "blip", new XAttribute(R + "embed", id)), new XElement(A + "stretch", new XElement(A + "fillRect"))),
                    new XElement(Pic + "spPr", new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))), new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")))))))));
        }
        XElement Para(string? style, IEnumerable<XElement> runs, params XElement?[] props) => new(W + "p", new XElement(W + "pPr", style is null ? null : Val("pStyle", style), props), runs);
        foreach (var b in blocks)
        {
            var quote = b.Quote > 0 ? "Quote" : null; XElement? Indent(int n) => n > 0 ? new XElement(W + "ind", new XAttribute(W + "left", n * 720)) : null;
            switch (b.Kind)
            {
                case MdKind.Heading: body.Add(Para("Heading" + b.Level, Runs(b.Runs))); break;
                case MdKind.Paragraph: body.Add(Para(quote, Runs(b.Runs), Indent(b.Level + Math.Max(0, b.Quote - 1)))); break;
                case MdKind.Rule: body.Add(Para(null, [], new XElement(W + "pBdr", new XElement(W + "bottom", new XAttribute(W + "val", "single"), new XAttribute(W + "sz", 6), new XAttribute(W + "space", 1), new XAttribute(W + "color", "B8B0D8"))))); break;
                case MdKind.Code: body.Add(Para("CodigoBloque", Text(b.Text), Indent(b.Level))); break;
                case MdKind.Item:
                    if (b.Number == 0) lastNumbered.Remove(b.Level); else if (!lastNumbered.ContainsKey(b.Level) || b.Number == 1) lastNumbered[b.Level] = ++orderedLists;
                    foreach (var deeper in lastNumbered.Keys.Where(k => k > b.Level).ToList()) lastNumbered.Remove(deeper);
                    var mark = b.Checked is { } c ? Text(c ? "☑ " : "☐ ") : [];
                    body.Add(Para("ListParagraph", mark.Concat(Runs(b.Runs)), new XElement(W + "numPr", Val("ilvl", Math.Min(8, b.Level - 1)), Val("numId", b.Number == 0 ? 1 : 1 + lastNumbered[b.Level])))); break;
                case MdKind.Table:
                    var cols = b.Rows.Max(r => r.Count);
                    body.Add(new XElement(W + "tbl", new XElement(W + "tblPr", Val("tblStyle", "TableGrid"), new XElement(W + "tblW", new XAttribute(W + "w", 5000), new XAttribute(W + "type", "pct"))), new XElement(W + "tblGrid", Enumerable.Range(0, cols).Select(_ => new XElement(W + "gridCol", new XAttribute(W + "w", 9000 / cols)))),
                        b.Rows.Select((r, i) => new XElement(W + "tr", Enumerable.Range(0, cols).Select(k => new XElement(W + "tc", new XElement(W + "tcPr", new XElement(W + "tcW", new XAttribute(W + "w", 9000 / cols), new XAttribute(W + "type", "dxa"))), Para(null, k < r.Count ? Runs(r[k], i == 0) : [], new XElement(W + "spacing", new XAttribute(W + "after", 0)), k < b.Align.Count && b.Align[k] > 0 ? Val("jc", b.Align[k] == 1 ? "center" : "right") : null)))))));
                    body.Add(Para(null, [])); break;
            }
        }
        body.Add(new XElement(W + "sectPr", new XElement(W + "pgSz", new XAttribute(W + "w", 11906), new XAttribute(W + "h", 16838)), new XElement(W + "pgMar", new XAttribute(W + "top", 1304), new XAttribute(W + "right", 1304), new XAttribute(W + "bottom", 1304), new XAttribute(W + "left", 1304), new XAttribute(W + "header", 708), new XAttribute(W + "footer", 708), new XAttribute(W + "gutter", 0))));

        using var zip = new ZipArchive(output, ZipArchiveMode.Create, true);
        void Put(string name, XElement x) { using var s = zip.CreateEntry(name).Open(); using var w = XmlWriter.Create(s, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }); new XDocument(new XDeclaration("1.0", "utf-8", "yes"), x).Save(w); }
        XElement Default(string ext, string type) => new(Ct + "Default", new XAttribute("Extension", ext), new XAttribute("ContentType", type)); XElement Part(string name, string type) => new(Ct + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml." + type + "+xml"));
        XElement Link(string id, string type, string target) => new(P + "Relationship", new XAttribute("Id", id), new XAttribute("Type", R.NamespaceName + "/" + type), new XAttribute("Target", target));
        Put("[Content_Types].xml", new XElement(Ct + "Types", Default("rels", "application/vnd.openxmlformats-package.relationships+xml"), Default("xml", "application/xml"), Default("png", "image/png"), Default("jpg", "image/jpeg"), Default("gif", "image/gif"), Part("/word/document.xml", "document.main"), Part("/word/styles.xml", "styles"), Part("/word/numbering.xml", "numbering")));
        Put("_rels/.rels", new XElement(P + "Relationships", Link("rId1", "officeDocument", "word/document.xml")));
        Put("word/_rels/document.xml.rels", new XElement(P + "Relationships", Link("rId1", "styles", "styles.xml"), Link("rId2", "numbering", "numbering.xml"), rels));
        Put("word/document.xml", new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", R), new XAttribute(XNamespace.Xmlns + "wp", Wp), body));
        Put("word/styles.xml", Styles()); Put("word/numbering.xml", Numbering(orderedLists));
        foreach (var (name, data) in media) { using var s = zip.CreateEntry("word/media/" + name).Open(); s.Write(data); }

        XElement Styles()
        {
            XElement Style(string id, string name, string type, XElement? pPr, params XElement[] rPr) => new(W + "style", new XAttribute(W + "type", type), new XAttribute(W + "styleId", id), Val("name", name), type == "paragraph" && id != "Normal" ? Val("basedOn", "Normal") : null, pPr, rPr.Length > 0 ? new XElement(W + "rPr", rPr) : null);
            XElement Space(int before, int after) => new(W + "spacing", new XAttribute(W + "before", before), new XAttribute(W + "after", after)); XElement Mono() => new(W + "rFonts", new XAttribute(W + "ascii", "Consolas"), new XAttribute(W + "hAnsi", "Consolas"), new XAttribute(W + "cs", "Consolas"));
            XElement Shade() => new(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", "F1EDFB"));
            var s = new XElement(W + "styles", new XAttribute(XNamespace.Xmlns + "w", W), new XElement(W + "docDefaults", new XElement(W + "rPrDefault", new XElement(W + "rPr", new XElement(W + "rFonts", new XAttribute(W + "ascii", "Calibri"), new XAttribute(W + "hAnsi", "Calibri"), new XAttribute(W + "cs", "Calibri")), Val("sz", 22)))),
                Style("Normal", "Normal", "paragraph", new XElement(W + "pPr", new XElement(W + "spacing", new XAttribute(W + "after", 140), new XAttribute(W + "line", 276), new XAttribute(W + "lineRule", "auto")))));
            var sizes = new[] { 36, 30, 26, 24, 22, 22 };
            for (var i = 0; i < 6; i++) s.Add(Style($"Heading{i + 1}", $"heading {i + 1}", "paragraph", new XElement(W + "pPr", new XElement(W + "keepNext"), Space(i == 0 ? 120 : 320 - i * 30, 100), Val("outlineLvl", i)), new XElement(W + "b"), Val("sz", sizes[i])));
            s.Add(Style("Quote", "Quote", "paragraph", new XElement(W + "pPr", new XElement(W + "pBdr", new XElement(W + "left", new XAttribute(W + "val", "single"), new XAttribute(W + "sz", 18), new XAttribute(W + "space", 10), new XAttribute(W + "color", "B8B0D8"))), new XElement(W + "ind", new XAttribute(W + "left", 360))), new XElement(W + "i"), Val("color", "5C567F")),
                Style("ListParagraph", "List Paragraph", "paragraph", new XElement(W + "pPr", Space(0, 60))), Style("CodigoBloque", "Código", "paragraph", new XElement(W + "pPr", Shade(), new XElement(W + "spacing", new XAttribute(W + "after", 160), new XAttribute(W + "line", 250), new XAttribute(W + "lineRule", "auto"))), Mono(), Val("sz", 19)),
                Style("Codigo", "Código en línea", "character", null, Mono(), Val("sz", 20), Shade()), Style("Hyperlink", "Hyperlink", "character", null, Val("color", "6D35E8"), Val("u", "single")),
                new XElement(W + "style", new XAttribute(W + "type", "table"), new XAttribute(W + "styleId", "TableGrid"), Val("name", "Table Grid"), new XElement(W + "tblPr", new XElement(W + "tblBorders", new[] { "top", "left", "bottom", "right", "insideH", "insideV" }.Select(e => new XElement(W + e, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", 4), new XAttribute(W + "color", "B8B0D8")))),
                    new XElement(W + "tblCellMar", new[] { "top", "left", "bottom", "right" }.Select(e => new XElement(W + e, new XAttribute(W + "w", e is "left" or "right" ? 110 : 60), new XAttribute(W + "type", "dxa")))))));
            return s;
        }
        XElement Numbering(int n)
        {
            XElement Levels(int id, bool ordered) => new(W + "abstractNum", new XAttribute(W + "abstractNumId", id), Val("multiLevelType", "hybridMultilevel"), Enumerable.Range(0, 9).Select(l => new XElement(W + "lvl", new XAttribute(W + "ilvl", l), Val("start", 1), Val("numFmt", ordered ? "decimal" : "bullet"), Val("lvlText", ordered ? $"%{l + 1}." : l % 2 == 0 ? "•" : "◦"), Val("lvlJc", "left"),
                new XElement(W + "pPr", new XElement(W + "ind", new XAttribute(W + "left", 720 * (l + 1)), new XAttribute(W + "hanging", 360))))));
            return new XElement(W + "numbering", new XAttribute(XNamespace.Xmlns + "w", W), Levels(0, false), Levels(1, true), new XElement(W + "num", new XAttribute(W + "numId", 1), Val("abstractNumId", 0)),
                Enumerable.Range(2, n).Select(i => new XElement(W + "num", new XAttribute(W + "numId", i), Val("abstractNumId", 1), Enumerable.Range(0, 9).Select(l => new XElement(W + "lvlOverride", new XAttribute(W + "ilvl", l), Val("startOverride", 1))))));
        }
    }
    private static string Clean(string s) => string.Concat(s.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));

    /// <summary>Tamaño de PNG, JPEG o GIF leyendo solo su cabecera.</summary>
    internal static (int W, int H, string Ext)? Size(byte[] d)
    {
        int B(int i) => d[i] << 8 | d[i + 1];
        if (d.Length > 24 && d[0] == 0x89 && d[1] == 'P') return (B(16) << 16 | B(18), B(20) << 16 | B(22), ".png");
        if (d.Length > 10 && d[0] == 'G' && d[1] == 'I') return (d[6] | d[7] << 8, d[8] | d[9] << 8, ".gif");
        if (d.Length > 4 && d[0] == 0xFF && d[1] == 0xD8) for (var i = 2; i + 9 < d.Length && d[i] == 0xFF; i += 2 + B(i + 2)) if (d[i + 1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return (B(i + 7), B(i + 5), ".jpg");
        return null;
    }

    public static string ToMarkdown(Stream input)
    {
        try
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            XElement? Load(string name) { if (zip.GetEntry(name) is not { } e) return null; if (e.Length > 200_000_000) throw new FormatException("El documento es demasiado grande"); using var s = e.Open(); using var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); return XElement.Load(r); }
            var body = Load("word/document.xml")?.Element(W + "body") ?? throw new FormatException("El archivo no es un documento de Word (.docx)");
            string V(XElement? e) => (string?)e?.Attribute(W + "val") ?? "";
            var names = Load("word/styles.xml")?.Elements(W + "style").Where(s => s.Attribute(W + "styleId") is not null).GroupBy(s => (string)s.Attribute(W + "styleId")!).ToDictionary(g => g.Key, g => V(g.First().Element(W + "name")).ToLowerInvariant()) ?? [];
            var links = Load("word/_rels/document.xml.rels")?.Elements().ToDictionary(e => (string)e.Attribute("Id")!, e => (string?)e.Attribute("Target") ?? "") ?? [];
            var num = Load("word/numbering.xml"); var counters = new Dictionary<(string, int), int>();
            bool Ordered(string id, int lvl) { var abs = V(num?.Elements(W + "num").FirstOrDefault(n => (string?)n.Attribute(W + "numId") == id)?.Element(W + "abstractNumId")); var fmt = V(num?.Elements(W + "abstractNum").FirstOrDefault(n => (string?)n.Attribute(W + "abstractNumId") == abs)?.Elements(W + "lvl").FirstOrDefault(l => (string?)l.Attribute(W + "ilvl") == lvl.ToString())?.Element(W + "numFmt")); return fmt is not ("" or "bullet" or "none"); }
            var o = new StringBuilder(); var inList = false;
            foreach (var e in body.Elements()) Block(e);
            return o.ToString().Trim() + "\n";

            void Block(XElement e)
            {
                if (e.Name == W + "sdt") { foreach (var x in e.Element(W + "sdtContent")?.Elements() ?? []) Block(x); return; }
                if (e.Name == W + "tbl") { if (inList) o.Append('\n'); inList = false; HtmlReader.Table(o, [.. e.Elements(W + "tr").Select(r => r.Elements(W + "tc").Select(c => string.Join(" ", c.Elements(W + "p").Select(Inline)).ReplaceLineEndings(" ").Trim()).ToList())]); o.Append('\n'); return; }
                if (e.Name != W + "p") return;
                var pr = e.Element(W + "pPr"); var style = names.GetValueOrDefault(V(pr?.Element(W + "pStyle")), ""); var text = Inline(e).Trim();
                var np = pr?.Element(W + "numPr");
                if (np is not null && V(np.Element(W + "numId")) is { Length: > 0 } id && id != "0" && !style.StartsWith("heading"))
                {
                    var l = int.TryParse(V(np.Element(W + "ilvl")), out var q) ? q : 0; var key = (id, l); var n = counters[key] = counters.GetValueOrDefault(key) + 1; foreach (var k in counters.Keys.Where(k => k.Item1 == id && k.Item2 > l).ToList()) counters.Remove(k);
                    o.Append(' ', l * 4).Append(Ordered(id, l) ? $"{n}. " : "- ").Append(text.Replace("☑ ", "[x] ").Replace("☐ ", "[ ] ")).Append('\n'); inList = true; return;
                }
                if (inList) { o.Append('\n'); inList = false; }
                if (style is "código" or "html preformatted" or "code") { o.Append("```\n").Append(string.Concat(e.Descendants().Select(x => x.Name == W + "t" ? x.Value : x.Name == W + "br" ? "\n" : x.Name == W + "tab" ? "\t" : ""))).Append("\n```\n\n"); return; }
                if (text.Length == 0) { if (pr?.Element(W + "pBdr") is not null) o.Append("---\n\n"); return; }
                if (style is "title") o.Append("# "); else if (style.StartsWith("heading ") && int.TryParse(style[8..], out var h)) { o.Append('#', Math.Clamp(h, 1, 6)).Append(' '); text = text.Replace("**", ""); } else if (style.Contains("quote")) text = "> " + text.Replace("\n", "\n> ");
                o.Append(text).Append("\n\n");
            }
            string Inline(XElement p)
            {
                var parts = new List<(string Text, string Mark, string? Url)>();
                foreach (var e in p.Elements()) Run(e, null);
                var s = new StringBuilder();
                for (var i = 0; i < parts.Count; i++) // une tramos seguidos con el mismo formato: Word los parte sin motivo
                {
                    var (t, m, u) = parts[i]; while (i + 1 < parts.Count && parts[i + 1].Mark == m && parts[i + 1].Url == u) t += parts[++i].Text;
                    var core = t.Trim(); if (core.Length == 0) { s.Append(t); continue; }
                    var a = t[..t.IndexOf(core[0])]; var z = t[(a.Length + core.Length)..]; core = m == "`" ? $"`{core}`" : m + MdModel.Escape(core).Replace("\n", "  \n") + new string([.. m.Reverse()]);
                    s.Append(a).Append(u is null ? core : $"[{core}]({u})").Append(z);
                }
                return s.ToString();
                void Run(XElement e, string? url)
                {
                    if (e.Name == W + "hyperlink") { var u = links.GetValueOrDefault((string?)e.Attribute(R + "id") ?? ""); foreach (var x in e.Elements()) Run(x, u ?? url); return; }
                    if (e.Name == W + "ins" || e.Name == W + "smartTag") { foreach (var x in e.Elements()) Run(x, url); return; }
                    if (e.Name != W + "r") return;
                    var rp = e.Element(W + "rPr"); bool On(string n) => rp?.Element(W + n) is { } x && V(x) is not ("0" or "false");
                    var mark = names.GetValueOrDefault(V(rp?.Element(W + "rStyle")), "").StartsWith("código") ? "`" : (On("b") ? "**" : "") + (On("i") ? "*" : "") + (On("strike") ? "~~" : "");
                    var t = string.Concat(e.Elements().Select(x => x.Name == W + "t" ? x.Value : x.Name == W + "br" || x.Name == W + "cr" ? "\n" : x.Name == W + "tab" ? "\t" : ""));
                    if (t.Length > 0) parts.Add((t, mark, url));
                }
            }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException) { throw new FormatException("El archivo no es un documento de Word (.docx) o está dañado"); }
    }
}
