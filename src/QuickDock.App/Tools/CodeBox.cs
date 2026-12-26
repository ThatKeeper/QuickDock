using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using QuickDock.App.Controls;
using QuickDock.App.Themes;

namespace QuickDock.App.Tools;

public enum CodeLang { Plain, Markdown, Json }

/// <summary>Editor de texto con números de línea, resaltado según el tema y búsqueda. Solo dibuja lo visible, así que aguanta documentos grandes.</summary>
public sealed partial class CodeBox : TextEditor
{
    private readonly Colorizer _color; private readonly Marks _marks; private FoldingManager? _folds;
    internal readonly Dictionary<string, Brush> Pens = [];

    public CodeBox(CodeLang lang, string name, bool numbers = true, bool readOnly = false)
    {
        AutomationProperties.SetName(this, name); AutomationProperties.SetName(TextArea, name);
        ShowLineNumbers = numbers; IsReadOnly = readOnly; FontSize = 13; BorderThickness = new(0); Padding = new(10, 8, 6, 8); HorizontalScrollBarVisibility = ScrollBarVisibility.Auto; VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        this.Res(BackgroundProperty, "Surface").Res(ForegroundProperty, "Text").Res(FontFamilyProperty, "Mono").Res(LineNumbersForegroundProperty, "Muted");
        Options.EnableHyperlinks = Options.EnableEmailHyperlinks = false; Options.IndentationSize = lang == CodeLang.Json ? 2 : 4; Options.ConvertTabsToSpaces = true; Options.HighlightCurrentLine = !readOnly; Options.AllowScrollBelowDocument = false;
        Resources[SystemColors.ControlBrushKey] = Brushes.Transparent; // la esquina entre las dos barras
        TextArea.SelectionCornerRadius = 2; TextArea.SelectionBorder = null; TextArea.SelectionForeground = null; TextArea.Options.EnableRectangularSelection = true;
        _color = new(this, lang); _marks = new(this); TextArea.TextView.LineTransformers.Add(_color); TextArea.TextView.BackgroundRenderers.Add(_marks);
        Restyle(); Loaded += (_, _) => { ThemeManager.Changed -= Restyle; ThemeManager.Changed += Restyle; Restyle(); }; Unloaded += (_, _) => ThemeManager.Changed -= Restyle;
        if (lang == CodeLang.Markdown) TextChanged += (_, _) => _color.Scan();
        PreviewMouseWheel += (_, e) => { if (Keyboard.Modifiers != ModifierKeys.Control) return; FontSize = Math.Clamp(FontSize + Math.Sign(e.Delta), 9, 32); e.Handled = true; };
    }

