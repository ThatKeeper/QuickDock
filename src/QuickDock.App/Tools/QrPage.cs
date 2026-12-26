using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Tools;

public sealed class QrPrefs { public string Type { get; set; } = "url"; public string Dark { get; set; } = "#000000"; public string Light { get; set; } = "#FFFFFF"; public int Size { get; set; } = 800; public int Margin { get; set; } = 4; public int Level { get; set; } = 1; public bool Clear { get; set; } }

public sealed class QrPage : ToolPage
{
    private readonly QrPrefs _p = Hub.State.Get<QrPrefs>("qr"); private readonly Dictionary<string, Dictionary<string, string>> _values = []; private readonly StackPanel _fields = new(); private readonly Image _img = new() { Stretch = Stretch.Uniform, MaxWidth = 440, MaxHeight = 440 }; private readonly TextBlock _msg = Ui.Text("", "Muted"), _check = Ui.Text("", "Muted"); private readonly StackPanel _export; private byte[]? _png, _logo; private string _text = ""; private readonly Action _soon; private int _version; private readonly Border _paper;
    private readonly Grid _body = new(); private readonly WrapPanel _tabs, _types; private readonly StackPanel _found = new(); private readonly Image _cam = new() { MaxHeight = 320, Stretch = Stretch.Uniform }; private CameraReader? _camera; private readonly Button _camButton; private readonly TextBlock _readState = Ui.Text("", "Muted", new(0, 12, 0, 0));

