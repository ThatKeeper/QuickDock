using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Tools;
using QuickDock.Windows;
using SkiaSharp;

namespace QuickDock.App.Tools;

public sealed class ImagePrefs { public string Format { get; set; } = "webp"; public int Quality { get; set; } = 85; public int Width { get; set; } public int Height { get; set; } public bool Keep { get; set; } = true; public bool Shrink { get; set; } = true; public int Back { get; set; } public string Color { get; set; } = "#FFFFFF"; public int Tolerance { get; set; } = 12; public string Widths { get; set; } = ""; public List<int> Ico { get; set; } = [.. Images.IcoSizes]; public string Folder { get; set; } = ""; public bool Overwrite { get; set; } }

/// <summary>La vista previa manda: lo que se ve a la derecha del deslizador es el archivo que se va a guardar, ya codificado.</summary>
public sealed class ImagePage : ToolPage
{
    private sealed class Pic { public string? Path; public byte[]? Data; public string Name = ""; public ImageInfo Info = null!; public Int32Rect? Crop; public int Rotate; public bool FlipH, FlipV; public string Status = ""; public bool Ok; public byte[] Bytes() => Data ?? File.ReadAllBytes(Path!); }
    private readonly List<Pic> _pics = []; private Pic? _sel; private SKBitmap? _src; private readonly ImagePrefs _p = Hub.State.Get<ImagePrefs>("image"); private byte[]? _result; private CancellationTokenSource _cts = new(); private CancellationTokenSource? _run; private readonly SemaphoreSlim _one = new(1); private readonly Action _soon; private string _last = "";
    private readonly Viewer _view = new(); private readonly StackPanel _config = new() { Margin = new(0, 0, 12, 0) }, _strip = new() { Orientation = Orientation.Horizontal }; private readonly FrameworkElement _drop, _work; private readonly TextBlock _before = Ui.Text("", "Muted"), _after = Ui.Text(""), _state = Ui.Text("", "Muted"); private readonly ProgressLine _bar = new() { Height = 6, Visibility = Visibility.Collapsed }; private readonly Button _save, _cancel, _open, _cropButton; private readonly StackPanel _cropBar, _tools; private readonly ScrollViewer _stripBox;

