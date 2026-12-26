using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Text;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Tools;

public sealed class OutputPrefs { public bool Beside { get; set; } = true; public string Folder { get; set; } = ""; public bool Overwrite { get; set; } }

public sealed class ConvertPage : ToolPage
{
    private enum Step { Waiting, Working, Done, Failed, Cancelled }
    private sealed class Item(string path) { public string Path = path; public IReadOnlyList<string> Targets = Directory.Exists(path) ? [] : FileConvert.Targets(path); public string To = ""; public Step Step; public double Progress; public string Message = "", Output = ""; public FrameworkElement? Row; public Action? Paint; public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\')); }
    private readonly List<Item> _items = []; private Item? _sel; private readonly OutputPrefs _p = Hub.State.Get<OutputPrefs>("convert.output"); private CancellationTokenSource? _run;
    private readonly StackPanel _list = new() { Margin = new(0, 0, 10, 0) }, _history = new(); private readonly Grid _center = new(); private readonly FrameworkElement _drop, _work; private readonly Button _go, _cancel, _open; private readonly ProgressLine _bar = new() { Height = 6 }; private readonly TextBlock _state = Ui.Text("", "Muted"), _where = Ui.Text("", "Muted"), _previewTitle = Ui.Text("", "Muted"); private readonly CodeBox _preview = new(CodeLang.Plain, "Vista previa", numbers: false, readOnly: true); private int _version; private string _last = "";