    public QrPage() : base("qr")
    {
        _soon = Later(120, () => _ = Draw()); _tabs = Ui.Chips(["Crear", "Leer"], 0, i => { _body.Children[0].Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; _body.Children[1].Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; if (i == 0) _ = StopCamera(); }); _tabs.VerticalAlignment = VerticalAlignment.Center;
        _types = Ui.Chips(QrPayload.Types.Select(t => t.Name), Math.Max(0, QrPayload.Types.ToList().FindIndex(t => t.Id == _p.Type)), i => { _p.Type = QrPayload.Types[i].Id; Prefs(); Fields(); }); _export = Ui.Row(Ui.Button("Guardar PNG", () => { if (_png is { } d && PickSave("codigo-qr.png", "PNG|*.png") is { } f) Try(() => { File.WriteAllBytes(f, d); Saved(f); }); }), Ui.Button("Guardar SVG", () => { if (_text.Length > 0) SaveText("codigo-qr.svg", "SVG|*.svg", QrCode.Svg(QrCode.Matrix(_text, Level), _p.Margin, Dark, Light, _logo)); }), Ui.Button("Copiar imagen", () => { if (_png is { } d) { Hub.PublishImage(d); Remember(); } }, "Primary")); _export.HorizontalAlignment = HorizontalAlignment.Center;
        _paper = new Border { Child = _img, Background = Field2D.Checker, HorizontalAlignment = HorizontalAlignment.Center }; RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.HighQuality); AutomationProperties.SetName(_img, "Código QR"); _msg.TextAlignment = _check.TextAlignment = TextAlignment.Center;
        var left = new StackPanel { Margin = new(0, 0, 16, 0), Children = { _types, _fields, Ui.Rule(18, 6), Style() } }; var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(24, 0, 0, 0), Children = { _paper, _msg.Gap(0, 12), _check.Gap(0, 12, 0, 14), _export } };
        _body.Children.Add(new Grid { ColumnDefinitions = { new() { Width = new(5, GridUnitType.Star) }, new() { Width = new(6, GridUnitType.Star) } }, Children = { new ScrollViewer { Content = left, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, right.At(1) } });
        _camButton = Ui.Button("Usar la cámara", () => _ = Camera()); var drop = DropZone("Suelta una imagen con un código QR", "También puedes pegarla con Ctrl+V. QuickDock te enseña lo que contiene; nunca lo abre por su cuenta.", "\uED14", () => { if (PickFile(Images.OpenFilter) is { } f) _ = Read(() => File.ReadAllBytes(f)); }, f => _ = Read(() => File.ReadAllBytes(f[0]))); drop.MinHeight = 250;
        _body.Children.Add(new ScrollViewer { Visibility = Visibility.Collapsed, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { drop, Ui.Row(Ui.Button("Pegar imagen", Paste, null, "Ctrl+V"), _camButton).Gap(0, 12), _cam.Gap(0, 12), _readState, _found } } }); Content = new DockPanel { Children = { Head(_tabs), _body } }; Fields();
        PreviewKeyDown += (_, e) => { if (Ctrl(e, Key.V) && _body.Children[1].IsVisible) { e.Handled = true; Paste(); } }; Unloaded += (_, _) => _ = StopCamera();
    }
    public override void Enter(string? sub)
    {
        if (sub == "read-clip") { ((RadioButton)_tabs.Children[1]).IsChecked = true; Paste(); } else if (sub?.StartsWith("text:") == true) { _values["text"] = new() { ["text"] = sub[5..] }; ((RadioButton)_tabs.Children[0]).IsChecked = true; if (_p.Type == "text") Fields(); else ((RadioButton)_types.Children[0]).IsChecked = true; }
    }
    public override async Task<bool> LeaveAsync() { await StopCamera(); return true; }
    private void Prefs() => Hub.State.Set("qr", _p);
    private Rgba Dark => ColorMath.Parse(_p.Dark) ?? new(0, 0, 0); private Rgba Light => _p.Clear ? new(255, 255, 255, 0) : ColorMath.Parse(_p.Light) ?? new(255, 255, 255);
    /// <summary>Un logo tapa parte del código: solo la corrección más alta lo compensa.</summary>
    private QrLevel Level => _logo is not null ? QrLevel.H : (QrLevel)_p.Level;

    // ── Crear ─────────────────────────────────────────────────────────────
    private void Fields()
    {
        _fields.Children.Clear(); var t = QrPayload.Types.First(x => x.Id == _p.Type); if (!_values.TryGetValue(t.Id, out var v)) _values[t.Id] = v = [];
        foreach (var (id, label, hint) in t.Fields)
        {
            if (hint.Contains('|')) { var o = hint.Split('|'); v.TryAdd(id, o[0]); _fields.Children.Add(Ui.Field(label, Ui.Combo(o, Array.IndexOf(o, v[id]), i => { v[id] = o[i]; _soon(); }))); continue; }
            var x = new TextBox { Text = v.GetValueOrDefault(id, ""), Tag = hint }; if (id is "text" or "body" or "message" or "notes") { x.Res(StyleProperty, "Area"); x.Height = 90; } x.TextChanged += (_, _) => { v[id] = x.Text; _soon(); }; _fields.Children.Add(Ui.Field(label, x));
        }
        _ = Draw(); if (IsLoaded) Motion.Cascade(_fields, y: 14, spread: 0.3);
    }
    private new FrameworkElement Style()
    {
        FrameworkElement Color(string label, string value, Action<string> set) { var t = new TextBox { Text = value }.Res(FontFamilyProperty, "Mono"); t.TextChanged += (_, _) => { if (ColorMath.Parse(t.Text) is { } c) { set(c.Hex); Prefs(); _soon(); } }; AutomationProperties.SetName(t, label); var f = Ui.Stack(Ui.Text(label, "FieldLabel"), new DockPanel { Children = { Ui.Button("\uEF3C", () => Hub.Eyedropper.Pick(c => t.Text = c.Hex), "IconButton", "Capturar de la pantalla").Dock(Dock.Right), t } }); return f; }
        TextBox Num(int v, int min, int max, Action<int> set) { var t = new TextBox { Text = v.ToString() }; t.TextChanged += (_, _) => { if (int.TryParse(t.Text, out var n) && n >= min && n <= max) { set(n); Prefs(); _soon(); } }; return t; } static Grid Two(UIElement a, UIElement b) => new() { ColumnDefinitions = { new(), new() { Width = new(12) }, new() }, Children = { a, b.At(2) } };
        var logo = Ui.Button("Añadir un logo", () => { }); logo.HorizontalAlignment = HorizontalAlignment.Left; logo.Margin = new(0, 14, 0, 0); logo.Click += async (_, _) => { if (_logo is not null) _logo = null; else if (PickFile(Images.OpenFilter) is { } f) await TryAsync(async () => _logo = await Task.Run(() => { using var b = Images.Load(File.ReadAllBytes(f)); using var s = Images.Apply(b, new() { Width = 400, Height = 400, OnlyShrink = true }); return Images.Encode(s, "png"); })); logo.Content = _logo is null ? "Añadir un logo" : "Quitar el logo"; _ = Draw(); };
        return Ui.Stack(Two(Color("Color del código", _p.Dark, v => _p.Dark = v), Color("Color del fondo", _p.Light, v => _p.Light = v)), Ui.Check("Fondo transparente", _p.Clear, v => { _p.Clear = v; Prefs(); _soon(); }).Gap(0, 10), Two(Ui.Field("Tamaño (px)", Num(_p.Size, 64, 4000, v => _p.Size = v)), Ui.Field("Margen (cuadros)", Num(_p.Margin, 0, 20, v => _p.Margin = v))), Ui.Field("Corrección de errores", Ui.Combo(["Baja (7 %)", "Media (15 %)", "Alta (25 %)", "Máxima (30 %)"], _p.Level, i => { _p.Level = i; Prefs(); _soon(); }), "Más corrección aguanta mejor manchas y logos, con un código más denso."), logo);
    }
    private async Task Draw()
    {
        var v = ++_version; string text; try { text = QrPayload.Build(_p.Type, _values[_p.Type]); } catch (FormatException e) { _text = ""; _png = null; _img.Source = null; _paper.Visibility = _export.Visibility = Visibility.Collapsed; _check.Text = ""; _msg.Text = _values[_p.Type].Values.All(string.IsNullOrWhiteSpace) ? "Rellena los datos y el código aparecerá aquí." : e.Message + "."; return; }
        var (size, margin, dark, light, logo, level) = (_p.Size, _p.Margin, Dark, Light, _logo, Level); byte[]? png = null; List<string> read = []; var error = "";
        await Task.Run(() => { try { png = Images.DrawQr(QrCode.Matrix(text, level), size, margin, dark, light, logo); read = Images.ReadQr(png); } catch (Exception e) when (Expected(e)) { error = e.Message; } }); if (v != _version) return;
        _png = png; _text = png is null ? "" : text; _paper.Visibility = _export.Visibility = png is null ? Visibility.Collapsed : Visibility.Visible; _msg.Text = error; if (png is null) { _check.Text = ""; return; } _img.Source = ClipVm.Load(png);
        // Se vuelve a leer lo dibujado: es la única forma de saber que los colores y el logo no lo han estropeado
        var ok = read.Contains(text); var weak = !_p.Clear && ColorMath.Contrast(dark, light) < 3; _check.Text = !ok ? "No se puede leer con estos colores, margen o logo. Aumenta el contraste." : weak ? "Se lee, pero con poco contraste: algunas cámaras fallarán." : margin < 4 ? "Comprobado: se lee. Con menos de 4 cuadros de margen, algunos lectores fallan." : _p.Clear ? "Comprobado sobre blanco. Sobre un fondo oscuro puede no leerse." : "Comprobado: se lee bien."; _check.Res(TextBlock.ForegroundProperty, !ok ? "Danger" : weak || margin < 4 ? "Muted" : "Good");
    }
    /// <summary>Una red Wi-Fi lleva su contraseña: no entra en el historial.</summary>
    private void Remember() { if (_p.Type != "wifi") Hub.History.Add("qr", QrPayload.Types.First(t => t.Id == _p.Type).Name, _text); }

    // ── Leer ──────────────────────────────────────────────────────────────
    private void Paste() { var f = Hub.Clipboard.GetFiles().FirstOrDefault(Images.IsImage); if (f is not null) _ = Read(() => File.ReadAllBytes(f)); else if (Hub.Clipboard.GetImage() is { } png) _ = Read(() => png); else { _found.Children.Clear(); _readState.Text = "El portapapeles no tiene ninguna imagen. Haz una captura con Win+Mayús+S y vuelve a intentarlo."; } }
    private async Task Read(Func<byte[]> get) { _readState.Text = "Leyendo…"; _found.Children.Clear(); List<string> r = []; if (!await TryAsync(async () => r = await Task.Run(() => Images.ReadQr(get())))) { _readState.Text = ""; return; } _readState.Text = r.Count == 0 ? "No encuentro ningún código en esa imagen. Prueba con una más nítida o recortada." : ""; foreach (var t in r) Show(t); }
    private void Show(string t)
    {
        var kind = QrPayload.Describe(t); if (!t.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase)) Hub.History.Add("qr", "Leído: " + kind, t); var text = new TextBox { Text = t, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }.Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(text, "Contenido del código"); var row = Ui.Row(Ui.Button("Copiar", () => Hub.Publish(t, secret: t.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase)), "Primary")); if (Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") row.Children.Add(Ui.Button("Abrir…", () => _ = Open(u!)).Gap(8));
        var card = Ui.Card(Ui.Stack(Ui.Text(kind, "Heading", new(0, 0, 0, 8)), text, row.Gap(0, 10))); card.Margin = new(0, 12, 0, 0); _found.Children.Add(card); Motion.In(card, y: 14, ms: 320);
    }
    /// <summary>Un QR puede llevar a cualquier sitio: se enseña la dirección completa y se abre solo si se confirma.</summary>
    private static async Task Open(Uri u)
    {
        var odd = u.Scheme == "http" ? "\n\nNo usa conexión segura (http)." : ""; if (u.IdnHost != u.Host) odd += $"\n\nEl nombre lleva caracteres especiales; su forma real es {u.IdnHost}."; if (u.UserInfo.Length > 0) odd += $"\n\nCuidado: lo que va antes de la @ no es el sitio. Lleva a {u.Host}.";
        if (await ConfirmWindow.AskAsync($"¿Abrir {u.Host}?", u.AbsoluteUri + odd, "Abrir en el navegador")) Safe.Open(Hub, u.AbsoluteUri);
    }

    private async Task Camera()
    {
        if (_camera is not null) { await StopCamera(); return; } _camButton.IsEnabled = false; var names = await Task.Run(CameraReader.Names); _camButton.IsEnabled = true; if (names.Count == 0) { _readState.Text = "Windows no encuentra ninguna cámara. Usa una imagen o una captura."; return; }
        var cam = _camera = new(); cam.Frame += f => Dispatcher.BeginInvoke(() => { if (_camera == cam) _cam.Source = f; }); cam.Found += t => Dispatcher.BeginInvoke(async () => { if (_camera != cam) return; await StopCamera(); _found.Children.Clear(); Show(t); }); _camButton.Content = "Apagar la cámara"; _readState.Text = "Acerca el código a la cámara. La imagen no sale de tu equipo.";
        try { await cam.StartAsync(0); } catch (Exception e) when (e is not OutOfMemoryException) { await StopCamera(); _readState.Text = "No se pudo usar la cámara. Puede estar ocupada o bloqueada en Configuración de Windows > Privacidad. " + e.Message; }
    }
    private async Task StopCamera() { if (_camera is not { } c) return; _camera = null; _cam.Source = null; _camButton.Content = "Usar la cámara"; _readState.Text = ""; try { await c.DisposeAsync(); } catch (Exception e) when (e is not OutOfMemoryException) { Services.Hub.LogError(e); } }
}
