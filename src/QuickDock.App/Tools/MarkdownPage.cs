using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Models;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

public sealed class MarkdownPrefs { public int View { get; set; } = 1; public bool Wrap { get; set; } = true; }

/// <summary>Editor de Markdown con varios documentos. Todo se guarda solo en QuickDock; Ctrl+S escribe además en su archivo.</summary>
public sealed partial class MarkdownPage : ToolPage
{
    private sealed class Tab(Document d, TextDocument t) { public Document Doc = d; public TextDocument Text = t; public bool Unsaved, FileDirty; }
    private readonly CodeBox _box = new(CodeLang.Markdown, "Texto en Markdown", numbers: false); private readonly MdView _view = new(); private readonly FindBar _find;
    private readonly WrapPanel _tabs = new() { Margin = new(0, 0, 0, 8) }; private readonly Grid _split = new() { ColumnDefinitions = { new(), new() { Width = GridLength.Auto }, new() } };
    private readonly TextBlock _count = Ui.Text("", "Muted"), _saved = Ui.Text("", "Muted"); private readonly FrameworkElement _head, _bar, _preview, _sep; private readonly Button _zen; private readonly WrapPanel _views;
    private readonly MarkdownPrefs _prefs = Hub.State.Get<MarkdownPrefs>("markdown"); private readonly List<Tab> _open = []; private Tab? _tab; private readonly Action _refresh, _save; private int _version; private bool _zenOn, _syncing;

    public MarkdownPage() : base("markdown")
    {
        _find = new(_box, true); _refresh = Later(180, () => _ = RefreshAsync()); _save = Later(700, Flush); _box.WordWrap = _prefs.Wrap; _box.Padding = new(16, 12, 10, 12);
        _views = Ui.Chips(["Editor", "Dividido", "Vista previa"], _prefs.View, v => { _prefs.View = v; Hub.State.Set("markdown", _prefs); Layout(); });
        _views.VerticalAlignment = VerticalAlignment.Center;
        _head = Head(_views, Ui.Menu("Abrir", OpenItems), Ui.Menu("Copiar", CopyItems), Ui.Menu("Exportar", ExportItems), Ui.Button("Nuevo", () => New(""), "Primary", "Ctrl+N"));
        _bar = Toolbar(); _bar.Dock(Dock.Top); _tabs.Dock(Dock.Top);
        _zen = Ui.Button("\uE740", Zen, "IconButton", "Sin distracciones (F11)"); _zen.Dock(Dock.Right); _saved.Dock(Dock.Right); _saved.VerticalAlignment = _count.VerticalAlignment = VerticalAlignment.Center;
        var foot = new DockPanel { Margin = new(4, 6, 0, 0), Children = { _zen, _saved, _count } }.Dock(Dock.Bottom);
        var edit = Ui.Card(new Grid { Children = { _box, _find } }, 0); edit.ClipToBounds = true; _preview = new Border { Child = _view, BorderThickness = new(1) }.Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Radius"); _sep = Ui.Splitter();
        _split.Children.Add(edit.At(0)); _split.Children.Add(_sep.At(1)); _split.Children.Add(_preview.At(2));
        Content = new DockPanel { Children = { _head, _tabs, _bar, foot, _split } };
        _box.TextChanged += (_, _) => { if (_tab is null || _box.Document != _tab.Text) return; _refresh(); if (_box.Text == _tab.Doc.Content) return; _tab.Unsaved = true; _tab.FileDirty = _tab.Doc.Path.Length > 0; _saved.Text = "Guardando…"; _save(); };
        _box.TextArea.TextView.ScrollOffsetChanged += (_, _) => Sync(); PreviewKeyDown += Keys; _box.PreviewKeyDown += Continue;
        OnFiles(this, f => { foreach (var x in f) if (Path.GetExtension(x).ToLowerInvariant() is ".md" or ".markdown" or ".txt" or ".html" or ".htm" or ".docx") Import(x); else if (Core.Tools.MdModel.LocalImage(x, null) is not null && Windows.Images.IsImage(x)) Insert($"![{Path.GetFileNameWithoutExtension(x)}]({Uri.EscapeDataString(x).Replace("%5C", "/").Replace("%3A", ":")})"); });
        Unloaded += (_, _) => Flush(); Layout();
    }

