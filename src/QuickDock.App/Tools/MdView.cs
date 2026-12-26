using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using QuickDock.App.Controls;
using QuickDock.App.Services;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

/// <summary>Vista previa de Markdown. Al escribir solo se rehacen los bloques que cambian.</summary>
public sealed class MdView : RichTextBox
{
    private readonly List<(string Key, MdBlock Block, Block View)> _now = [];
    private string? _dir;
    public MdView()
    {
        IsReadOnly = true; IsDocumentEnabled = true; IsUndoEnabled = false; BorderThickness = new(0); Padding = new(18, 14, 18, 24); VerticalScrollBarVisibility = ScrollBarVisibility.Auto; FocusVisualStyle = null; Background = Brushes.Transparent; AutomationProperties.SetName(this, "Vista previa");
        this.Res(ForegroundProperty, "Text").Res(SelectionBrushProperty, "Accent"); Document = new() { FontSize = 14, LineHeight = 22 }; Document.SetResourceReference(FlowDocument.FontFamilyProperty, "Ui"); Document.Blocks.Clear();
        Document.SetResourceReference(TextElement.ForegroundProperty, "Text");
    }

    public void Show(IReadOnlyList<MdBlock> blocks, string? baseDir)
    {
        if (baseDir != _dir) { _dir = baseDir; _now.Clear(); Document.Blocks.Clear(); }
        var next = blocks.Select(b => (Key: Key(b), Block: b)).ToList(); int a = 0, z = 0;
        while (a < _now.Count && a < next.Count && _now[a].Key == next[a].Key) a++;
        while (z < _now.Count - a && z < next.Count - a && _now[^(z + 1)].Key == next[^(z + 1)].Key) z++;
        foreach (var x in _now.GetRange(a, _now.Count - a - z)) Document.Blocks.Remove(x.View);
        var fresh = next.GetRange(a, next.Count - a - z).ConvertAll(x => (x.Key, x.Block, View: Render(x.Block))); var tail = _now.GetRange(_now.Count - z, z); var after = a > 0 ? _now[a - 1].View : null;
        foreach (var f in fresh) { if (after is not null) Document.Blocks.InsertAfter(after, f.View); else if (Document.Blocks.FirstBlock is { } first) Document.Blocks.InsertBefore(first, f.View); else Document.Blocks.Add(f.View); after = f.View; }
        _now.RemoveRange(a, _now.Count - a); _now.AddRange(fresh); for (var i = 0; i < z; i++) _now.Add((tail[i].Key, next[next.Count - z + i].Block, tail[i].View)); // la línea de origen sí puede haber cambiado
    }
    private static string Key(MdBlock b) => $"{b.Kind}|{b.Level}|{b.Quote}|{b.Number}|{b.Checked}|{b.Language}|{b.Text}|{string.Join('\u0001', b.Runs)}|{string.Join('\u0002', b.Rows.Select(r => string.Join('\u0003', r.Select(c => string.Join('\u0001', c)))))}|{string.Join(',', b.Align)}";

    /// <summary>Lleva la vista al bloque que contiene esa línea del texto.</summary>
    public void ScrollToLine(double line)
    {
        var i = _now.FindLastIndex(x => x.Block.Line <= line); if (i < 0) { ScrollToHome(); return; }
        double Top(int n) => _now[n].View.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top + VerticalOffset;
        var top = Top(i); if (double.IsNaN(top) || double.IsInfinity(top)) return;
        if (i + 1 < _now.Count && _now[i + 1].Block.Line > _now[i].Block.Line) top += (Top(i + 1) - top) * Math.Clamp((line - _now[i].Block.Line) / (_now[i + 1].Block.Line - _now[i].Block.Line), 0, 1);
        ScrollToVerticalOffset(Math.Max(0, top - 14));
    }