    public ConvertPage() : base("convert")
    {
        _drop = DropZone("Suelta aquí archivos o carpetas", "Documentos (TXT, MD, HTML, DOCX, PDF), datos (JSON, CSV, YAML, XML) y comprimidos (ZIP, TAR, GZ). El original nunca se modifica.", "\uE8AB", Browse, Add); _go = Ui.Button("Convertir", () => _ = Run(), "Primary"); _cancel = Ui.Button("Cancelar", () => _run?.Cancel()); _cancel.Visibility = Visibility.Collapsed; _open = Ui.Button("Abrir la carpeta", () => { if (_last.Length > 0) Shell.Reveal(_last); }, "Quiet"); _open.Visibility = Visibility.Collapsed;
        _preview.WordWrap = true; _preview.FontSize = 12; var options = new StackPanel { Children = { Ui.Text("Vista previa", "Heading"), _previewTitle.Gap(0, 2, 0, 8) } }.Dock(Dock.Top); var card = Ui.Card(_preview, 0); card.ClipToBounds = true;
        var side = new DockPanel { Margin = new(24, 0, 0, 0), Children = { options, card } }; var folder = Ui.Menu("Guardar en", () => [Ui.Item("La misma carpeta del original", () => { _p.Beside = true; Where(); }), Ui.Item("Otra carpeta…", () => { if (PickFolder(_p.Folder) is { } d) { _p.Folder = d; _p.Beside = false; Where(); } })]); _where.VerticalAlignment = VerticalAlignment.Center; _where.TextTrimming = TextTrimming.CharacterEllipsis; _where.TextWrapping = TextWrapping.NoWrap;
        var over = Ui.Check("Sobrescribir si ya existe", _p.Overwrite, v => { _p.Overwrite = v; Where(); }, "Nunca se sobrescribe el archivo de origen"); over.VerticalAlignment = VerticalAlignment.Center;
        var foot = new StackPanel { Margin = new(0, 12, 0, 0), Children = { new DockPanel { Children = { over.Dock(Dock.Right), folder.Dock(Dock.Left), _where.Gap(10, 0, 10) } }, _bar.Gap(0, 12, 0, 8), new DockPanel { Children = { Ui.Row(_open, _cancel, _go).Dock(Dock.Right), _state } } } }.Dock(Dock.Bottom); _state.VerticalAlignment = VerticalAlignment.Center;
        var bar = new DockPanel { Margin = new(0, 0, 10, 8), LastChildFill = false, Children = { Ui.Button("Añadir", Browse, "Quiet"), Ui.Button("Carpeta", () => { if (PickFolder(null) is { } d) Add([d]); }, "Quiet"), Ui.Button("Quitar todos", () => { if (_run is null) { _items.Clear(); Fill(); } }, "Quiet"), Ui.Menu("Convertir todos a", All, "Quiet").Dock(Dock.Right) } }.Dock(Dock.Top);
        _work = new DockPanel { Children = { foot, new Grid { ColumnDefinitions = { new() { Width = new(6, GridUnitType.Star) }, new() { Width = new(5, GridUnitType.Star) } }, Children = { new DockPanel { Children = { bar, new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } }, side.At(1) } } } };
        var start = new DockPanel { Children = { new ScrollViewer { Content = _history, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.Dock(Dock.Bottom), _drop } }; _center.Children.Add(start); _center.Children.Add(_work); OnFiles(_work, Add);
        Content = new DockPanel { Children = { Head(Ui.Menu("Comprimir en", () => FileConvert.ArchiveFormats.Select(f => (Control)Ui.Item(f.ToUpper(), () => _ = Pack(f))), null, "Reúne todos los archivos de la lista en uno")), _center } }; Where(); Fill();
    }
    public override void Enter(string? sub) { if (_items.Count == 0) History(); }
    private void Browse() => Add(PickFiles("Compatibles|*.txt;*.md;*.html;*.htm;*.docx;*.pdf;*.json;*.csv;*.yaml;*.yml;*.xml;*.zip;*.tar;*.gz;*.tgz|Todos|*.*"));
    private void Where() { Hub.State.Set("convert.output", _p); _where.Text = _p.Beside ? "La misma carpeta del original" : _p.Folder; _where.ToolTip = _where.Text; }
    private string Dir(string source) => _p.Beside || _p.Folder.Length == 0 ? Path.GetDirectoryName(source.TrimEnd('\\'))! : _p.Folder;

    private void Add(string[] files)
    {
        if (_run is not null) { Hub.Toast("Espera a que termine o cancela"); return; }
        foreach (var f in files) if (_items.All(i => !i.Path.Equals(f, StringComparison.OrdinalIgnoreCase))) { var i = new Item(f); i.To = i.Targets.Count == 0 ? "" : _items.LastOrDefault(x => i.Targets.Contains(x.To))?.To ?? (i.Targets.Contains("pdf") ? "pdf" : i.Targets[0]); _items.Add(i); } Fill(); Select(_items.FirstOrDefault(i => files.Contains(i.Path) && i.Targets.Count > 0) ?? _sel ?? _items.FirstOrDefault());
    }
    private IEnumerable<Control> All() { foreach (var t in _items.SelectMany(i => i.Targets).Distinct()) yield return Ui.Item(Label(t), () => { foreach (var i in _items.Where(i => i.Targets.Contains(t))) { i.To = t; i.Step = Step.Waiting; } Fill(); Preview(); }, $"{_items.Count(i => i.Targets.Contains(t))} de {_items.Count}"); }
    private static string Label(string f) => f == FileConvert.Extract ? "Extraer en una carpeta" : f.ToUpperInvariant();
    private void Fill()
    {
        _center.Children[0].Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed; _work.Visibility = _items.Count == 0 ? Visibility.Collapsed : Visibility.Visible; if (_items.Count == 0) { _sel = null; History(); return; } _list.Children.Clear();
        foreach (var i in _items)
        {
            var status = Ui.Text("", "Muted"); var line = new ProgressLine { Height = 3, Margin = new(0, 6, 0, 0) }; var mark = Ui.Icon("", 14); mark.Margin = new(0, 0, 8, 0); mark.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement right = i.Targets.Count == 0 ? new Border() : Ui.Combo(i.Targets.Select(Label), Math.Max(0, i.Targets.ToList().IndexOf(i.To)), n => { i.To = i.Targets[n]; i.Step = Step.Waiting; i.Paint!(); Count(); if (i == _sel) Preview(); }, i.Targets.Contains(FileConvert.Extract) ? 170 : 92); AutomationProperties.SetName(right, "Convertir a, " + i.Name); right.VerticalAlignment = VerticalAlignment.Center; var x = Ui.Button("\uE711", () => { if (_run is null) { _items.Remove(i); if (_sel == i) Select(_items.FirstOrDefault()); Fill(); } }, "IconButton", "Quitar " + i.Name); var open = Ui.Button("\uE8DA", () => Shell.Reveal(i.Output), "IconButton", "Ver el resultado"); var name = Ui.Text(i.Name); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
            var pick = Ui.Button(i.Name, () => Select(i), "Quiet"); pick.Content = new DockPanel { Children = { mark, Ui.Stack(name, status, line) } }; pick.HorizontalContentAlignment = HorizontalAlignment.Stretch; pick.Padding = new(10, 7, 10, 7);
            var row = i.Row = new Border { Margin = new(0, 0, 0, 2), Child = new DockPanel { Children = { Ui.Row(open, right, x).Dock(Dock.Right), pick } } }.Res(Border.CornerRadiusProperty, "RadiusSmall");
            i.Paint = () =>
            {
                mark.Text = i.Step switch { Step.Done => "\uE73E", Step.Failed => "\uE783", _ => Directory.Exists(i.Path) ? "\uE8B7" : i.Targets.Count == 0 ? "\uE7BA" : "\uE8A5" }; mark.Res(TextBlock.ForegroundProperty, i.Step switch { Step.Done => "Good", Step.Failed => "Danger", _ => "Muted" }); open.Visibility = i.Step == Step.Done ? Visibility.Visible : Visibility.Collapsed; line.Visibility = i.Step == Step.Working ? Visibility.Visible : Visibility.Collapsed; line.Value = i.Progress;
                status.Text = i.Step switch { Step.Done => "Creado: " + Path.GetFileName(i.Output), Step.Failed => i.Message, Step.Cancelled => "Cancelado", Step.Working => "Convirtiendo…", _ => Directory.Exists(i.Path) ? "Carpeta. Se puede comprimir con «Comprimir en»" : i.Targets.Count == 0 ? FileConvert.Why(i.Path) + "." : File.Exists(i.Path) ? $"{FileConvert.FormatOf(i.Path).ToUpper()} · {Bytes(new FileInfo(i.Path).Length)}" : "El archivo ya no está" }; status.Res(TextBlock.ForegroundProperty, i.Step == Step.Failed ? "Danger" : "Muted"); row.Res(Border.BackgroundProperty, i == _sel ? "AccentSoft" : "Bg");
            }; i.Paint(); _list.Children.Add(row);
        }
        Count();
    }
    private void Count() { var n = _items.Count(i => i.Targets.Count > 0 && i.Step != Step.Done); _go.IsEnabled = n > 0 && _run is null; _go.Content = n == 1 ? "Convertir 1 archivo" : n == 0 ? "Convertir" : $"Convertir {n} archivos"; if (_run is null && _items.All(i => i.Step == Step.Waiting)) { _bar.Value = 0; _state.Text = ""; } }
    private void Select(Item? i) { _sel = i; foreach (var x in _items) x.Paint?.Invoke(); Preview(); }

    /// <summary>Muestra el resultado cuando es texto; si no, el contenido que se va a convertir.</summary>
    private async void Preview()
    {
        var v = ++_version; if (_sel is not { } i) { _preview.Replace(""); _previewTitle.Text = ""; return; } var (path, to) = (i.Path, i.To); _previewTitle.Text = "Preparando…"; string text = "", title = "";
        try
        {
            (text, title) = await Task.Run(async () =>
            {
                if (Directory.Exists(path)) return (string.Join('\n', Directory.EnumerateFileSystemEntries(path).Take(200).Select(Path.GetFileName)), "Contenido de la carpeta"); var from = FileConvert.FormatOf(path); if (from is "zip" or "tar" or "tar.gz") { var l = FileConvert.Contents(path); return (string.Join('\n', l), l.Count == 500 ? "Primeros 500 archivos" : $"{l.Count} archivos dentro"); }
                if (i.Targets.Count == 0 || from == "gz") return ("", "Sin vista previa para este formato"); if (new FileInfo(path).Length > 5_000_000) return ("", "Archivo grande: se convertirá sin vista previa");
                var shown = to is "pdf" or "docx" ? from == "txt" ? "html" : "txt" : to; if (from == shown || from == "txt" && shown == "html") return (Cut(FileConvert.ReadText(path)), $"Texto que irá en el {to.ToUpper()}");
                var dir = Path.Combine(Path.GetTempPath(), "QuickDock-previa-" + Guid.NewGuid().ToString("N")[..8]); try { return (Cut(FileConvert.ReadText(await FileConvert.ConvertAsync(path, shown, new(dir)))), shown == to ? $"Así quedará en {to.ToUpper()}" : $"Texto que irá en el {to.ToUpper()}"); } finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }
        catch (Exception e) when (Expected(e)) { title = e.Message; } if (v != _version) return; _preview.Replace(text); _previewTitle.Text = title; _preview.ScrollToHome();
        static string Cut(string s) => s.Length > 60_000 ? s[..60_000] + "\n…" : s;
    }

    private async Task Run()
    {
        var todo = _items.Where(i => i.Targets.Count > 0 && i.Step != Step.Done).ToList(); if (todo.Count == 0 || _run is not null) return; var cts = _run = new(); Busy(true); var done = 0;
        foreach (var i in todo)
        {
            if (cts.IsCancellationRequested) { i.Step = Step.Cancelled; i.Paint!(); continue; } i.Step = Step.Working; i.Progress = 0; i.Paint!(); _state.Text = $"{done + 1} de {todo.Count}"; var last = Environment.TickCount64; var progress = new Progress<double>(p => { if (i.Step != Step.Working || Environment.TickCount64 - last < 60) return; last = Environment.TickCount64; i.Progress = p; i.Paint!(); _bar.Value = (done + p) / todo.Count; });
            try { i.Output = await FileConvert.ConvertAsync(i.Path, i.To, new(Dir(i.Path), _p.Overwrite), progress, cts.Token); i.Step = Step.Done; _last = i.Output; Hub.History.Add("convert", i.Path, i.Output, i.To); }
            catch (OperationCanceledException) { i.Step = Step.Cancelled; } catch (Exception e) when (Expected(e) || e is ArgumentException or System.Xml.XmlException) { i.Step = Step.Failed; i.Message = e is FileNotFoundException or DirectoryNotFoundException ? "El archivo ya no está" : e.Message; } catch (Exception e) { Services.Hub.LogError(e); i.Step = Step.Failed; i.Message = "No se pudo convertir: " + e.Message; }
            done++; i.Paint!(); _bar.Value = done / (double)todo.Count;
        }
        _run = null; Busy(false); int ok = todo.Count(i => i.Step == Step.Done), bad = todo.Count(i => i.Step == Step.Failed); _state.Text = cts.IsCancellationRequested ? $"Cancelado. {ok} convertidos." : bad == 0 ? ok == 1 ? "Listo: 1 archivo convertido." : $"Listo: {ok} archivos convertidos." : $"{ok} convertidos y {bad} con errores."; Count();
    }
    private void Busy(bool on) { _cancel.Visibility = on ? Visibility.Visible : Visibility.Collapsed; _go.Visibility = on ? Visibility.Collapsed : Visibility.Visible; _open.Visibility = !on && _last.Length > 0 ? Visibility.Visible : Visibility.Collapsed; _list.IsEnabled = !on; }
    private async Task Pack(string to)
    {
        if (_items.Count == 0) { Hub.Toast("Añade primero los archivos"); return; } if (_run is not null) return; var paths = _items.Select(i => i.Path).ToList(); var suggested = paths.Count == 1 ? Path.GetFileNameWithoutExtension(_items[0].Name) : Path.GetFileName(Path.GetDirectoryName(paths[0].TrimEnd('\\'))) is { Length: > 0 } d ? d : "archivos"; if (await PromptWindow.AskAsync("Nombre del " + to.ToUpper(), suggested) is not { Length: > 0 } name) return; if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Hub.Toast("Ese nombre tiene caracteres que Windows no admite"); return; }
        var cts = _run = new(); Busy(true); _state.Text = "Comprimiendo…"; var ok = false; try { ok = await TryAsync(async () => { _last = await FileConvert.PackAsync(paths, to, name, new(Dir(paths[0]), _p.Overwrite), new Progress<double>(p => _bar.Value = p), cts.Token); Hub.History.Add("convert", paths.Count == 1 ? paths[0] : $"{paths.Count} archivos", _last, to); }); } finally { _run = null; Busy(false); _state.Text = ok ? "Creado: " + Path.GetFileName(_last) : cts.IsCancellationRequested ? "Cancelado." : "No se pudo comprimir."; _bar.Value = ok ? 1 : 0; Count(); if (!ok) _state.Text = cts.IsCancellationRequested ? "Cancelado." : "No se pudo comprimir."; else _state.Text = "Creado: " + Path.GetFileName(_last); }
    }
    private void History()
    {
        _history.Children.Clear(); var all = Hub.History.List("convert", 20); if (all.Count == 0) return; _history.Children.Add(new DockPanel { Margin = new(0, 18, 0, 4), Children = { Ui.Button("Vaciar", () => { Hub.History.Clear("convert"); History(); }, "Quiet").Dock(Dock.Right), Ui.Text("Conversiones recientes", "Heading", new(0, 6, 0, 0)) } });
        foreach (var h in all) { var there = File.Exists(h.Output) || Directory.Exists(h.Output); var b = Ui.Button("Ver " + Path.GetFileName(h.Output), () => { if (File.Exists(h.Output) || Directory.Exists(h.Output)) Shell.Reveal(h.Output); else Hub.Toast("Ese archivo ya no está ahí"); }, "Quiet", h.Output); b.Content = new DockPanel { Children = { Ui.Text(ClipVm.Ago(h.At), "Muted").Dock(Dock.Right), Ui.Text($"{Path.GetFileName(h.Input.TrimEnd('\\'))}  →  {Path.GetFileName(h.Output)}") } }; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Opacity = there ? 1 : 0.5; _history.Children.Add(b); }
    }
}