    private void Restyle()
    {
        foreach (var k in new[] { "Text", "Muted", "SynKey", "SynString", "SynNumber", "SynWord", "Surface", "Raised", "Found", "DiffAdd", "DiffAddMark", "DiffDel", "DiffDelMark", "DiffGap" }) Pens[k] = (Brush)Application.Current.Resources[k];
        var accent = ((SolidColorBrush)Application.Current.Resources["Accent"]).Color; Brush B(byte a) { var b = new SolidColorBrush(Color.FromArgb(a, accent.R, accent.G, accent.B)); b.Freeze(); return b; }
        TextArea.SelectionBrush = B(80); TextArea.Caret.CaretBrush = B(255); TextArea.TextView.CurrentLineBackground = B(14); TextArea.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0); TextArea.TextView.Redraw();
    }

    /// <summary>Sustituye todo el texto en un solo paso que se puede deshacer.</summary>
    public void Replace(string text) { if (Text == text) return; Document.Replace(0, Document.TextLength, text, OffsetChangeMappingType.RemoveAndInsert); }
    public void Go(int offset, int length = 0) { offset = Math.Clamp(offset, 0, Document.TextLength); Select(offset, Math.Min(length, Document.TextLength - offset)); var l = Document.GetLocation(offset); ScrollTo(l.Line, l.Column); TextArea.Caret.Offset = Math.Min(offset + length, Document.TextLength); Focus(); }
    public new void Focus() => TextArea.Focus();

    // ── Plegado ───────────────────────────────────────────────────────────
    public void SetFolds(IEnumerable<NewFolding> folds, int error = -1) { _folds ??= FoldingManager.Install(TextArea); foreach (var m in TextArea.LeftMargins.OfType<FoldingMargin>()) { m.FoldingMarkerBackgroundBrush = m.SelectedFoldingMarkerBackgroundBrush = Pens["Surface"]; m.FoldingMarkerBrush = Pens["Muted"]; m.SelectedFoldingMarkerBrush = Pens["SynKey"]; } _folds.UpdateFoldings(folds, error); }
    public void FoldAll(bool on) { if (_folds is null) return; var first = true; foreach (var f in _folds.AllFoldings) { f.IsFolded = on && !first; first = false; } }

    // ── Búsqueda ──────────────────────────────────────────────────────────
    internal List<(int Start, int Length)> Found = []; internal int FoundAt = -1;
    internal void Repaint() => TextArea.TextView.InvalidateLayer(KnownLayer.Selection);

    private sealed class Marks(CodeBox o) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;
        public void Draw(TextView v, DrawingContext dc)
        {
            if (o.Found.Count == 0 || !v.VisualLinesValid || v.VisualLines.Count == 0) return;
            int from = v.VisualLines[0].FirstDocumentLine.Offset, to = v.VisualLines[^1].LastDocumentLine.EndOffset;
            foreach (var (s, l) in o.Found.SkipWhile(f => f.Start + f.Length < from).TakeWhile(f => f.Start <= to)) if (s + l <= o.Document.TextLength) foreach (var r in BackgroundGeometryBuilder.GetRectsForSegment(v, new TextSegment { StartOffset = s, Length = l })) dc.DrawRoundedRectangle(o.Pens["Found"], null, r, 2, 2);
        }
    }

    private sealed partial class Colorizer(CodeBox o, CodeLang lang) : DocumentColorizingTransformer
    {
        private readonly HashSet<int> _code = [];
        /// <summary>Líneas dentro de bloques ```: ahí no se resalta Markdown.</summary>
        public void Scan()
        {
            var was = _code.ToHashSet(); _code.Clear(); string? fence = null;
            foreach (var l in o.Document.Lines)
            {
                if (l.Length < 3 && fence is null) continue;
                var t = o.Document.GetText(l.Offset, Math.Min(l.Length, 12)).TrimStart(); var mark = t.StartsWith("```") ? "```" : t.StartsWith("~~~") ? "~~~" : null;
                if (fence is null) { if (mark is not null) { fence = mark; _code.Add(l.LineNumber); } } else { _code.Add(l.LineNumber); if (mark == fence) fence = null; }
            }
            if (!was.SetEquals(_code)) o.TextArea.TextView.Redraw();
        }
        protected override void ColorizeLine(DocumentLine line)
        {
            if (lang == CodeLang.Plain || line.Length == 0 || line.Length > 20_000) return; // una línea enorme (JSON minificado) se deja sin color para no frenar el dibujo
            var t = o.Document.GetText(line); void Paint(int s, int n, string brush, bool bold = false, bool italic = false) { if (n > 0) ChangeLinePart(line.Offset + s, line.Offset + s + n, e => { e.TextRunProperties.SetForegroundBrush(o.Pens[brush]); if (bold || italic) { var f = e.TextRunProperties.Typeface; e.TextRunProperties.SetTypeface(new(f.FontFamily, italic ? FontStyles.Italic : f.Style, bold ? FontWeights.Bold : f.Weight, f.Stretch)); } }); }
            if (lang == CodeLang.Json)
            {
                foreach (Match m in JsonRx().Matches(t)) Paint(m.Index, m.Length, m.Groups["k"].Success ? "SynKey" : m.Groups["s"].Success ? "SynString" : m.Groups["n"].Success ? "SynNumber" : m.Groups["w"].Success ? "SynWord" : "Muted");
                return;
            }
            if (_code.Contains(line.LineNumber)) { Paint(0, t.Length, "SynString"); return; }
            if (HeadRx().Match(t) is { Success: true } h) { Paint(0, t.Length, "SynKey", bold: true); return; }
            if (RuleRx().IsMatch(t)) { Paint(0, t.Length, "Muted"); return; }
            if (LeadRx().Match(t) is { Success: true } b) Paint(b.Index, b.Length, "SynKey", bold: true);
            foreach (Match m in InlineRx().Matches(t))
                if (m.Groups["c"].Success) Paint(m.Index, m.Length, "SynString"); else if (m.Groups["b"].Success) Paint(m.Index, m.Length, "Text", bold: true); else if (m.Groups["i"].Success) Paint(m.Index, m.Length, "Text", italic: true);
                else if (m.Groups["x"].Success) Paint(m.Index, m.Length, "Muted"); else Paint(m.Index, m.Length, "SynWord");
        }
        [GeneratedRegex("""(?<k>"(?:\\.|[^"\\])*"(?=\s*:))|(?<s>"(?:\\.|[^"\\])*"?)|(?<n>-?\b\d[\d.eE+-]*)|(?<w>\b(?:true|false|null)\b)|[{}\[\],:]""")] private static partial Regex JsonRx();
        [GeneratedRegex(@"^ {0,3}#{1,6}\s")] private static partial Regex HeadRx();
        [GeneratedRegex(@"^ {0,3}([-*_])( *\1){2,} *$")] private static partial Regex RuleRx();
        [GeneratedRegex(@"^\s*(>\s*)*([-*+]|\d+[.)])(\s+\[[ xX]\])?(?=\s)|^\s*(>\s*)+")] private static partial Regex LeadRx();
        [GeneratedRegex(@"(?<c>`+[^`]+`+)|(?<b>\*\*[^*]+\*\*|__[^_]+__)|(?<i>(?<![\w*])\*[^*\s][^*]*\*|(?<![\w_])_[^_\s][^_]*_(?!\w))|(?<x>~~[^~]+~~)|(?<l>!?\[[^\]]*\]\([^)\s]*[^)]*\)|https?://\S+)")] private static partial Regex InlineRx();
    }
}