    public override void Enter(string? sub)
    {
        if (_open.Count == 0) foreach (var d in Hub.Documents.Open()) Add(d);
        if (sub == "clip") New(Hub.Clipboard.GetText() ?? ""); else if (sub == "new") New("");
        else if (long.TryParse(sub, out var id) && Hub.Documents.Get(id) is { } doc) Open(doc);
        else if (_open.Count == 0) New("", focus: false); else if (_tab is null) Select(_open[^1]);
        _box.Focus();
    }
    public override Task<bool> LeaveAsync() { Flush(); if (_zenOn) Zen(); return Task.FromResult(true); }

    // ── Documentos ────────────────────────────────────────────────────────
    private Tab Add(Document d) { var t = new Tab(d, new TextDocument(d.Content)); t.Text.UndoStack.ClearAll(); if (d.Path.Length > 0) try { t.FileDirty = !File.Exists(d.Path) || FileConvert.ReadText(d.Path).ReplaceLineEndings("\n") != d.Content.ReplaceLineEndings("\n"); } catch (Exception e) when (Expected(e)) { t.FileDirty = true; } _open.Add(t); return t; }
    private void Open(Document d) { var t = _open.FirstOrDefault(x => x.Doc.Id == d.Id); if (t is null) { Hub.Documents.SetOpen(d.Id, true, d.Caret); t = Add(d); } Select(t); }
    private void New(string text, bool focus = true)
    {
        if (text.Length == 0 && _open.FirstOrDefault(t => t.Text.TextLength == 0 && t.Doc.Path.Length == 0) is { } blank) { Select(blank); return; }
        var d = new Document { Content = text, Title = MdModel.TitleOf(text) }; Hub.Documents.Save(d); Select(Add(d)); if (focus) _box.Focus();
    }
    private void Select(Tab t)
    {
        if (_tab is not null && _tab != t) { Flush(); _tab.Doc.Caret = _box.CaretOffset; Hub.Documents.SetOpen(_tab.Doc.Id, true, _box.CaretOffset); }
        _tab = t; _box.Document = t.Text; _box.CaretOffset = Math.Min(t.Doc.Caret, t.Text.TextLength); _box.TextArea.Caret.BringCaretToView(); Tabs(); Status(); _ = RefreshAsync();
    }
    private void Close(Tab t)
    {
        if (t == _tab) Flush(); var i = _open.IndexOf(t); _open.Remove(t);
        if (t.Text.TextLength == 0 && t.Doc.Path.Length == 0) Hub.Documents.Delete(t.Doc.Id); else { Hub.Documents.SetOpen(t.Doc.Id, false, t == _tab ? _box.CaretOffset : t.Doc.Caret); if (t.FileDirty) Hub.Toast($"«{TabName(t)}» tiene cambios que no están en su archivo. Sigue en Abrir > Recientes."); }
        if (t != _tab) { Tabs(); return; }
        _tab = null; if (_open.Count == 0) New(""); else Select(_open[Math.Min(i, _open.Count - 1)]);
    }
    private static string TabName(Tab t) => t.Doc.Path.Length > 0 ? Path.GetFileName(t.Doc.Path) : t.Doc.Title.Length > 0 ? t.Doc.Title : "Sin título";
    private void Tabs()
    {
        _tabs.Children.Clear();
        foreach (var t in _open)
        {
            var n = Ui.Text((t.FileDirty ? "● " : "") + TabName(t)); n.TextTrimming = TextTrimming.CharacterEllipsis; n.TextWrapping = TextWrapping.NoWrap; n.MaxWidth = 170; n.VerticalAlignment = VerticalAlignment.Center; if (t != _tab) n.Res(TextBlock.ForegroundProperty, "Muted");
            var pick = Ui.Button(TabName(t), () => Select(t), "Quiet", t.Doc.Path.Length > 0 ? t.Doc.Path + (t.FileDirty ? "\nCambios sin escribir en el archivo: Ctrl+S" : "") : null); pick.Content = n; pick.Padding = new(10, 5, 4, 5); var x = Ui.Button("\uE711", () => Close(t), "IconButton", "Cerrar " + TabName(t)); x.FontSize = 9; x.Padding = new(6); x.MinWidth = 22;
            _tabs.Children.Add(new Border { Margin = new(0, 0, 4, 4), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { pick, x } } }.Res(Border.CornerRadiusProperty, "RadiusSmall").Res(Border.BackgroundProperty, t == _tab ? "AccentSoft" : "Bg"));
        }
    }
    private void Flush()
    {
        if (_tab is not { Unsaved: true } t) return; t.Doc.Content = t.Text.Text; t.Doc.Caret = _box.CaretOffset; var was = t.Doc.Title; t.Doc.Title = MdModel.TitleOf(t.Doc.Content);
        Hub.Documents.Save(t.Doc); t.Unsaved = false; Tabs(); Status();
    }
    private void Status() => _saved.Text = _tab is null ? "" : _tab.Doc.Path.Length > 0 ? _tab.FileDirty ? "Guardado en QuickDock · Ctrl+S lo escribe en el archivo" : "Guardado en el archivo" : "Guardado en QuickDock";
    private void Import(string f) => Try(() =>
    {
        var ext = Path.GetExtension(f).ToLowerInvariant();
        if (ext is ".md" or ".markdown" or ".txt")
        {
            if (Hub.Documents.ByPath(f) is { } known) { if (_open.All(t => t.Doc.Id != known.Id)) { var disk = FileConvert.ReadText(f); if (known.Content != disk && File.GetLastWriteTime(f) > known.UpdatedAt) known.Content = disk; Hub.Documents.Save(known); } Open(known); return; }
            if (new FileInfo(f).Length > 20_000_000) throw new FormatException("El archivo pasa de 20 MB"); var text = FileConvert.ReadText(f); var d = new Document { Content = text, Path = f, Title = MdModel.TitleOf(text) }; Hub.Documents.Save(d); Select(Add(d)); return;
        }
        if (ext == ".docx") { using var s = File.OpenRead(f); New(DocxFile.ToMarkdown(s)); } else New(HtmlReader.ToMarkdown(FileConvert.ReadText(f))); // se importa una copia: el original no es Markdown
    });
    private void SaveFile(bool ask)
    {
        if (_tab is not { } t) return; _tab.Unsaved = true; Flush(); var f = ask || t.Doc.Path.Length == 0 ? PickSave(TabName(t).EndsWith(".md") ? TabName(t) : TabName(t) + ".md", "Markdown|*.md|Texto|*.txt") : t.Doc.Path; if (f is null) return;
        Try(() => { File.WriteAllText(f, t.Text.Text, new UTF8Encoding(false)); t.Doc.Path = f; t.FileDirty = false; Hub.Documents.Save(t.Doc); Tabs(); Status(); Hub.Toast("Guardado: " + Path.GetFileName(f)); });
    }

    // ── Menús ─────────────────────────────────────────────────────────────
    private IEnumerable<Control> OpenItems()
    {
        yield return Ui.Item("Archivo…", () => { foreach (var f in PickFiles("Documentos|*.md;*.markdown;*.txt;*.html;*.htm;*.docx")) Import(f); }, "Ctrl+O");
        yield return Ui.Item("Texto copiado", () => New(Hub.Clipboard.GetText() ?? "")); yield return new Separator();
        var recent = Hub.Documents.Recent("", 14).Where(d => _open.All(t => t.Doc.Id != d.Id)).ToList(); if (recent.Count == 0) { var none = Ui.Item("No hay más documentos recientes", () => { }); none.IsEnabled = false; yield return none; yield break; }
        foreach (var d in recent) { var m = Ui.Item((d.Title.Length > 0 ? d.Title : "Sin título").Replace("_", "__"), () => { if (Hub.Documents.Get(d.Id) is { } full) Open(full); }, ClipVm.Ago(d.UpdatedAt)); yield return m; }
        yield return new Separator(); yield return Ui.Item("Borrar un documento reciente…", () => _ = DeleteRecent());
    }
    private async Task DeleteRecent()
    {
        var all = Hub.Documents.Recent("", 60).Where(d => _open.All(t => t.Doc.Id != d.Id)).ToList(); if (all.Count == 0) return; var names = all.Select(d => $"{(d.Title.Length > 0 ? d.Title : "Sin título")} · {ClipVm.Ago(d.UpdatedAt)}").ToList();
        var v = await Hub.AskAsync("Borrar un documento de QuickDock", [new("documento", "Documento", true, names[0], names)]); if (v is null || names.IndexOf(v["documento"]) is not (>= 0 and var i)) return;
        if (await ConfirmWindow.AskAsync($"¿Borrar «{all[i].Title}»?", all[i].Path.Length > 0 ? "Se quita de QuickDock. Su archivo no se toca." : "Solo existe en QuickDock. No se puede deshacer.", "Borrar")) Hub.Documents.Delete(all[i].Id);
    }
    private string Part => _box.SelectionLength > 0 ? _box.SelectedText : _box.Text;
    private IEnumerable<Control> CopyItems()
    {
        var what = _box.SelectionLength > 0 ? "Selección" : "Documento";
        yield return Ui.Item($"{what} en Markdown", () => Hub.Publish(Part), _box.SelectionLength > 0 ? "" : "Ctrl+Shift+C"); yield return Ui.Item($"{what} con formato", () => Hub.Publish(MdModel.ToText(MdModel.Parse(Part)), "Copiado con formato para Word o el correo", html: Core.Text.Markdown.ToHtml(Part)));
        yield return Ui.Item($"{what} en HTML", () => Hub.Publish(Core.Text.Markdown.ToHtml(Part), "HTML copiado")); yield return Ui.Item($"{what} como texto sin marcas", () => Hub.Publish(MdModel.ToText(MdModel.Parse(Part))));
        yield return new Separator(); yield return Ui.Item("Guardar como plantilla", () => { Hub.Templates.Save(new() { Name = MdModel.TitleOf(Part) is { Length: > 0 } n ? n : "Plantilla nueva", Category = "Documentación", Content = Part }); Hub.Toast("Plantilla creada", "Ver", () => Hub.OpenTool("templates")); });
    }
    private IEnumerable<Control> ExportItems()
    {
        yield return Ui.Item("Guardar como Markdown…", () => SaveFile(true), "Ctrl+Shift+S"); foreach (var (n, x) in new[] { ("HTML", "html"), ("PDF", "pdf"), ("Word (DOCX)", "docx"), ("Texto", "txt") }) yield return Ui.Item(n + "…", () => _ = Export(x));
    }
    private async Task Export(string ext)
    {
        if (_tab is not { } t) return; var md = t.Text.Text; var name = Path.GetFileNameWithoutExtension(TabName(t).Replace('/', ' ')); if (PickSave(name + "." + ext, $"{ext.ToUpperInvariant()}|*.{ext}") is not { } f) return; var dir = Path.GetDirectoryName(t.Doc.Path);
        await TryAsync(async () =>
        {
            await Task.Run(() =>
            {
                using var ms = new MemoryStream(); // en memoria: si falla, el archivo anterior sigue entero
                switch (ext) { case "pdf": PdfFile.Write(ms, MdModel.Parse(md), name, dir); break; case "docx": DocxFile.Write(ms, MdModel.Parse(md), dir); break; default: ms.Write(Encoding.UTF8.GetBytes(ext == "html" ? Core.Text.Markdown.ToPage(md, name) : MdModel.ToText(MdModel.Parse(md)))); break; }
                File.WriteAllBytes(f, ms.ToArray());
            });
            Hub.History.Add("convert", name + ".md", f, ext); Saved(f);
        });
    }

    // ── Vista ─────────────────────────────────────────────────────────────
    private async Task RefreshAsync()
    {
        if (_tab is null) return; var v = ++_version; var text = _box.Text; var dir = Path.GetDirectoryName(_tab.Doc.Path); var lines = _box.LineCount;
        var (blocks, words) = await Task.Run(() => (MdModel.Parse(text), WordRx().Count(text))); if (v != _version) return;
        _count.Text = $"{words:N0} {(words == 1 ? "palabra" : "palabras")}  ·  {text.Length:N0} caracteres  ·  {lines:N0} {(lines == 1 ? "línea" : "líneas")}"; if (_prefs.View != 0) { _view.Show(blocks, dir); Sync(); }
    }
    private void Layout()
    {
        var v = _prefs.View; var c = _split.ColumnDefinitions; _split.Children[0].Visibility = v == 2 ? Visibility.Collapsed : Visibility.Visible; _preview.Visibility = v == 0 ? Visibility.Collapsed : Visibility.Visible; _sep.Visibility = v == 1 ? Visibility.Visible : Visibility.Collapsed;
        c[0].Width = v == 2 ? new(0) : new(1, GridUnitType.Star); c[2].Width = v == 0 ? new(0) : new(1, GridUnitType.Star); _bar.Visibility = v == 2 || _zenOn ? Visibility.Collapsed : Visibility.Visible; _ = RefreshAsync();
    }
    private void Sync()
    {
        if (_prefs.View != 1 || _syncing) return; _syncing = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { _syncing = false; var tv = _box.TextArea.TextView; if (!IsVisible) return; if (tv.ScrollOffset.Y + tv.ActualHeight >= tv.DocumentHeight - 2 && tv.ScrollOffset.Y > 0) { _view.ScrollToEnd(); return; } var l = tv.GetDocumentLineByVisualTop(tv.ScrollOffset.Y); if (l is null) return; var top = tv.GetVisualTopByDocumentLine(l.LineNumber); _view.ScrollToLine(l.LineNumber - 1 + Math.Clamp((tv.ScrollOffset.Y - top) / Math.Max(1, tv.DefaultLineHeight), 0, 1)); });
    }
    private void Zen()
    {
        _zenOn = !_zenOn; (Window.GetWindow(this) as MainWindow)?.SetZen(_zenOn); _head.Visibility = _tabs.Visibility = _zenOn ? Visibility.Collapsed : Visibility.Visible; _zen.ToolTip = _zenOn ? "Volver (F11 o Esc)" : "Sin distracciones (F11)"; _zen.Content = _zenOn ? "\uE73F" : "\uE740";
        _split.MaxWidth = _zenOn ? _prefs.View == 1 ? 1500 : 820 : double.PositiveInfinity; Layout(); _box.Focus();
    }

    // ── Escritura ─────────────────────────────────────────────────────────
    private FrameworkElement Toolbar()
    {
        var w = new WrapPanel { Margin = new(0, 0, 0, 6) };
        void B(string glyph, string tip, Action act, bool text = false) { var b = Ui.Button(glyph, () => { act(); _box.Focus(); }, "IconButton", tip); if (text) { b.SetResourceReference(FontFamilyProperty, "Ui"); b.FontWeight = FontWeights.SemiBold; } b.Focusable = false; w.Children.Add(b); }
        void Sep() => w.Children.Add(new Border { Width = 1, Margin = new(5, 7, 5, 7) }.Res(Border.BackgroundProperty, "Line"));
        B("H1", "Título (Ctrl+Shift+1)", () => Heading(1), true); B("H2", "Subtítulo (Ctrl+Shift+2)", () => Heading(2), true); B("H3", "Apartado (Ctrl+Shift+3)", () => Heading(3), true); Sep();
        B("\uE8DD", "Negrita (Ctrl+B)", () => Around("**")); B("\uE8DB", "Cursiva (Ctrl+I)", () => Around("*")); B("\uEDE0", "Tachado", () => Around("~~")); B("\uE943", "Código en línea (Ctrl+E)", () => Around("`")); Sep();
        B("\uE8FD", "Lista (Ctrl+Shift+L)", () => Lines(_ => "- ")); B("1.", "Lista numerada", () => Lines(i => i + 1 + ". "), true); B("\uE73A", "Lista de tareas", () => Lines(_ => "- [ ] ")); B("\uE9B2", "Cita (Ctrl+Shift+Q)", () => Lines(_ => "> ")); Sep();
        B("\uE71B", "Enlace (Ctrl+K)", Link); B("\uEB9F", "Imagen del equipo", () => { if (PickFile(Windows.Images.OpenFilter) is { } f) Insert($"![{Path.GetFileNameWithoutExtension(f)}]({f.Replace('\\', '/').Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29")})"); }); B("</>", "Bloque de código", () => Block("```\n", "\n```"), true); B("\uF0E2", "Tabla", () => Insert(Fresh() + "| Columna | Columna | Columna |\n|---|---|---|\n|  |  |  |\n|  |  |  |\n")); B("\uE738", "Separador", () => Insert(Fresh() + "\n---\n\n")); Sep();
        B("\uE7A7", "Deshacer (Ctrl+Z)", () => _box.Undo()); B("\uE7A6", "Rehacer (Ctrl+Y)", () => _box.Redo()); B("\uE721", "Buscar y reemplazar (Ctrl+F)", () => { }); ((Button)w.Children[^1]).Click += (_, _) => _find.Open(); B("\uE751", "Ajustar líneas al ancho", () => { _box.WordWrap = _prefs.Wrap = !_prefs.Wrap; Hub.State.Set("markdown", _prefs); });
        return w;
    }
    private void Insert(string s) { _box.SelectedText = ""; _box.Document.Insert(_box.CaretOffset, s); }
    private string Fresh() { var l = _box.Document.GetLineByOffset(_box.CaretOffset); return l.Length > 0 && _box.CaretOffset > l.Offset ? "\n\n" : ""; }
    /// <summary>Pone o quita la marca. Sin selección, deja el cursor en medio.</summary>
    private void Around(string m)
    {
        var d = _box.Document; int s = _box.SelectionStart, n = _box.SelectionLength; var t = _box.SelectedText;
        if (n >= m.Length * 2 && t.StartsWith(m) && t.EndsWith(m)) { d.Replace(s, n, t[m.Length..^m.Length]); _box.Select(s, n - m.Length * 2); return; }
        if (s >= m.Length && s + n + m.Length <= d.TextLength && d.GetText(s - m.Length, m.Length) == m && d.GetText(s + n, m.Length) == m && (m != "*" || s < 2 || d.GetCharAt(s - 2) != '*')) { d.Replace(s - m.Length, n + m.Length * 2, t); _box.Select(s - m.Length, n); return; }
        d.Replace(s, n, m + t + m); _box.Select(s + m.Length, n);
    }
    private void Block(string a, string b) { var s = _box.SelectionStart; var t = _box.SelectedText; var f = Fresh(); _box.Document.Replace(s, _box.SelectionLength, f + a + t + b); _box.Select(s + f.Length + a.Length, t.Length); }
    private void Lines(Func<int, string> prefix)
    {
        var d = _box.Document; var a = d.GetLineByOffset(_box.SelectionStart); var z = d.GetLineByOffset(_box.SelectionStart + _box.SelectionLength); using var _ = d.RunUpdate(); var all = Enumerable.Range(a.LineNumber, z.LineNumber - a.LineNumber + 1).ToList();
        var off = all.All(n => d.GetText(d.GetLineByNumber(n)).StartsWith(prefix(n - a.LineNumber))); foreach (var n in all) { var l = d.GetLineByNumber(n); var p = prefix(n - a.LineNumber); if (off) d.Remove(l.Offset, p.Length); else { var old = ListRx().Match(d.GetText(l)); d.Replace(l.Offset, old.Length, p); } }
    }
    private void Heading(int n) { var d = _box.Document; var l = d.GetLineByOffset(_box.CaretOffset); var old = HeadRx().Match(d.GetText(l)); var p = new string('#', n) + " "; d.Replace(l.Offset, old.Length, old.Value == p ? "" : p); }
    private void Link() { var t = _box.SelectedText; var s = _box.SelectionStart; if (Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") { _box.Document.Replace(s, t.Length, $"[]({t})"); _box.CaretOffset = s + 1; return; } var clip = Hub.Clipboard.GetText()?.Trim(); var url = Uri.TryCreate(clip, UriKind.Absolute, out var c) && c.Scheme is "http" or "https" && !clip!.Contains('\n') ? clip : "https://"; _box.Document.Replace(s, t.Length, $"[{t}]({url})"); if (t.Length == 0) _box.CaretOffset = s + 1; else _box.Select(s + t.Length + 3, url!.Length); }

    /// <summary>Enter sigue la lista; en un elemento vacío, la termina.</summary>
    private void Continue(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || _box.SelectionLength > 0) return; var d = _box.Document; var l = d.GetLineByOffset(_box.CaretOffset); var t = d.GetText(l); var m = ListRx().Match(t); if (!m.Success || m.Length == 0 || _box.CaretOffset < l.Offset + m.Length) return;
        e.Handled = true; if (t.Trim().Length == m.Value.Trim().Length) { d.Remove(l.Offset, l.Length); return; }
        var p = NumRx().Replace(m.Value, x => (int.Parse(x.Value) + 1).ToString(), 1).Replace("[x]", "[ ]").Replace("[X]", "[ ]"); d.Insert(_box.CaretOffset, "\n" + p); _box.TextArea.Caret.BringCaretToView();
    }
    private void Keys(object s, KeyEventArgs e)
    {
        e.Handled = true;
        if (Ctrl(e, Key.B)) Around("**"); else if (Ctrl(e, Key.I)) Around("*"); else if (Ctrl(e, Key.E)) Around("`"); else if (Ctrl(e, Key.K)) Link(); else if (Ctrl(e, Key.N)) New(""); else if (Ctrl(e, Key.O)) foreach (var f in PickFiles("Documentos|*.md;*.markdown;*.txt;*.html;*.htm;*.docx")) Import(f);
        else if (Ctrl(e, Key.S)) SaveFile(false); else if (Ctrl(e, Key.S, true)) SaveFile(true); else if (Ctrl(e, Key.F) || Ctrl(e, Key.H)) _find.Open(); else if (Ctrl(e, Key.W)) { if (_tab is not null) Close(_tab); } else if (e.Key == Key.F11 || e.Key == Key.Escape && _zenOn && !_find.IsVisible) Zen();
        else if (Ctrl(e, Key.C, true)) Hub.Publish(Part); else if (Ctrl(e, Key.L, true)) Lines(_ => "- "); else if (Ctrl(e, Key.Q, true)) Lines(_ => "> "); else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key is >= Key.D1 and <= Key.D3) Heading(e.Key - Key.D0);
        else if (e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _open.Count > 1) Select(_open[(_open.IndexOf(_tab!) + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? _open.Count - 1 : 1)) % _open.Count]); else e.Handled = false;
    }
    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*")] private static partial Regex WordRx();
    [GeneratedRegex(@"^\s*(?:(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?|>\s?)?")] private static partial Regex ListRx();
    [GeneratedRegex(@"^#{0,6}\s*")] private static partial Regex HeadRx();
    [GeneratedRegex(@"\d+")] private static partial Regex NumRx();
}