    private Block Render(MdBlock b)
    {
        Block v;
        switch (b.Kind)
        {
            case MdKind.Rule: v = new BlockUIContainer(new Border { Height = 1, Margin = new(0, 10, 0, 10) }.Res(Border.BackgroundProperty, "Line")); break;
            case MdKind.Code: { var p = new Paragraph(new Run(b.Text)) { FontSize = 12.5, LineHeight = 19, Padding = new(12, 9, 12, 9), Margin = new(0, 6, 0, 12), TextAlignment = TextAlignment.Left }; p.SetResourceReference(TextElement.FontFamilyProperty, "Mono"); p.SetResourceReference(Block.BackgroundProperty, "Surface"); v = p; break; }
            case MdKind.Table:
                {
                    var t = new Table { CellSpacing = 0, Margin = new(0, 6, 0, 12) }; var g = new TableRowGroup(); t.RowGroups.Add(g); var cols = b.Rows.Count == 0 ? 0 : b.Rows.Max(r => r.Count);
                    foreach (var (r, y) in b.Rows.Select((r, y) => (r, y)))
                    {
                        var row = new TableRow(); g.Rows.Add(row);
                        for (var x = 0; x < cols; x++)
                        {
                            var p = new Paragraph { Margin = new(0), TextAlignment = b.Align.ElementAtOrDefault(x) switch { 1 => TextAlignment.Center, 2 => TextAlignment.Right, _ => TextAlignment.Left } }; if (y == 0) p.FontWeight = FontWeights.SemiBold; Fill(p.Inlines, x < r.Count ? r[x] : []);
                            var c = new TableCell(p) { Padding = new(8, 5, 8, 5), BorderThickness = new(0, 0, 0, y == 0 ? 2 : 1) }; c.SetResourceReference(TableCell.BorderBrushProperty, "Line"); row.Cells.Add(c);
                        }
                    }
                    v = t; break;
                }
            default:
                {
                    var p = new Paragraph { Margin = new(0, 0, 0, 10), TextAlignment = TextAlignment.Left };
                    if (b.Kind == MdKind.Heading) { p.FontSize = b.Level switch { 1 => 26, 2 => 21, 3 => 17, 4 => 15, _ => 14 }; p.LineHeight = p.FontSize * 1.35; p.FontWeight = FontWeights.SemiBold; p.Margin = new(0, b.Level < 3 ? 14 : 10, 0, 8); if (b.Level < 3) p.SetResourceReference(TextElement.FontFamilyProperty, "Display"); }
                    if (b.Kind == MdKind.Item)
                    {
                        p.Margin = new(b.Level * 24, 0, 0, 4); p.TextIndent = -20; var mark = new Run(b.Checked is { } ok ? ok ? "\uE73A" : "\uE739" : b.Number > 0 ? b.Number + "." : "•"); mark.SetResourceReference(TextElement.ForegroundProperty, "Accent"); if (b.Checked is not null) { mark.SetResourceReference(TextElement.FontFamilyProperty, "Icons"); mark.FontSize = 13; }
                        p.Inlines.Add(mark); p.Inlines.Add(new Run("\u2002"));
                    }
                    else if (b.Level > 0 && b.Kind == MdKind.Paragraph) p.Margin = new(b.Level * 24, 0, 0, 8);
                    Fill(p.Inlines, b.Runs); v = p; break;
                }
        }
        if (b.Quote > 0) { var m = v.Margin; v.Margin = new(m.Left + (b.Quote - 1) * 16, 0, m.Right, m.Bottom * 0.6); v.BorderThickness = new(3, 0, 0, 0); v.Padding = new(12, 2, 0, 2); v.SetResourceReference(Block.BorderBrushProperty, "Accent"); v.SetResourceReference(TextElement.ForegroundProperty, "Muted"); }
        return v;
    }

    private void Fill(InlineCollection to, IEnumerable<MdRun> runs)
    {
        foreach (var r in runs)
        {
            if (r.Image is { } src)
            {
                if (MdModel.LocalImage(src, _dir) is { } file) try { to.Add(new InlineUIContainer(new Image { Source = ClipVm.Load(File.ReadAllBytes(file), 900), StretchDirection = StretchDirection.DownOnly, MaxHeight = 420, ToolTip = r.Text, HorizontalAlignment = HorizontalAlignment.Left })); continue; } catch (Exception e) when (ToolPage.Expected(e) || e is FileFormatException or ArgumentException) { }
                var no = new Run($"[imagen: {(r.Text.Length > 0 ? r.Text : src)}{(src.Contains("://") ? ", en Internet" : ", no encontrada")}]"); no.SetResourceReference(TextElement.ForegroundProperty, "Muted"); to.Add(no); continue;
            }
            var parts = r.Text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0) to.Add(new LineBreak()); if (parts[i].Length == 0) continue;
                var run = new Run(parts[i]); if (r.Bold) run.FontWeight = FontWeights.SemiBold; if (r.Italic) run.FontStyle = FontStyles.Italic; if (r.Strike) run.TextDecorations = TextDecorations.Strikethrough;
                if (r.Code) { run.SetResourceReference(TextElement.FontFamilyProperty, "Mono"); run.FontSize = 12.5; run.SetResourceReference(TextElement.BackgroundProperty, "Raised"); }
                if (r.Link is null) { to.Add(run); continue; }
                var h = new Hyperlink(run) { ToolTip = r.Link + "\nClic para abrir" }; h.SetResourceReference(TextElement.ForegroundProperty, "Accent"); var url = r.Link; h.Cursor = System.Windows.Input.Cursors.Hand;
                h.Click += (_, _) => { if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto") Safe.Open(Hub.Current, u!.AbsoluteUri); else Hub.Current.Toast("Solo se abren enlaces web y de correo"); }; to.Add(h);
            }
        }
    }
}