/// <summary>Barra de búsqueda sobre un editor. Enter avanza, Mayús+Enter retrocede, Esc cierra.</summary>
public sealed class FindBar : Border
{
    private readonly TextBox _q = new() { Width = 220, Tag = "Buscar en el documento" }, _r = new() { Width = 170, Tag = "Reemplazar por" }; private readonly TextBlock _n = Ui.Text("", "Muted"); private CodeBox _box; private readonly UIElement[] _edit;
    public FindBar(CodeBox box, bool replace = false)
    {
        _box = box; Visibility = Visibility.Collapsed; HorizontalAlignment = HorizontalAlignment.Right; VerticalAlignment = VerticalAlignment.Top; Padding = new(8); Margin = new(0, 8, 20, 0); BorderThickness = new(1); this.Res(BackgroundProperty, "Bg").Res(BorderBrushProperty, "Line").Res(CornerRadiusProperty, "RadiusSmall"); Panel.SetZIndex(this, 5);
        AutomationProperties.SetName(_q, "Buscar en el documento"); AutomationProperties.SetName(_r, "Reemplazar por"); _n.Width = 74; _n.TextAlignment = TextAlignment.Center;
        var one = Ui.Button("Reemplazar", ReplaceOne); var all = Ui.Button("Todo", ReplaceAll); _edit = [_r, one, all]; foreach (var e in _edit) e.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
        Child = Ui.Row(_q, _n, Ui.Button("\uE70E", () => Step(-1), "IconButton", "Anterior"), Ui.Button("\uE70D", () => Step(1), "IconButton", "Siguiente"), _r, one, all, Ui.Button("\uE711", Close, "IconButton", "Cerrar"));
        _q.TextChanged += (_, _) => { Search(); if (_box.Found.Count > 0) { _box.FoundAt = _box.Found.FindIndex(f => f.Start >= _box.SelectionStart); if (_box.FoundAt < 0) _box.FoundAt = 0; Show(); } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } else if (e.Key == Key.Enter && _q.IsKeyboardFocused) { e.Handled = true; Step(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); } };
        box.TextChanged += (_, _) => { if (IsVisible) Search(); };
    }
    public void Open() { Visibility = Visibility.Visible; Motion.In(this, y: -10, ms: 220); if (_box.SelectionLength is > 0 and < 100 && !_box.SelectedText.Contains('\n')) _q.Text = _box.SelectedText; Search(); _q.Focus(); _q.SelectAll(); }
    public void Close() { Visibility = Visibility.Collapsed; _box.Found = []; _box.Repaint(); _box.Focus(); }
    private void Search()
    {
        var q = _q.Text; var f = new List<(int, int)>(); var t = _box.Text;
        if (q.Length > 0) for (var i = 0; (i = t.IndexOf(q, i, StringComparison.OrdinalIgnoreCase)) >= 0 && f.Count < 20_000; i += q.Length) f.Add((i, q.Length));
        _box.Found = f; _box.FoundAt = Math.Min(_box.FoundAt, f.Count - 1); _box.Repaint(); Count();
    }
    private void Count() => _n.Text = _q.Text.Length == 0 ? "" : _box.Found.Count == 0 ? "Sin resultados" : $"{Math.Max(0, _box.FoundAt) + 1} de {_box.Found.Count}";
    private void Step(int d) { if (_box.Found.Count == 0) return; _box.FoundAt = (_box.FoundAt + d + _box.Found.Count) % _box.Found.Count; Show(); }
    private void Show() { var (s, l) = _box.Found[_box.FoundAt]; _box.Select(s, l); var p = _box.Document.GetLocation(s); _box.ScrollTo(p.Line, p.Column); Count(); }
    private void ReplaceOne() { if (_box.Found.Count == 0) return; var (s, l) = _box.Found[Math.Max(0, _box.FoundAt)]; _box.Document.Replace(s, l, _r.Text); if (_box.Found.Count > 0) { _box.FoundAt = _box.Found.FindIndex(f => f.Start >= s + _r.Text.Length) is >= 0 and var i ? i : 0; Show(); } }
    private void ReplaceAll() { var f = _box.Found; if (f.Count == 0) return; using (_box.Document.RunUpdate()) for (var i = f.Count - 1; i >= 0; i--) _box.Document.Replace(f[i].Start, f[i].Length, _r.Text); Services.Hub.Current.Toast($"{f.Count} reemplazos. Ctrl+Z los deshace"); }
}