    public ImagePage() : base("image")
    {
        _soon = Later(140, () => _ = Render()); _drop = DropZone("Suelta aquí una o varias imágenes", "PNG, JPG, WEBP, BMP, GIF, TIFF e ICO. También puedes pegarlas con Ctrl+V. Los originales no se tocan.", "\uEB9F", Browse, f => Add(f));
        _save = Ui.Button("Guardar", () => _ = Save(), "Primary", "Ctrl+S"); _cancel = Ui.Button("Cancelar", () => _run?.Cancel()); _cancel.Visibility = Visibility.Collapsed; _open = Ui.Button("Ver en la carpeta", () => { if (_last.Length > 0) Shell.Reveal(_last); }, "Quiet"); _open.Visibility = Visibility.Collapsed;
        _cropButton = Ui.Button("\uE7A8", StartCrop, "IconButton", "Recortar"); var ratio = Ui.Combo(["Libre", "Original", "1:1", "4:3", "3:2", "16:9", "9:16"], 0, i => _view.SetRatio(i switch { 1 => _src is null ? 0 : _src.Width / (double)_src.Height, 2 => 1, 3 => 4 / 3.0, 4 => 1.5, 5 => 16 / 9.0, 6 => 9 / 16.0, _ => 0 }), 110); AutomationProperties.SetName(ratio, "Proporción del recorte"); _cropBar = Ui.Row(ratio, Ui.Button("Cancelar", () => EndCrop(false)), Ui.Button("Recortar", () => EndCrop(true), "Primary", "Enter")); _cropBar.Visibility = Visibility.Collapsed;
        void Geo(Action<Pic> f) { if (_sel is null || _view.Cropping) return; f(_sel); _ = Render(); }
        var tools = Ui.Row(_cropButton, Ui.Button("\uE7AD", () => Geo(p => p.Rotate = (p.Rotate + 90) % 360), "IconButton", "Girar 90° a la derecha"), Ui.Button("\uE8AB", () => Geo(p => p.FlipH = !p.FlipH), "IconButton", "Voltear en horizontal"), Ui.Button("\uE8CB", () => Geo(p => p.FlipV = !p.FlipV), "IconButton", "Voltear en vertical"), Ui.Button("\uE777", () => Geo(p => { p.Crop = null; p.Rotate = 0; p.FlipH = p.FlipV = false; }), "IconButton", "Deshacer recorte y giros"), Ui.Button("Aplicar giro a todas", () => { if (_sel is { } s) { foreach (var p in _pics) (p.Rotate, p.FlipH, p.FlipV) = (s.Rotate, s.FlipH, s.FlipV); Hub.Toast("Mismo giro y volteo en todas"); } }, "Quiet"), Ui.Button("\uE9A6", () => _view.Fit(), "IconButton", "Ajustar a la vista")); _tools = tools;
        var top = new DockPanel { Margin = new(0, 0, 0, 8), Children = { _cropBar.Dock(Dock.Right), tools } }.Dock(Dock.Top); var info = new DockPanel { Margin = new(2, 8, 0, 0), Children = { _after.Dock(Dock.Right), _before } }.Dock(Dock.Bottom);
        _stripBox = new() { Content = _strip, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new(0, 10, 0, 0) }; _stripBox.Dock(Dock.Bottom); var card = Ui.Card(_view, 0); card.ClipToBounds = true;
        var foot = new StackPanel { Margin = new(0, 10, 0, 0), Children = { _bar.Gap(0, 0, 0, 8), _state.Gap(0, 0, 0, 8), Ui.Row(_save, _cancel, _open) } }.Dock(Dock.Bottom); var side = new DockPanel { Width = 290, Margin = new(24, 0, 0, 0), Children = { foot, new ScrollViewer { Content = _config, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } }.Dock(Dock.Right);
        _work = new DockPanel { Children = { side, top, _stripBox, info, card } }; OnFiles(_work, f => Add(f)); Content = new DockPanel { Children = { Head(Ui.Button("Pegar", Paste, null, "Ctrl+V"), Ui.Button("Añadir", Browse)), new Grid { Children = { _drop, _work } } } }; Config(); Fill();
        PreviewKeyDown += (_, e) => { e.Handled = true; if (Ctrl(e, Key.V) && e.OriginalSource is not TextBox) Paste(); else if (Ctrl(e, Key.S)) _ = Save(); else if (Ctrl(e, Key.O)) Browse(); else if (_view.Cropping && e.Key == Key.Enter) EndCrop(true); else if (_view.Cropping && e.Key == Key.Escape) EndCrop(false); else e.Handled = false; };
    }
    public override void Enter(string? sub) { if (sub == "clip") Paste(); }
    private void Browse() => Add(PickFiles(Images.OpenFilter));
    private void Paste() { var files = Hub.Clipboard.GetFiles().Where(Images.IsImage).ToArray(); if (files.Length > 0) { Add(files); return; } if (Hub.Clipboard.GetImage() is { } png) Add([], png); else Hub.Toast("El portapapeles no tiene ninguna imagen"); }

    private async void Add(string[] files, byte[]? data = null)
    {
        if (_run is not null) { Hub.Toast("Espera a que termine o cancela"); return; } var paths = files.SelectMany(f => Directory.Exists(f) ? Directory.EnumerateFiles(f).Where(Images.IsImage) : [f]).Where(f => _pics.All(p => p.Path != f)).ToList(); var bad = 0; Pic? first = null;
        foreach (var f in paths) { try { var i = await Task.Run(() => Images.Info(File.ReadAllBytes(f))); var p = new Pic { Path = f, Name = Path.GetFileName(f), Info = i }; _pics.Add(p); first ??= p; } catch (Exception e) when (Expected(e)) { bad++; } } if (data is not null) Try(() => { first = new Pic { Data = data, Name = $"captura-{DateTime.Now:HHmmss}.png", Info = Images.Info(data) }; _pics.Add(first); });
        if (bad > 0) Hub.Toast(bad == 1 ? "Un archivo no es una imagen compatible" : $"{bad} archivos no son imágenes compatibles"); if (first is not null) await Select(first); Fill();
    }
    private async Task Select(Pic? p)
    {
        if (_view.Cropping) EndCrop(false); await _one.WaitAsync(); try { _sel = p; _src?.Dispose(); _src = null; if (p is not null) await TryAsync(async () => _src = await Task.Run(() => Images.Load(p.Bytes()))); } finally { _one.Release(); } _view.Fit(); Config(); Marks(); await Render();
    }
    private void Fill()
    {
        _drop.Visibility = _pics.Count == 0 ? Visibility.Visible : Visibility.Collapsed; _work.Visibility = _pics.Count == 0 ? Visibility.Collapsed : Visibility.Visible; _strip.Children.Clear();
        foreach (var p in _pics)
        {
            var img = new Image { Height = 54, MaxWidth = 90, MinWidth = 40, Stretch = Stretch.Uniform }; _ = Thumb(p, img); var b = Ui.Button(p.Name, () => _ = Select(p), "Quiet", $"{p.Name}\n{p.Info.Width} × {p.Info.Height}, {Bytes(p.Info.Bytes)}"); b.Padding = new(4); b.Content = img; b.Tag = p; b.Margin = new(0, 0, 4, 0); b.ContextMenu = new() { Items = { Ui.Item("Quitar de la lista", () => Remove(p)), Ui.Item("Quitar las demás", () => { _pics.RemoveAll(x => x != p); Fill(); _ = Select(p); }), Ui.Item("Quitar todas", () => { _pics.Clear(); _ = Select(null); Fill(); }) } }; _strip.Children.Add(new Border { Child = b, BorderThickness = new(2), Tag = p, Margin = new(0, 0, 4, 0) }.Res(Border.CornerRadiusProperty, "RadiusSmall"));
        }
        Marks(); _save.Content = _pics.Count > 1 ? $"Guardar las {_pics.Count}" : "Guardar";
    }
    private void Marks() { foreach (Border b in _strip.Children) { var p = (Pic)b.Tag; b.Res(Border.BorderBrushProperty, p == _sel ? "Accent" : p.Status.Length > 0 ? p.Ok ? "Good" : "Danger" : "Bg"); if (p.Status.Length > 0) ((Button)b.Child).ToolTip = p.Status; } }
    private void Remove(Pic p) { _pics.Remove(p); if (p == _sel) _ = Select(_pics.FirstOrDefault()); Fill(); }
    private static async Task Thumb(Pic p, Image img) { try { img.Source = await Task.Run(() => { using var b = Images.Load(p.Bytes()); using var s = Images.Apply(b, new() { Width = 180, Height = 108, OnlyShrink = true }); return Images.ToSource(s); }); } catch (Exception e) when (Expected(e)) { } }

    // ── Receta ────────────────────────────────────────────────────────────
    private ImageEdit Edit(Pic p, int width = 0) => new() { Crop = p.Crop, Rotate = p.Rotate, FlipH = p.FlipH, FlipV = p.FlipV, Width = width > 0 ? width : _p.Width > 0 ? _p.Width : null, Height = width > 0 ? null : _p.Height > 0 ? _p.Height : null, KeepRatio = width > 0 || _p.Keep, OnlyShrink = _p.Shrink, ClearBackground = _p.Back == 2 ? _p.Tolerance : 0, Background = _p.Back == 1 ? ColorMath.Parse(_p.Color) : null };
    private string Format(Pic p) => _p.Format != "same" ? _p.Format : p.Info.Format.ToLowerInvariant() is var f && Images.Formats.Contains(f) ? f : f.StartsWith("tif") ? "tiff" : "png";
    private void Touch() { Hub.State.Set("image", _p); foreach (var p in _pics) p.Status = ""; Marks(); _soon(); }

    private async Task Render()
    {
        _cts.Cancel(); var ct = (_cts = new()).Token; if (_sel is not { } p) { _view.Show(null, null); return; } if (_view.Cropping) return; var (e, f, q, sizes) = (Edit(p), Format(p), _p.Quality, _p.Ico.ToList()); await _one.WaitAsync();
        try
        {
            if (ct.IsCancellationRequested || _src is not { } src || p != _sel) return; var r = await Task.Run(() =>
            {
                using var done = Images.Apply(src, e, ct); var data = Images.Encode(done, f, q, sizes); ct.ThrowIfCancellationRequested(); using var shown = f == "ico" ? null : Images.Load(data); using var small = Fit(shown ?? done); using var plain = Images.Apply(src, new() { Crop = e.Crop, Rotate = e.Rotate, FlipH = e.FlipH, FlipV = e.FlipV, Width = 2200, Height = 2200, OnlyShrink = true }, ct); return (data, W: done.Width, H: done.Height, A: Images.ToSource(plain), B: Images.ToSource(small));
            }, ct);
            _result = r.data; _view.Show(r.A, r.B); _before.Text = $"Original: {p.Info.Width} × {p.Info.Height} · {p.Info.Format} · {Bytes(p.Info.Bytes)}{(p.Info.Frames > 1 ? $" · {p.Info.Frames} fotogramas" : "")}"; var k = 1 - r.data.Length / (double)Math.Max(1, p.Info.Bytes);
            _after.Text = $"Resultado: {(f == "ico" ? string.Join(", ", sizes.Order()) + " px" : $"{r.W} × {r.H}")} · {f.ToUpper()} · {Bytes(r.data.Length)} ({(k >= 0 ? $"{k:P0} menos" : $"{-k:P0} más")})"; _after.Res(TextBlock.ForegroundProperty, k >= 0 ? "Good" : "Danger");
        }
        catch (OperationCanceledException) { } catch (Exception x) when (Expected(x)) { _result = null; _after.Text = x.Message; _after.Res(TextBlock.ForegroundProperty, "Danger"); } finally { _one.Release(); }
        static SKBitmap Fit(SKBitmap b) => Images.Apply(b, new() { Width = 2200, Height = 2200, OnlyShrink = true });
    }

    private void StartCrop() { if (_src is null || _sel is null) return; if (_view.Cropping) { EndCrop(false); return; } using var s = Images.Apply(_src, new() { Width = 2200, Height = 2200, OnlyShrink = true }); _view.StartCrop(Images.ToSource(s), _src.Width, _src.Height, _sel.Crop); _cropBar.Visibility = Visibility.Visible; _tools.Visibility = Visibility.Hidden; _after.Text = "Arrastra las esquinas o el recuadro"; _after.Res(TextBlock.ForegroundProperty, "Muted"); _view.Focus(); }
    private void EndCrop(bool apply) { var r = _view.EndCrop(); _cropBar.Visibility = Visibility.Collapsed; _tools.Visibility = Visibility.Visible; if (apply && _sel is not null) _sel.Crop = r is { Width: > 0, Height: > 0 } && _src is not null && (r.Width < _src.Width || r.Height < _src.Height) ? r : null; _view.Fit(); _ = Render(); }

    private void Config()
    {
        _config.Children.Clear(); void Add(UIElement e) => _config.Children.Add(e); var formats = new[] { "same" }.Concat(Images.Formats).ToList(); TextBox Num(int v, Action<int> set, string tag) { var t = new TextBox { Text = v > 0 ? v.ToString() : "", Tag = tag }; t.TextChanged += (_, _) => { if (t.Text.Trim().Length == 0) { set(0); Touch(); } else if (int.TryParse(t.Text, out var n) && n is > 0 and <= 20000) { set(n); Touch(); } }; return t; }
        static Grid Two(UIElement a, UIElement b) => new() { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { a, b.At(2) } };
        Add(Ui.Field("Formato", Ui.Combo(formats.Select(f => f == "same" ? "El mismo de cada una" : f.ToUpper()), Math.Max(0, formats.IndexOf(_p.Format)), i => { _p.Format = formats[i]; Config(); Touch(); })));
        if (_p.Format == "same" || Images.HasQuality(_p.Format)) { var l = Ui.Text($"Calidad: {_p.Quality} %", "FieldLabel"); var s = new Slider { Minimum = 10, Maximum = 100, Value = _p.Quality, SmallChange = 1, LargeChange = 5 }; AutomationProperties.SetName(s, "Calidad"); s.ValueChanged += (_, _) => { _p.Quality = (int)s.Value; l.Text = $"Calidad: {_p.Quality} %"; Touch(); }; Add(l); Add(s); }
        if (_p.Format == "ico") { Add(Ui.Text("Resoluciones del icono", "FieldLabel")); var w = new WrapPanel(); foreach (var n in Images.IcoSizes) { var c = Ui.Check(n.ToString(), _p.Ico.Contains(n), v => { if (v) _p.Ico.Add(n); else if (_p.Ico.Count > 1) _p.Ico.Remove(n); Touch(); }); c.Margin = new(0, 2, 14, 4); w.Children.Add(c); } Add(w); }
        else
        {
            var width = Num(_p.Width, v => _p.Width = v, "Sin límite"); var height = Num(_p.Height, v => _p.Height = v, "Sin límite"); Add(Two(Ui.Field("Ancho", width), Ui.Field("Alto", height))); var sizes = new WrapPanel { Margin = new(0, 6, 0, 4) }; foreach (var n in new[] { 1920, 1280, 800, 400 }) { var b = Ui.Button(n.ToString(), () => { width.Text = n.ToString(); height.Text = ""; }, "Quiet", $"{n} px de ancho"); b.Padding = new(8, 3, 8, 3); sizes.Children.Add(b); } var none = Ui.Button("Original", () => width.Text = height.Text = "", "Quiet"); none.Padding = new(8, 3, 8, 3); sizes.Children.Add(none); Add(sizes);
            Add(Ui.Check("Mantener la proporción", _p.Keep, v => { _p.Keep = v; Touch(); })); Add(Ui.Check("No ampliar las pequeñas", _p.Shrink, v => { _p.Shrink = v; Touch(); })); var many = new TextBox { Text = _p.Widths, Tag = "1920, 1280, 640" }; many.TextChanged += (_, _) => { _p.Widths = many.Text; Hub.State.Set("image", _p); }; Add(Ui.Field("Varios anchos a la vez", many, "Opcional. Guarda una copia de cada ancho."));
        }
        Add(Ui.Field("Fondo", Ui.Combo(["Sin cambios", "Poner un color", "Quitar el fondo liso"], _p.Back, i => { _p.Back = i; Config(); Touch(); }), _p.Back == 1 ? "Se ve en las zonas transparentes." : _p.Back == 2 ? "Borra el color uniforme que toca los bordes. No recorta personas ni objetos sobre fondos complejos." : null));
        if (_p.Back == 1) { var t = new TextBox { Text = _p.Color }.Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(t, "Color del fondo"); t.TextChanged += (_, _) => { if (ColorMath.Parse(t.Text) is { } c) { _p.Color = c.Hex; Touch(); } }; Add(new DockPanel { Margin = new(0, 8, 0, 0), Children = { Ui.Button("\uEF3C", () => Hub.Eyedropper.Pick(c => t.Text = c.Hex), "IconButton", "Capturar de la pantalla").Dock(Dock.Right), t } }); }
        if (_p.Back == 2) { var l = Ui.Text($"Tolerancia: {_p.Tolerance}", "FieldLabel"); var s = new Slider { Minimum = 1, Maximum = 60, Value = _p.Tolerance }; AutomationProperties.SetName(s, "Tolerancia"); s.ValueChanged += (_, _) => { _p.Tolerance = (int)s.Value; l.Text = $"Tolerancia: {_p.Tolerance}"; Touch(); }; Add(l); Add(s); }
        Add(Ui.Rule(16, 4)); var where = Ui.Menu(_p.Folder.Length == 0 ? "Junto al original" : Path.GetFileName(_p.Folder.TrimEnd('\\')) is { Length: > 0 } d ? d : _p.Folder, () => [Ui.Item("Junto al original", () => { _p.Folder = ""; Hub.State.Set("image", _p); Config(); }), Ui.Item("Otra carpeta…", () => { if (PickFolder(_p.Folder) is { } f) { _p.Folder = f; Hub.State.Set("image", _p); Config(); } })], null, _p.Folder); where.HorizontalAlignment = HorizontalAlignment.Left; Add(Ui.Field("Guardar en", where)); Add(Ui.Check("Sobrescribir si ya existe", _p.Overwrite, v => { _p.Overwrite = v; Hub.State.Set("image", _p); }, "El original nunca se sobrescribe"));
        var row = new WrapPanel { Margin = new(0, 8, 0, 0) }; row.Children.Add(Ui.Button("Copiar resultado", () => _ = Copy(), null, "Copia la imagen que ves, para pegarla en otra app")); if (_sel?.Info.Frames > 1) { var g = Ui.Button($"Extraer {_sel.Info.Frames} fotogramas", () => _ = ExtractFrames()); g.Margin = new(0, 6, 0, 0); row.Children.Add(g); } Add(row);
    }
    private async Task Copy() { if (_sel is not { } p || _src is null) return; await _one.WaitAsync(); try { var (e, f, q, s) = (Edit(p), Format(p), _p.Quality, _src); await TryAsync(async () => Hub.PublishImage(await Task.Run(() => { using var r = Images.Apply(s, e); if (!Images.HasQuality(f)) return Images.Encode(r, "png"); using var again = Images.Load(Images.Encode(r, f, q)); return Images.Encode(again, "png"); }))); } finally { _one.Release(); } }

    // ── Guardar ───────────────────────────────────────────────────────────
    private string Dir(Pic p) => _p.Folder.Length > 0 ? _p.Folder : p.Path is not null ? Path.GetDirectoryName(p.Path)! : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    private void Busy(bool on) { _bar.Visibility = _cancel.Visibility = on ? Visibility.Visible : Visibility.Collapsed; _save.Visibility = on ? Visibility.Collapsed : Visibility.Visible; _open.Visibility = !on && _last.Length > 0 ? Visibility.Visible : Visibility.Collapsed; _config.IsEnabled = !on; _bar.Value = 0; }
    private async Task Save()
    {
        if (_pics.Count == 0 || _run is not null) return; if (_view.Cropping) EndCrop(true); var cts = _run = new(); Busy(true); var pics = _pics.ToList(); var widths = _p.Format == "ico" ? [] : _p.Widths.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(w => int.TryParse(w, out var n) ? n : 0).Where(n => n is > 0 and <= 20000).Distinct().ToList(); long before = 0, after = 0; int done = 0, files = 0; var sources = pics.Select(p => p.Path).OfType<string>().ToList(); var (quality, ico, over) = (_p.Quality, _p.Ico.ToList(), _p.Overwrite);
        foreach (var p in pics)
        {
            if (cts.IsCancellationRequested) break; _state.Text = $"{done + 1} de {pics.Count}: {p.Name}";
            try
            {
                var jobs = (widths.Count == 0 ? [0] : widths).Select(w => (w, Edit(p, w))).ToList(); var (dir, f) = (Dir(p), Format(p)); var outs = await Task.Run(() =>
                {
                    Directory.CreateDirectory(dir); using var src = Images.Load(p.Bytes()); var list = new List<(string, long)>(); foreach (var (w, e) in jobs) { cts.Token.ThrowIfCancellationRequested(); using var r = Images.Apply(src, e, cts.Token); var data = Images.Encode(r, f, quality, ico); cts.Token.ThrowIfCancellationRequested(); var path = FileConvert.Free(Path.Combine(dir, Path.GetFileNameWithoutExtension(p.Name) + (w > 0 ? $"-{w}" : "") + "." + f), over, sources); var tmp = path + ".qdtmp"; try { File.WriteAllBytes(tmp, data); File.Move(tmp, path, over); } catch { File.Delete(tmp); throw; } list.Add((path, data.Length)); }
                    return list;
                }, cts.Token); before += p.Info.Bytes * outs.Count; after += outs.Sum(o => o.Item2); files += outs.Count; _last = outs[^1].Item1; p.Ok = true; p.Status = "Guardada: " + Path.GetFileName(_last);
            }
            catch (OperationCanceledException) { break; } catch (Exception e) when (Expected(e)) { p.Ok = false; p.Status = p.Name + ": " + e.Message; } done++; _bar.Value = done / (double)pics.Count; Marks();
        }
        _run = null; Busy(false); var bad = pics.Count(p => p.Status.Length > 0 && !p.Ok); if (files > 0) Hub.History.Add("image", pics.Count == 1 ? pics[0].Name : $"{pics.Count} imágenes", _last); var k = before == 0 ? 0 : 1 - after / (double)before; _state.Text = (cts.IsCancellationRequested ? "Cancelado. " : "") + (files == 1 ? "1 archivo guardado" : $"{files} archivos guardados") + (files > 0 ? $", {Bytes(after)} en total ({(k >= 0 ? $"{k:P0} menos" : $"{-k:P0} más")})" : "") + (bad > 0 ? $". {pics.First(p => p.Status.Length > 0 && !p.Ok).Status}{(bad > 1 ? $" y {bad - 1} más con errores" : "")}" : ".");
    }
    private async Task ExtractFrames()
    {
        if (_sel is not { } p || _run is not null) return; var cts = _run = new(); Busy(true); var name = Path.GetFileNameWithoutExtension(p.Name); var dir = FileConvert.Free(Path.Combine(Dir(p), name + "-fotogramas"), false, []); var n = 0; var total = p.Info.Frames; _state.Text = "Extrayendo fotogramas…";
        try { IProgress<double> bar = new Progress<double>(v => _bar.Value = v); await TryAsync(async () => await Task.Run(() => { Directory.CreateDirectory(dir); foreach (var b in Images.Frames(p.Bytes())) using (b) { cts.Token.ThrowIfCancellationRequested(); File.WriteAllBytes(Path.Combine(dir, $"{name}-{++n:000}.png"), Images.Encode(b, "png")); bar.Report(n / (double)total); } }, cts.Token)); } finally { _run = null; if (n > 0) _last = Path.Combine(dir, $"{name}-001.png"); Busy(false); _state.Text = $"{(cts.IsCancellationRequested ? "Cancelado. " : "")}{n} fotogramas en «{Path.GetFileName(dir)}»."; }
    }

    /// <summary>Original a la izquierda y resultado a la derecha de una línea que se arrastra. Rueda para ampliar, arrastrar para mover.</summary>
    private sealed class Viewer : FrameworkElement
    {
        private BitmapSource? _a, _b; private double _split = 0.5, _zoom = 1, _ratio; private Vector _pan; private Point _from; private int _drag = -1; private Rect _crop, _cropStart; private int _w, _h; public bool Cropping { get; private set; }
        public Viewer() { ClipToBounds = true; Focusable = true; FocusVisualStyle = null; AutomationProperties.SetName(this, "Comparación del original y el resultado. Flechas para mover la línea"); RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
        public void Show(BitmapSource? a, BitmapSource? b) { (_a, _b) = (a, b); InvalidateVisual(); } public void Fit() { _zoom = 1; _pan = new(); InvalidateVisual(); }
        public void StartCrop(BitmapSource s, int w, int h, Int32Rect? was) { _a = s; (_w, _h) = (w, h); Cropping = true; Fit(); _ratio = 0; _crop = was is { } r ? new(r.X / (double)w, r.Y / (double)h, r.Width / (double)w, r.Height / (double)h) : new(0.05, 0.05, 0.9, 0.9); InvalidateVisual(); }
        public Int32Rect EndCrop() { Cropping = false; int x = (int)Math.Round(_crop.X * _w), y = (int)Math.Round(_crop.Y * _h); return new(x, y, Math.Max(1, Math.Min(_w - x, (int)Math.Round(_crop.Width * _w))), Math.Max(1, Math.Min(_h - y, (int)Math.Round(_crop.Height * _h)))); }
        public void SetRatio(double r) { _ratio = r; if (!Cropping || r <= 0) return; double pw = _crop.Width * _w, ph = _crop.Height * _h; if (pw / ph > r) pw = ph * r; else ph = pw / r; _crop = new(_crop.X, _crop.Y, pw / _w, ph / _h); InvalidateVisual(); }
        private Rect Box() { if (_a is null) return default; var src = Cropping || _b is null ? _a : _b; var k = Math.Min((ActualWidth - 32) / src.PixelWidth, (ActualHeight - 32) / src.PixelHeight); if (k <= 0) return default; if (src.PixelWidth < 300 && src.PixelHeight < 300) k = Math.Min(k, 2); else k = Math.Min(k, 1); k *= _zoom; double w = src.PixelWidth * k, h = src.PixelHeight * k; return new((ActualWidth - w) / 2 + _pan.X, (ActualHeight - h) / 2 + _pan.Y, w, h); }
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); var r = Box(); if (r.Width <= 0) return; dc.DrawRectangle(Field2D.Checker, null, r); var accent = (Brush)FindResource("Accent");
            if (Cropping)
            {
                dc.DrawImage(_a, r); var c = new Rect(r.X + _crop.X * r.Width, r.Y + _crop.Y * r.Height, _crop.Width * r.Width, _crop.Height * r.Height); dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(r), new RectangleGeometry(c))); dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), c); var thin = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), 1); for (var i = 1; i < 3; i++) { dc.DrawLine(thin, new(c.X + c.Width * i / 3, c.Y), new(c.X + c.Width * i / 3, c.Bottom)); dc.DrawLine(thin, new(c.X, c.Y + c.Height * i / 3), new(c.Right, c.Y + c.Height * i / 3)); }
                foreach (var p in new[] { c.TopLeft, c.TopRight, c.BottomLeft, c.BottomRight }) dc.DrawEllipse(accent, new Pen(Brushes.White, 2), p, 7, 7); Label(dc, $"{Math.Round(_crop.Width * _w)} × {Math.Round(_crop.Height * _h)}", new(c.X + 8, c.Y + 8)); return;
            }
            var x = r.X + r.Width * _split; dc.PushClip(new RectangleGeometry(new(r.X, r.Y, Math.Max(0, x - r.X), r.Height))); dc.DrawImage(_a, r); dc.Pop(); dc.PushClip(new RectangleGeometry(new(x, r.Y, Math.Max(0, r.Right - x), r.Height))); if (_b is not null) dc.DrawImage(_b, r); dc.Pop();
            double top = Math.Max(0, r.Y), bottom = Math.Min(ActualHeight, r.Bottom), y = (top + bottom) / 2; dc.DrawLine(new Pen(Brushes.Black, 3), new(x, top), new(x, bottom)); dc.DrawLine(new Pen(Brushes.White, 1.5), new(x, top), new(x, bottom)); dc.DrawEllipse(accent, new Pen(Brushes.White, 2), new(x, y), 11, 11); if (x - r.X > 80) Label(dc, "Original", new(Math.Max(8, r.X + 8), top + 8)); if (r.Right - x > 90) Label(dc, "Resultado", new(Math.Min(ActualWidth, r.Right) - 78, top + 8));
        }
        private void Label(DrawingContext dc, string s, Point p) { var t = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip); dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), null, new(p.X, p.Y, t.Width + 14, t.Height + 6), 4, 4); dc.DrawText(t, new(p.X + 7, p.Y + 3)); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (Cropping || _a is null) return; e.Handled = true; var was = _zoom; _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.2 : 1 / 1.2), 1, 24); var m = e.GetPosition(this) - new Point(ActualWidth / 2, ActualHeight / 2); _pan = m - (m - _pan) * (_zoom / was); if (_zoom == 1) _pan = new(); InvalidateVisual(); }
        private int Hit(Point p) { var r = Box(); if (!Cropping) return Math.Abs(p.X - (r.X + r.Width * _split)) < 16 || _zoom == 1 ? 0 : 1; var c = new Rect(r.X + _crop.X * r.Width, r.Y + _crop.Y * r.Height, _crop.Width * r.Width, _crop.Height * r.Height); var corners = new[] { c.TopLeft, c.TopRight, c.BottomLeft, c.BottomRight }; for (var i = 0; i < 4; i++) if ((corners[i] - p).Length < 16) return 10 + i; return c.Contains(p) ? 20 : -1; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (_a is null) return; if (e.ClickCount == 2 && !Cropping) { Fit(); return; } _from = e.GetPosition(this); _drag = Hit(_from); _cropStart = _crop; if (_drag < 0) return; CaptureMouse(); Move(_from); }
        protected override void OnMouseMove(MouseEventArgs e) { var p = e.GetPosition(this); if (IsMouseCaptured) Move(p); else Cursor = _a is null ? null : Hit(p) switch { 0 => Cursors.SizeWE, 1 => Cursors.Hand, 10 or 13 => Cursors.SizeNWSE, 11 or 12 => Cursors.SizeNESW, 20 => Cursors.SizeAll, _ => null }; }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); _drag = -1; }
        protected override void OnKeyDown(KeyEventArgs e) { var d = e.Key switch { Key.Left => -0.02, Key.Right => 0.02, _ => 0 }; if (d == 0 || Cropping) return; e.Handled = true; _split = Math.Clamp(_split + d, 0, 1); InvalidateVisual(); }
        private void Move(Point p)
        {
            var r = Box(); if (r.Width <= 0) return; if (_drag == 0) _split = Math.Clamp((p.X - r.X) / r.Width, 0, 1); else if (_drag == 1) { _pan += p - _from; _from = p; }
            else if (_drag == 20) { var d = p - _from; _crop.X = Math.Clamp(_cropStart.X + d.X / r.Width, 0, 1 - _crop.Width); _crop.Y = Math.Clamp(_cropStart.Y + d.Y / r.Height, 0, 1 - _crop.Height); }
            else if (_drag >= 10)
            {
                var (left, top) = (_drag is 10 or 12, _drag is 10 or 11); double fx = left ? _cropStart.Right : _cropStart.X, fy = top ? _cropStart.Bottom : _cropStart.Y, x = Math.Clamp((p.X - r.X) / r.Width, 0, 1), y = Math.Clamp((p.Y - r.Y) / r.Height, 0, 1), w = Math.Max(0.01, left ? fx - x : x - fx), h = Math.Max(0.01, top ? fy - y : y - fy);
                if (_ratio > 0) { var k = _ratio * _h / _w; if (w / h > k) w = h * k; else h = w / k; } _crop = new(left ? Math.Max(0, fx - w) : fx, top ? Math.Max(0, fy - h) : fy, w, h);
            }
            InvalidateVisual();
        }
    }
}
