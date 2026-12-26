using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using QuickDock.App.Controls;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

public sealed class ComparePrefs { public bool Space { get; set; } public bool Case { get; set; } public bool Blank { get; set; } public int Unit { get; set; } public bool Live { get; set; } = true; }

/// <summary>Dos textos editables con las líneas alineadas: donde un lado no tiene la línea, se deja el hueco.</summary>
public sealed class ComparePage : ToolPage
{
    private sealed class Side
    {
        public required CodeBox Box; public string Name = ""; public TextBlock Title = null!; public Dictionary<int, int> Row = []; public Dictionary<int, int> Gap = []; public bool IsLeft;
    }
    private readonly Side _a, _b; private readonly ComparePrefs _p = Hub.State.Get<ComparePrefs>("compare"); private DiffResult? _d; private int _at = -1; private bool _busy; private CancellationTokenSource _cts = new(); private readonly Action _soon;
    private readonly TextBlock _sum = Ui.Text(""), _pos = Ui.Text("", "Muted"); private readonly Button _now; private readonly Map _map; private readonly StackPanel _nav;

    public ComparePage() : base("compare")
    {
        _a = Make("Texto A", true); _b = Make("Texto B", false); _soon = Later(220, () => { if (_p.Live) _ = RunAsync(); });
        _now = Ui.Button("Comparar", () => _ = RunAsync(), "Primary", "F5"); _now.Visibility = _p.Live ? Visibility.Collapsed : Visibility.Visible;
        var head = Head(_now, Ui.Button("Intercambiar", () => { var (x, y) = (_a.Box.Text, _b.Box.Text); (_a.Name, _b.Name) = (_b.Name, _a.Name); _a.Box.Replace(y); _b.Box.Replace(x); Titles(); }), Ui.Menu("Copiar", CopyItems), Ui.Menu("Exportar", ExportItems));
        void Set() { Hub.State.Set("compare", _p); _ = RunAsync(); }
        var opts = new WrapPanel { Margin = new(0, 0, 0, 8) }.Dock(Dock.Top); void O(UIElement e, double right = 20) { ((FrameworkElement)e).Margin = new(0, 3, right, 3); opts.Children.Add(e); }
        O(Ui.Chips(["Por palabras", "Por caracteres"], _p.Unit, v => { _p.Unit = v; Set(); }), 14); O(Ui.Check("Ignorar espacios", _p.Space, v => { _p.Space = v; Set(); })); O(Ui.Check("Ignorar mayúsculas", _p.Case, v => { _p.Case = v; Set(); })); O(Ui.Check("Ignorar líneas vacías", _p.Blank, v => { _p.Blank = v; Set(); })); O(Ui.Check("Comparar al escribir", _p.Live, v => { _p.Live = v; _now.Visibility = v ? Visibility.Collapsed : Visibility.Visible; Set(); }));
        _nav = Ui.Row(_pos, Ui.Button("\uE70E", () => Step(-1), "IconButton", "Diferencia anterior (Mayús+F8)"), Ui.Button("\uE70D", () => Step(1), "IconButton", "Diferencia siguiente (F8)"), Ui.Button("Copiar esta", () => { if (_d is { } d && _at >= 0) Hub.Publish(TextDiff.Patch(d, _at), "Diferencia copiada"); })); _nav.Dock(Dock.Right);
        _sum.VerticalAlignment = VerticalAlignment.Center; var foot = new DockPanel { Margin = new(0, 8, 0, 0), Children = { _nav, _sum } }.Dock(Dock.Bottom);
        _map = new(this) { Width = 14, Margin = new(5, 0, 5, 0) };
        var g = new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto }, new() }, RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { Bar(_a).At(0), Bar(_b).At(2), Pane(_a).At(0, 1), _map.At(1, 1), Pane(_b).At(2, 1) } };
        Content = new DockPanel { Children = { head, opts, foot, g } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F8) { e.Handled = true; Step(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); } else if (e.Key == Key.F5) { e.Handled = true; _ = RunAsync(); } };
        Show(null);
    }
    public override void Enter(string? sub)
    {
        if (sub != "clips") return;
        var c = Hub.Clips.List(new() { Limit = 12, PinnedFirst = false }).Where(c => !c.Sensitive && c.Kind is not (ClipKind.Image or ClipKind.Files)).Take(2).ToList(); if (c.Count < 2) { Hub.Toast("Hacen falta dos textos en el historial de QuickDock"); return; }
        (_a.Name, _b.Name) = ("Copiado antes", "Último copiado"); _a.Box.Replace(c[1].Text); _b.Box.Replace(c[0].Text); Titles();
    }

    private Side Make(string name, bool left)
    {
        var box = new CodeBox(CodeLang.Plain, name); var s = new Side { Box = box, IsLeft = left }; box.TextChanged += (_, _) => _soon?.Invoke(); var tv = box.TextArea.TextView;
        tv.ElementGenerators.Add(new Filler(s)); tv.BackgroundRenderers.Add(new Rows(this, s)); tv.LineTransformers.Add(new Spans(this, s)); tv.ScrollOffsetChanged += (_, _) => Follow(s); return s;
    }
    private static Border Pane(Side s) { var find = new FindBar(s.Box); var g = new Grid { Children = { s.Box, find } }; g.PreviewKeyDown += (_, e) => { if (Ctrl(e, Key.F)) { e.Handled = true; find.Open(); } }; var c = Ui.Card(g, 0); c.ClipToBounds = true; return c; }
    private DockPanel Bar(Side s)
    {
        s.Title = Ui.Text("", "Muted"); s.Title.VerticalAlignment = VerticalAlignment.Center; s.Title.TextTrimming = TextTrimming.CharacterEllipsis; s.Title.TextWrapping = TextWrapping.NoWrap; Dispatcher.BeginInvoke(Titles);
        var r = Ui.Row(Ui.Button("Pegar", () => { if (Hub.Clipboard.GetText() is { } t) { s.Name = ""; s.Box.Replace(t); Titles(); } else Hub.Toast("El portapapeles no tiene texto"); }, "Quiet"), Ui.Button("Abrir", () => { if (PickFile("Texto|*.*") is { } f) Load(s, f); }, "Quiet"), Ui.Button("Vaciar", () => { s.Name = ""; s.Box.Replace(""); Titles(); }, "Quiet")).Dock(Dock.Right);
        var d = new DockPanel { Margin = new(4, 0, 0, 4), Children = { r, s.Title } }; OnFiles(s.Box, f => { Load(s, f[0]); if (f.Length > 1) Load(s == _a ? _b : _a, f[1]); }); return d;
    }
    private void Titles() { _a.Title.Text = _a.Name.Length > 0 ? _a.Name : "Texto A"; _b.Title.Text = _b.Name.Length > 0 ? _b.Name : "Texto B"; }
    private void Load(Side s, string f) => Try(() => { if (new FileInfo(f).Length > 30_000_000) throw new FormatException("El archivo pasa de 30 MB"); var t = Path.GetExtension(f).ToLowerInvariant() switch { ".docx" => Docx(f), ".pdf" => PdfFile.ToText(f), _ => FileConvert.ReadText(f) }; if (t.Contains('\0')) throw new FormatException("Ese archivo no es de texto"); s.Name = Path.GetFileName(f); s.Box.Replace(t); Titles(); });
    private static string Docx(string f) { using var s = File.OpenRead(f); return MdModel.ToText(MdModel.Parse(DocxFile.ToMarkdown(s))); }

    private async Task RunAsync()
    {
        _cts.Cancel(); var c = _cts = new(); var (x, y) = (_a.Box.Text, _b.Box.Text); var o = new DiffOptions(_p.Space, _p.Case, _p.Blank, (DiffUnit)_p.Unit); if (x.Length + y.Length > 2_000_000) _sum.Text = "Comparando…";
        try { var d = await Task.Run(() => TextDiff.Compare(x, y, o, c.Token), c.Token); if (!c.IsCancellationRequested) Show(x.Length + y.Length == 0 ? null : d); } catch (OperationCanceledException) { }
    }
    private void Show(DiffResult? d)
    {
        _d = d; foreach (var s in new[] { _a, _b })
        {
            s.Row = []; s.Gap = []; var gap = 0; if (d is not null) for (var i = 0; i < d.Rows.Count; i++) { var n = s.IsLeft ? d.Rows[i].LeftNo : d.Rows[i].RightNo; if (n == 0) { gap++; continue; } s.Row[n] = i; if (gap > 0) s.Gap[n] = gap; gap = 0; }
            s.Box.TextArea.TextView.Redraw();
        }
        _at = Math.Min(_at, (d?.Changes.Count ?? 0) - 1); _map.InvalidateVisual(); _nav.Visibility = d is { Changes.Count: > 0 } ? Visibility.Visible : Visibility.Hidden; Position();
        _sum.Inlines.Clear(); if (d is null) { _sum.Text = "Escribe, pega o suelta un archivo en cada lado."; return; }
        void P(string t, string? brush) { var r = new System.Windows.Documents.Run(t); if (brush is not null) r.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, brush); _sum.Inlines.Add(r); }
        if (d.Changes.Count == 0) P(_p.Space || _p.Case || _p.Blank ? "Iguales con estas opciones." : "Los dos textos son idénticos.", "Good"); else { P($"+{d.Added} añadidas", "Good"); P("   ", null); P($"−{d.Removed} eliminadas", "Danger"); P($"   ~{d.Modified} modificadas   ", null); P($"{Math.Min(d.Similarity, 0.999):P1} de similitud", "Muted"); }
    }
    private void Position() => _pos.Text = _d is not { Changes.Count: > 0 } d ? "" : _at < 0 ? d.Changes.Count == 1 ? "1 diferencia" : $"{d.Changes.Count} diferencias" : $"{_at + 1} de {d.Changes.Count}";
    private void Step(int by) { if (_d is not { Changes.Count: > 0 } d) return; _at = _at < 0 ? by > 0 ? 0 : d.Changes.Count - 1 : (_at + by + d.Changes.Count) % d.Changes.Count; Position(); GoTo(d.Changes[_at].Row); _a.Box.TextArea.TextView.InvalidateLayer(KnownLayer.Background); _b.Box.TextArea.TextView.InvalidateLayer(KnownLayer.Background); }

    // ── Alineación y desplazamiento ───────────────────────────────────────
    private void GoTo(int row) { var tv = _a.Box.TextArea.TextView; SetTop(_a, Math.Max(0, row - tv.ActualHeight / tv.DefaultLineHeight / 3)); SetTop(_b, Math.Max(0, row - tv.ActualHeight / tv.DefaultLineHeight / 3)); }
    private static double Top(Side s)
    {
        var tv = s.Box.TextArea.TextView; var y = tv.ScrollOffset.Y; if (tv.GetDocumentLineByVisualTop(y) is not { } l) return 0;
        return s.Row.GetValueOrDefault(l.LineNumber, l.LineNumber - 1) - s.Gap.GetValueOrDefault(l.LineNumber) + (y - tv.GetVisualTopByDocumentLine(l.LineNumber)) / tv.DefaultLineHeight;
    }
    private static void SetTop(Side s, double row)
    {
        // Primera línea cuya zona (hueco incluido) contiene esa fila
        int lo = 1, hi = s.Box.LineCount; while (lo < hi) { var m = (lo + hi) / 2; if (s.Row.GetValueOrDefault(m, m - 1) + 1 > row) hi = m; else lo = m + 1; }
        var tv = s.Box.TextArea.TextView; var start = s.Row.GetValueOrDefault(lo, lo - 1) - s.Gap.GetValueOrDefault(lo); s.Box.ScrollToVerticalOffset(tv.GetVisualTopByDocumentLine(lo) + (row - start) * tv.DefaultLineHeight);
    }
    private void Follow(Side s)
    {
        _map?.InvalidateVisual(); if (_busy || _d is null || !IsLoaded) return; _busy = true; var o = s == _a ? _b : _a; SetTop(o, Top(s)); o.Box.ScrollToHorizontalOffset(s.Box.HorizontalOffset);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => _busy = false);
    }

    private sealed class Filler(Side s) : VisualLineElementGenerator
    {
        public override int GetFirstInterestedOffset(int from) { var l = CurrentContext.VisualLine.FirstDocumentLine; return from == l.Offset && s.Gap.ContainsKey(l.LineNumber) ? from : -1; }
        public override VisualLineElement? ConstructElement(int offset)
        {
            var tv = CurrentContext.TextView; return s.Gap.TryGetValue(CurrentContext.VisualLine.FirstDocumentLine.LineNumber, out var n) ? new InlineObjectElement(0, new Border { Width = 0.01, Height = n * tv.DefaultLineHeight + tv.DefaultBaseline }) : null;
        }
    }
    private sealed class Rows(ComparePage p, Side s) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Background;
        public void Draw(TextView v, DrawingContext dc)
        {
            if (p._d is not { } d) return; var pens = s.Box.Pens; var cur = p._at >= 0 ? d.Changes[p._at] : (Row: -1, Count: 0);
            foreach (var l in v.VisualLines)
            {
                var n = l.FirstDocumentLine.LineNumber; if (!s.Row.TryGetValue(n, out var r)) continue; var y = l.VisualTop - v.ScrollOffset.Y; var h = v.DefaultLineHeight; var gap = Math.Max(0, l.Height - h); if (gap > 1) dc.DrawRectangle(pens["DiffGap"], null, new(0, y, v.ActualWidth, gap));
                var k = d.Rows[r].Kind; if (k is DiffKind.Equal or DiffKind.Ignored) continue; dc.DrawRectangle(pens[s.IsLeft ? "DiffDel" : "DiffAdd"], null, new(0, y + gap, v.ActualWidth, h));
                if (r >= cur.Row && r < cur.Row + cur.Count) dc.DrawRectangle(pens["SynKey"], null, new(0, y + gap, 3, h));
            }
        }
    }
    private sealed class Spans(ComparePage p, Side s) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            if (p._d is not { } d || !s.Row.TryGetValue(line.LineNumber, out var r) || r >= d.Rows.Count) return; var x = d.Rows[r]; if (x.Kind != DiffKind.Modified) return; var b = s.Box.Pens[s.IsLeft ? "DiffDelMark" : "DiffAddMark"];
            foreach (var m in s.IsLeft ? x.LeftSpans : x.RightSpans) if (m.Start + m.Length <= line.Length && m.Length > 0) ChangeLinePart(line.Offset + m.Start, line.Offset + m.Start + m.Length, e => e.TextRunProperties.SetBackgroundBrush(b));
        }
    }
    /// <summary>Todas las diferencias del documento de un vistazo. Clic para ir.</summary>
    private sealed class Map : FrameworkElement
    {
        private readonly ComparePage _p; public Map(ComparePage p) { _p = p; Cursor = Cursors.Hand; AutomationProperties.SetName(this, "Mapa de diferencias"); MouseLeftButtonDown += (_, _) => { CaptureMouse(); Jump(); }; MouseMove += (_, _) => { if (IsMouseCaptured) Jump(); }; MouseLeftButtonUp += (_, _) => ReleaseMouseCapture(); }
        private void Jump() { if (_p._d is { } d) _p.GoTo((int)(Mouse.GetPosition(this).Y / Math.Max(1, ActualHeight) * d.Rows.Count)); }
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle((Brush)FindResource("Surface"), null, new(RenderSize), 4, 4); if (_p._d is not { Rows.Count: > 0 } d) return; var k = ActualHeight / d.Rows.Count; Brush add = (Brush)FindResource("Good"), del = (Brush)FindResource("Danger"); double last = -9;
            for (var i = 0; i < d.Rows.Count; i++) { var r = d.Rows[i]; if (r.Kind is DiffKind.Equal or DiffKind.Ignored) continue; var y = i * k; if (y - last < 1 && k < 1) continue; last = y; var h = Math.Max(2, k); if (r.LeftNo > 0) dc.DrawRectangle(del, null, new(2, y, 4.5, h)); if (r.RightNo > 0) dc.DrawRectangle(add, null, new(7.5, y, 4.5, h)); }
            var tv = _p._a.Box.TextArea.TextView; var top = Top(_p._a) * k; dc.DrawRoundedRectangle((Brush)FindResource("DiffGap"), new Pen((Brush)FindResource("Muted"), 1), new(0.5, Math.Max(0.5, top), 13, Math.Min(ActualHeight - 1, Math.Max(8, tv.ActualHeight / tv.DefaultLineHeight * k))), 3, 3);
        }
    }

    private IEnumerable<Control> CopyItems()
    {
        var has = _d is { Changes.Count: > 0 }; foreach (var (t, act) in new (string, Action)[] { ("Todas las diferencias", () => Hub.Publish(string.Join("\n\n", Enumerable.Range(0, _d!.Changes.Count).Select(i => TextDiff.Patch(_d, i))), "Diferencias copiadas")), ("Diferencias en formato diff", () => Hub.Publish(TextDiff.Unified(_d!, _a.Title.Text, _b.Title.Text), "Diff copiado")), ("Resumen", () => Hub.Publish($"{_d!.Added} añadidas, {_d.Removed} eliminadas, {_d.Modified} modificadas. {_d.Similarity:P1} de similitud.")) }) { var m = Ui.Item(t, act); m.IsEnabled = has; yield return m; }
    }
    private IEnumerable<Control> ExportItems()
    {
        var h = Ui.Item("Informe HTML…", () => SaveText("comparacion.html", "HTML|*.html", TextDiff.Html(_d!))); var u = Ui.Item("Archivo .diff…", () => SaveText("cambios.diff", "Diff|*.diff;*.patch", TextDiff.Unified(_d!, _a.Title.Text, _b.Title.Text))); h.IsEnabled = u.IsEnabled = _d is not null; yield return h; yield return u;
    }
}
