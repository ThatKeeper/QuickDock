using System.Text;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Cm = MigraDoc.DocumentObjectModel.Unit;

namespace QuickDock.Core.Tools;

public static class PdfFile
{
    static PdfFile() => PdfSharp.Fonts.GlobalFontSettings.FontResolver = new WindowsFonts();

    /// <summary>Lee las fuentes de Windows; si falta alguna, usa Arial.</summary>
    private sealed class WindowsFonts : PdfSharp.Fonts.IFontResolver
    {
        private static readonly string Dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        public PdfSharp.Fonts.FontResolverInfo? ResolveTypeface(string family, bool bold, bool italic)
        {
            var n = (bold ? 1 : 0) + (italic ? 2 : 0);
            var f = family switch { "Consolas" => new[] { "consola", "consolab", "consolai", "consolaz" }[n], "Segoe UI Symbol" => "seguisym", _ => new[] { "segoeui", "segoeuib", "segoeuii", "segoeuiz" }[n] };
            return new(File.Exists(Path.Combine(Dir, f + ".ttf")) ? f : new[] { "arial", "arialbd", "ariali", "arialbi" }[n]);
        }
        public byte[]? GetFont(string face) => File.ReadAllBytes(Path.Combine(Dir, face + ".ttf"));
    }

    /// <summary>PDF con texto real: se puede seleccionar, buscar y enlazar.</summary>
    public static void Write(Stream output, IReadOnlyList<MdBlock> blocks, string title, string? baseDir = null, CancellationToken ct = default)
    {
        var doc = new Document(); doc.Info.Title = title;
        Color ink = new(27, 24, 56), soft = new(92, 86, 127), line = new(216, 209, 238), fill = new(244, 241, 252), link = new(109, 53, 232);
        var normal = doc.Styles[StyleNames.Normal]!; normal.Font.Name = "Segoe UI"; normal.Font.Size = 10.5; normal.Font.Color = ink; normal.ParagraphFormat.SpaceAfter = 7; normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple; normal.ParagraphFormat.LineSpacing = 1.2;
        double[] sizes = [21, 16.5, 13.5, 12, 11, 10.5];
        for (var i = 0; i < 6; i++) { var h = doc.Styles["Heading" + (i + 1)]!; h.Font.Size = sizes[i]; h.Font.Bold = true; h.ParagraphFormat.SpaceBefore = i == 0 ? 4 : 15 - i; h.ParagraphFormat.SpaceAfter = 6; h.ParagraphFormat.KeepWithNext = true; h.ParagraphFormat.LineSpacing = 1.05; }
        var s = doc.AddSection(); s.PageSetup.PageFormat = PageFormat.A4; s.PageSetup.TopMargin = s.PageSetup.BottomMargin = Cm.FromCentimeter(2.2); s.PageSetup.LeftMargin = s.PageSetup.RightMargin = Cm.FromCentimeter(2.3);
        var foot = s.Footers.Primary.AddParagraph(); foot.Format.Alignment = ParagraphAlignment.Center; foot.Format.Font.Size = 8.5; foot.Format.Font.Color = soft; foot.AddPageField();
        const double width = 21 - 4.6;

        void Runs(Paragraph p, IEnumerable<MdRun> runs, bool bold = false)
        {
            foreach (var r in runs)
            {
                if (r.Image is { } url)
                {
                    if (MdModel.LocalImage(url, baseDir) is { } f && DocxFile.Size(File.ReadAllBytes(f)) is { } z) { var g = p.AddImage(f); g.LockAspectRatio = true; g.Width = Cm.FromCentimeter(Math.Min(width - 0.5, z.W / 96.0 * 2.54)); }
                    else { var t = p.AddFormattedText($"[{(r.Text.Length > 0 ? r.Text : "imagen")}: {url}]", TextFormat.Italic); t.Color = soft; }
                    continue;
                }
                var web = r.Link is { } l && Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" ? p.AddHyperlink(r.Link!, HyperlinkType.Web) : null;
                foreach (var (part, n) in r.Text.Split('\n').Select((x, n) => (x, n)))
                {
                    if (n > 0) p.AddLineBreak();
                    var t = web?.AddFormattedText() ?? p.AddFormattedText();
                    foreach (var (tab, k) in part.Split('\t').Select((x, k) => (x, k))) { if (k > 0) t.AddSpace(4); Spaced(t, Emoji(tab)); }
                    t.Bold = r.Bold || bold; t.Italic = r.Italic; if (r.Code) { t.Font.Name = "Consolas"; t.Font.Size = 9.8; } if (web is not null) t.Color = link; if (r.Strike) t.Color = soft;
                }
            }
        }
        foreach (var b in blocks)
        {
            ct.ThrowIfCancellationRequested();
            void Quote(ParagraphFormat f, double extra = 0) { f.LeftIndent = Cm.FromCentimeter(b.Quote * 0.6 + extra); if (b.Quote > 0) { f.Borders.Left.Width = 2; f.Borders.Left.Color = line; f.Borders.DistanceFromLeft = 8; f.Font.Color = soft; } }
            switch (b.Kind)
            {
                case MdKind.Heading: { var p = s.AddParagraph(); p.Style = "Heading" + b.Level; Runs(p, b.Runs, true); break; }
                case MdKind.Paragraph: { var p = s.AddParagraph(); Quote(p.Format, b.Level * 0.75); Runs(p, b.Runs); break; }
                case MdKind.Rule: { var p = s.AddParagraph(); p.Format.Borders.Bottom.Width = 0.75; p.Format.Borders.Bottom.Color = line; p.Format.SpaceAfter = 12; p.Format.LineSpacing = 0.4; break; }
                case MdKind.Item:
                    { var p = s.AddParagraph(); Quote(p.Format, b.Level * 0.75); p.Format.FirstLineIndent = Cm.FromCentimeter(-0.6); p.Format.SpaceAfter = 3; p.Format.TabStops.AddTabStop(p.Format.LeftIndent); if (b.Checked is { } c) { var m = p.AddFormattedText(c ? "\u2611" : "\u2610"); m.Font.Name = "Segoe UI Symbol"; } else p.AddText(b.Number > 0 ? b.Number + "." : b.Level % 2 == 1 ? "•" : "◦"); p.AddTab(); Runs(p, b.Runs); break; }
                case MdKind.Code:
                    {
                        // Una celda con fondo no se parte entre páginas; un párrafo por línea, sí
                        var lines = b.Text.Split('\n');
                        for (var i = 0; i < lines.Length; i++)
                        {
                            var p = s.AddParagraph(); var f = p.Format; f.LeftIndent = Cm.FromCentimeter(0.25 + b.Level * 0.75); f.Shading.Color = fill; f.Font.Name = "Consolas"; f.Font.Size = 9; f.SpaceAfter = i == lines.Length - 1 ? 9 : 0; f.LineSpacing = 1.15;
                            var t = p.AddFormattedText(); if (lines[i].Length == 0) t.AddSpace(1); else Spaced(t, Emoji(lines[i].Replace("\t", "    ")));
                        }
                        break;
                    }
                case MdKind.Table:
                    {
                        var n = b.Rows.Max(r => r.Count); var t = s.AddTable(); t.Borders.Width = 0.5; t.Borders.Color = line; t.TopPadding = t.BottomPadding = 3;
                        for (var i = 0; i < n; i++) t.AddColumn(Cm.FromCentimeter(width / n)).Format.Alignment = i < b.Align.Count ? b.Align[i] switch { 1 => ParagraphAlignment.Center, 2 => ParagraphAlignment.Right, _ => ParagraphAlignment.Left } : ParagraphAlignment.Left;
                        for (var i = 0; i < b.Rows.Count; i++) { var r = t.AddRow(); r.VerticalAlignment = VerticalAlignment.Center; if (i == 0) { r.HeadingFormat = b.Rows.Count > 1; r.Shading.Color = fill; } for (var k = 0; k < b.Rows[i].Count; k++) { var p = r.Cells[k].AddParagraph(); p.Format.SpaceAfter = 0; Runs(p, b.Rows[i][k], i == 0); } }
                        s.AddParagraph().Format.SpaceAfter = 2; break;
                    }
            }
        }
        if (blocks.Count == 0) s.AddParagraph();
        try { var r = new PdfDocumentRenderer { Document = doc }; r.RenderDocument(); ct.ThrowIfCancellationRequested(); r.PdfDocument.Save(output, false); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException) { throw new FormatException("No se pudo componer el PDF: " + e.Message, e); }
        // MigraDoc junta los espacios seguidos; en código importan
        static void Spaced(FormattedText t, string x) { for (var i = 0; i < x.Length;) { var j = i; while (j < x.Length && x[j] == ' ') j++; if (j - i > 1 || j > i && i == 0) t.AddSpace(j - i); else if (j > i) t.AddText(" "); i = j; while (j < x.Length && x[j] != ' ') j++; if (j > i) t.AddText(x[i..j]); i = j; } }
        // Los pares sustitutos (casi todos los emoji) no están en la fuente del documento
        static string Emoji(string x) { if (!x.Any(char.IsSurrogate)) return x; var o = new StringBuilder(); foreach (var r in x.EnumerateRunes()) if (r.IsBmp) o.Append(r.ToString()); return o.ToString(); }
    }

    /// <summary>Extrae el texto. Un PDF escaneado no tiene texto que extraer y se dice.</summary>
    public static string ToText(string path, CancellationToken ct = default)
    {
        try
        {
            using var d = UglyToad.PdfPig.PdfDocument.Open(path); var pages = new List<string>();
            foreach (var p in d.GetPages()) { ct.ThrowIfCancellationRequested(); pages.Add(ContentOrderTextExtractor.GetText(p, true).ReplaceLineEndings("\n").Trim()); }
            var s = string.Join("\n\n", pages.Where(p => p.Length > 0));
            return s.Length > 0 ? s + "\n" : throw new FormatException("El PDF no contiene texto: parece escaneado y haría falta reconocimiento óptico, que QuickDock no incluye");
        }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException) { throw new FormatException("El PDF está protegido con contraseña"); }
        catch (Exception e) when (e is not (FormatException or OperationCanceledException or IOException or UnauthorizedAccessException)) { throw new FormatException("El archivo no es un PDF válido o está dañado"); }
    }
}
