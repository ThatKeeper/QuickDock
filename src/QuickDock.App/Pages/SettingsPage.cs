using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Themes;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using ThemeMode = QuickDock.Core.Models.ThemeMode;
using QuickDock.Core.Storage;
using QuickDock.App.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Pages;

public sealed class SettingsPage : Page
{
    private static readonly string[] Tabs = ["General", "Atajos", "Apariencia", "Portapapeles", "Privacidad", "Expansión", "Perfil", "Datos"];
    private readonly WrapPanel _tabs = new() { Margin = new(0, 0, 0, 14) };
    private readonly ScrollViewer _body = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private AppSettings S => Hub.Settings;
    private StackPanel _p = new();

    public SettingsPage()
    {
        foreach (var t in Tabs) { var r = new RadioButton { Content = t, GroupName = "Settings", FontSize = 13 }.Res(StyleProperty, "Chip"); r.Checked += (_, _) => Show(t); _tabs.Children.Add(r); }
        var h = Header("Configuración"); DockPanel.SetDock(h, Dock.Top); DockPanel.SetDock(_tabs, Dock.Top);
        Content = new DockPanel { Children = { h, _tabs, _body } };
    }
    public override void Enter(string? sub)
    {
        var i = Array.IndexOf(Tabs, sub); var cur = _tabs.Children.Cast<RadioButton>().ToList().FindIndex(r => r.IsChecked == true);
        if (i < 0) i = Math.Max(0, cur);
        if (i == cur) Show(Tabs[i]); else ((RadioButton)_tabs.Children[i]).IsChecked = true;
    }

    private int _shown = -1;
    private void Show(string tab)
    {
        _p = new StackPanel { MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left, Width = 680, Margin = new(0, 0, 12, 20) };
        switch (tab)
        {
            case "General": General(); break; case "Atajos": Hotkeys(); break; case "Apariencia": Look(); break; case "Portapapeles": Clipboard(); break;
            case "Privacidad": Privacy(); break; case "Expansión": Expand(); break; case "Perfil": Profile(); break; case "Datos": Data(); break;
        }
        _body.Content = _p; _body.ScrollToTop();
        var i = Array.IndexOf(Tabs, tab); var was = _shown; _shown = i;
        if (was >= 0 && was != i) Motion.Cascade(_body, x: i > was ? 40 : -40, y: 0, spread: 0.35);
    }

    // Una fila: qué es a la izquierda, control a la derecha
    private void Row(string title, string? help, FrameworkElement control)
    {
        AutomationProperties.SetName(control, title); if (help is not null) AutomationProperties.SetHelpText(control, help);
        control.VerticalAlignment = VerticalAlignment.Center; control.Margin = new(24, 0, 0, 0); DockPanel.SetDock(control, Dock.Right);
        var t = Ui.Stack(Ui.Text(title)); if (help is not null) t.Children.Add(Ui.Text(help, "Muted", new(0, 2, 0, 0)));
        t.VerticalAlignment = VerticalAlignment.Center;
        _p.Children.Add(new DockPanel { Margin = new(0, 11, 0, 11), Children = { control, t } }); _p.Children.Add(Ui.Rule());
    }
    private void Head(string t) => _p.Children.Add(Ui.Text(t, "Heading", new(0, _p.Children.Count > 0 ? 24 : 4, 0, 4)));
    private void Switch(string title, string? help, bool value, Action<bool> set, bool rebind = false)
    {
        var c = new CheckBox { IsChecked = value }; c.Click += (_, _) => { set(c.IsChecked == true); Hub.SaveSettings(rebind); }; Row(title, help, c);
    }
    private void Choice<T>(string title, string? help, T value, Action<T> set, params (string, T)[] options)
    {
        var c = new ComboBox { Width = 210, ItemsSource = options.Select(o => o.Item1).ToList(), SelectedIndex = Array.FindIndex(options, o => Equals(o.Item2, value)) };
        c.SelectionChanged += (_, _) => { set(options[c.SelectedIndex].Item2); Hub.SaveSettings(); }; Row(title, help, c);
    }
    private void Slide(string title, string? help, double value, double min, double max, double step, Func<double, string> show, Action<double> set)
    {
        var l = Ui.Text(show(value), "Muted"); l.Width = 48; l.TextAlignment = TextAlignment.Right; l.VerticalAlignment = VerticalAlignment.Center;
        var s = new Slider { Width = 160, Minimum = min, Maximum = max, Value = value, SmallChange = step, LargeChange = step * 2, TickFrequency = step, IsSnapToTickEnabled = true };
        AutomationProperties.SetName(s, title);
        s.ValueChanged += (_, _) => { l.Text = show(s.Value); set(s.Value); Hub.SaveSettings(); };
        Row(title, help, Ui.Row(s, l));
    }
    private void Number(string title, string? help, int value, int min, int max, Action<int> set)
    {
        var t = new TextBox { Text = value.ToString(), Width = 90, TextAlignment = TextAlignment.Right };
        t.LostKeyboardFocus += (_, _) => { if (int.TryParse(t.Text, out var v)) { v = Math.Clamp(v, min, max); set(v); Hub.SaveSettings(); } else v = value; t.Text = v.ToString(); };
        Row(title, help, t);
    }
    private void ListBox(string title, string help, List<string> list, bool rebind = false)
    {
        var t = new TextBox { Text = string.Join("\n", list), Height = 110 }.Res(StyleProperty, "Area");
        t.LostKeyboardFocus += (_, _) => { var v = TriggerEditor.List(t.Text); if (v.SequenceEqual(list)) return; list.Clear(); list.AddRange(v); Hub.SaveSettings(rebind); };
        _p.Children.Add(Ui.Field(title, t, help));
    }

    private void General()
    {
        var auto = new CheckBox { IsChecked = Autostart.Enabled }; auto.Click += (_, _) => Autostart.Enabled = auto.IsChecked == true; Row("Iniciar con Windows", "Arranca en la bandeja, sin abrir ventanas.", auto);
        Switch("Seguir en la bandeja al cerrar la ventana", "Si lo desactivas, cerrar la ventana sale de QuickDock.", S.CloseToTray, v => S.CloseToTray = v);
        Choice("Dónde aparecen los paneles", "Si la app no indica dónde está el cursor de texto, se usa el ratón.", S.Position, v => S.Position = v, ("Junto al cursor de texto", PanelPosition.Caret), ("Junto al ratón", PanelPosition.Mouse), ("En el centro", PanelPosition.Center), ("Donde los dejé", PanelPosition.Last));
        Switch("Ocultar los paneles al perder el foco", null, S.CloseOnFocusLoss, v => S.CloseOnFocusLoss = v);
        Switch("Modo desarrollador", "Añade conversores de código y snippets de programación.", S.DeveloperMode, v =>
        {
            S.DeveloperMode = v;
            if (!v || S.DevSnippetsSeeded) return;
            S.DevSnippetsSeeded = true;
            var used = Hub.Snippets.All().Select(x => x.Trigger).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var x in Seeds.DeveloperSnippets().Where(x => !used.Contains(x.Trigger))) Hub.Snippets.Save(x);
            Hub.Toast("Snippets de código añadidos en la categoría Código");
        });
        Head("Módulos");
        Switch("Registro del portapapeles", null, S.ClipboardEnabled, v => S.ClipboardEnabled = v);
        Switch("Expansión de texto", "Al desactivarla, QuickDock deja de escuchar el teclado.", S.ExpansionEnabled, v => S.ExpansionEnabled = v, true);
        Switch("Estadísticas de uso", "Solo recuentos diarios, guardados en este equipo.", S.StatsEnabled, v => S.StatsEnabled = v);
    }

    private void Hotkeys()
    {
        var tools = Toolbox.All.Select(t => ("module:" + t.Id, t.Name, "")).Concat(Toolbox.Actions.Where(a => a.Hotkey).Select(a => ("action:" + a.Id, a.Name, ""))).ToArray();
        foreach (var (id, name, help) in new[] { ("clipboard", "Abrir el portapapeles", ""), ("launcher", "Abrir el lanzador", ""), ("launcherAlt", "Lanzador, atajo de reserva", "Solo se usa si el principal está ocupado."), ("insert", "Insertar plantilla o snippet", ""), ("tools", "Transformar la selección", ""), ("newSnippet", "Crear snippet con la selección", ""), ("pasteQueue", "Pegar el siguiente de la cola", ""), ("undo", "Deshacer la última expansión", "") }.Concat(tools))
        {
            if (id == tools[0].Item1) { Head("Herramientas"); _p.Children.Add(Ui.Text("Sin asignar de entrada. En un teclado español, Ctrl+Alt equivale a AltGr: mejor añade Shift o usa Win.", "Muted", new(0, 2, 0, 4))); }
            var st = Hub.HotkeyStates.TryGetValue(id, out var x) ? x : HotkeyState.Empty;
            var msg = st switch { HotkeyState.Taken => "Ocupado por otra aplicación. Elige otra combinación o cierra esa app.", HotkeyState.Duplicate => "Ya lo usa otra función de QuickDock.", HotkeyState.Invalid => "Necesita Ctrl, Alt o Win.", _ => help };
            var b = new HotkeyBox { Text = S.Hotkeys.GetValueOrDefault(id, "") };
            b.GotKeyboardFocus += (_, _) => Hub.SuspendHotkeys();
            b.LostKeyboardFocus += (_, _) => { Hub.ResumeHotkeys(); Dispatcher.BeginInvoke(() => { if (IsVisible && _body.Content == _p && Keyboard() is not HotkeyBox) Show("Atajos"); }); };
            b.Changed += v => { S.Hotkeys[id] = v; Hub.SaveSettings(); };
            Row(name, msg.Length > 0 ? msg : null, b);
            if (st is HotkeyState.Taken or HotkeyState.Duplicate or HotkeyState.Invalid && _p.Children[^2] is DockPanel d && d.Children[1] is StackPanel sp && sp.Children.Count > 1) ((TextBlock)sp.Children[1]).SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        }
        var r = Ui.Button("Restaurar atajos iniciales", () => { S.Hotkeys = AppSettings.DefaultHotkeys(); Hub.SaveSettings(true); Show("Atajos"); }); r.HorizontalAlignment = HorizontalAlignment.Left; r.Margin = new(0, 16, 0, 0); _p.Children.Add(r);
        static object? Keyboard() => System.Windows.Input.Keyboard.FocusedElement;
    }

    private void Look()
    {
        // Muestra viva: usa los mismos recursos que el panel real
        var sample = new StackPanel { Margin = new(8) };
        var now = DateTime.Now;
        foreach (var (c, i) in new[] { new Clip { Kind = ClipKind.Url, Text = "https://learn.microsoft.com/windows", SourceApp = "msedge", CreatedAt = now }, new Clip { Kind = ClipKind.Text, Text = "Nos vemos el jueves a las diez.", SourceApp = "OUTLOOK", CreatedAt = now.AddMinutes(-4), Favorite = true }, new Clip { Kind = ClipKind.Color, Text = S.Accent, SourceApp = "figma", CreatedAt = now.AddMinutes(-9) } }.Select((c, i) => (c, i)))
            sample.Children.Add(new Border { Padding = new(10, 8, 10, 8), Child = new ContentPresenter { Content = new ClipVm(c, _ => null) { Quick = $"Alt+{i + 1}" } } }.Res(Border.CornerRadiusProperty, "RadiusSmall").Res(Border.BackgroundProperty, i == 0 ? "AccentSoft" : "PanelBg"));
        var box = new Border { Child = sample, BorderThickness = new(1), Margin = new(0, 4, 0, 14), Focusable = false }.Res(Border.BackgroundProperty, "PanelBg").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Radius");
        AutomationProperties.SetName(box, "Vista previa"); _p.Children.Add(box);

        Choice("Tema", null, S.Theme, v => S.Theme = v, ("Oscuro", ThemeMode.Dark), ("Claro", ThemeMode.Light), ("Como Windows", ThemeMode.System));
        var hex = new TextBox { Text = S.Accent, Width = 86 }.Res(FontFamilyProperty, "Mono"); AutomationProperties.SetName(hex, "Color de acento en hexadecimal");
        hex.TextChanged += (_, _) => { if (hex.Text.Length == 7 && ThemeManager.TryColor(hex.Text) is not null) { S.Accent = hex.Text; Hub.SaveSettings(); } };
        var sw = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (n, h) in ThemeManager.Accents)
        {
            var b = Ui.Button("", () => hex.Text = h, "Quiet", n); b.Content = new Border { Width = 20, Height = 20, CornerRadius = new(10), Background = new SolidColorBrush(ThemeManager.TryColor(h)!.Value) }; b.Padding = new(5); AutomationProperties.SetName(b, $"Acento {n}"); sw.Children.Add(b);
        }
        sw.Children.Add(hex); hex.Margin = new(8, 0, 0, 0);
        Row("Color de acento", "Se ajusta solo si no se lee bien sobre el fondo.", sw);
        Switch("Transparencia", WindowChromeHelper.SupportsAcrylic ? "Material acrílico en los paneles flotantes." : "Necesita Windows 11 22H2. Aquí los paneles son opacos.", S.Transparency, v => S.Transparency = v);
        Slide("Opacidad de los paneles", null, S.Opacity, 40, 100, 2, v => $"{v:0} %", v => S.Opacity = (int)v);
        Slide("Redondeo de los controles", null, S.Radius, 0, 14, 1, v => $"{v:0} px", v => S.Radius = (int)v);
        Choice("Esquinas de las ventanas", WindowChromeHelper.SupportsCorners ? "Las dibuja Windows y solo admite estos tres tamaños." : "Solo en Windows 11.", S.Corner, v => S.Corner = v, ("Redondas", WindowCorner.Round), ("Pequeñas", WindowCorner.Small), ("Rectas", WindowCorner.Square));
        Slide("Tamaño de la interfaz", null, S.Scale * 100, 85, 135, 5, v => $"{v:0} %", v => S.Scale = v / 100);
        Choice("Animaciones", "Si Windows las tiene desactivadas, aquí tampoco se muestran.", S.Animations, v => S.Animations = v, ("Completas", AnimationLevel.Full), ("Reducidas", AnimationLevel.Reduced), ("Ninguna", AnimationLevel.None));
    }

    private void Clipboard()
    {
        Number("Elementos que se conservan", "Los más antiguos se borran. No cuentan favoritos, fijados, carpetas ni secuencias.", S.MaxClips, 20, 20000, v => { S.MaxClips = v; Hub.Cleanup(); });
        Number("Días que se conservan", "0 para no caducar.", S.MaxDays, 0, 3650, v => { S.MaxDays = v; Hub.Cleanup(); });
        Number("Tamaño máximo de imagen (MB)", null, S.MaxImageMb, 1, 100, v => S.MaxImageMb = v);
        Switch("Guardar imágenes y capturas", null, S.CaptureImages, v => S.CaptureImages = v);
        Switch("Guardar archivos copiados", "Solo las rutas, no los archivos.", S.CaptureFiles, v => S.CaptureFiles = v);
        Switch("Conservar el formato del texto", "Negritas, enlaces y tablas, para pegarlos igual.", S.CaptureRich, v => S.CaptureRich = v);
        Switch("Agrupar similares", "Junta textos que solo cambian en espacios, tildes, mayúsculas o puntuación.", S.GroupSimilar, v => S.GroupSimilar = v);
        Switch("Sugerir según la app activa", "Sube lo que sueles pegar en ella. Solo cuenta pegados, no lee la ventana.", S.ContextSuggestions, v => S.ContextSuggestions = v);
        Choice("Al unir varios elementos, separarlos con", null, S.JoinSeparator, v => S.JoinSeparator = v, ("Salto de línea", "\\n"), ("Línea en blanco", "\\n\\n"), ("Espacio", " "), ("Coma", ", "), ("Tabulador", "\\t"), ("Nada", ""));
    }

    private void Privacy()
    {
        Choice("Si parece una contraseña o una clave", "Detecta claves privadas, tokens, tarjetas y contraseñas probables. Puede equivocarse.", S.Sensitive, v => S.Sensitive = v, ("No guardarlo y avisar", SensitivePolicy.Skip), ("Guardarlo cifrado un rato", SensitivePolicy.Encrypt), ("Guardarlo normal", SensitivePolicy.Allow));
        Number("Minutos que dura lo sensible", "0 para no caducar.", S.SensitiveMinutes, 0, 10080, v => S.SensitiveMinutes = v);
        ListBox("Apps que nunca se registran", "Una por línea, con el nombre de su ejecutable. Los gestores que marcan sus copias como privadas ya se respetan sin añadirlos.", S.ExcludedApps);
        ListBox("Ventanas que nunca se registran", "Una por línea. Basta con que el título contenga ese texto.", S.ExcludedTitles);
        Head("Borrar");
        var a = Ui.Button("Vaciar historial", async () => { if (await ConfirmWindow.AskAsync("¿Vaciar el historial?", "Se conservan favoritos, fijados, carpetas y secuencias.", "Vaciar")) Hub.Toast($"{Hub.Clips.Clear(true)} elementos borrados"); });
        var b = Ui.Button("Borrarlo todo", async () => { if (await ConfirmWindow.AskAsync("¿Borrar absolutamente todo el historial?", "También favoritos, fijados, lo guardado en carpetas y las secuencias. No se puede deshacer.", "Borrar todo")) Hub.Toast($"{Hub.Clips.Clear(false)} elementos borrados"); });
        var r = Ui.Row(a, b); r.Margin = new(0, 8, 0, 0); _p.Children.Add(r);
        _p.Children.Add(Ui.Text("QuickDock no se conecta a Internet. Todo queda en tu equipo.", "Muted", new(0, 16, 0, 0)));
    }

    private void Expand()
    {
        Switch("Retroceso deshace la expansión", "Si lo pulsas justo después, recuperas lo que escribiste.", S.BackspaceUndo, v => S.BackspaceUndo = v);
        Number("Escribir en vez de pegar hasta (caracteres)", "Los textos más largos o con varias líneas se pegan, que es más rápido y no envía mensajes a medias.", S.TypeLimit, 0, 500, v => S.TypeLimit = v);
        Switch("Devolver el portapapeles a su estado", "Tras pegar un snippet, recuperas lo que habías copiado.", S.RestoreClipboard, v => S.RestoreClipboard = v);
        ListBox("Apps donde nunca se expande", "Una por línea. Los campos de contraseña se respetan siempre que la app los identifique.", S.ExpansionExcludedApps, true);
    }

    private void Profile()
    {
        _p.Children.Add(Ui.Text("Los usan los snippets como mail:, tel: y firma:. Si dejas uno vacío, QuickDock te lo pedirá la primera vez.", "Muted"));
        foreach (var (k, label) in TemplateEngine.ProfileFields)
        {
            var t = new TextBox { Text = S.Profile.GetValueOrDefault(k, "") };
            if (k is "firma" or "mi_direccion") { t.AcceptsReturn = true; t.MinHeight = 60; t.VerticalContentAlignment = VerticalAlignment.Top; }
            t.TextChanged += (_, _) => { S.Profile[k] = t.Text.ReplaceLineEndings("\n"); Hub.SaveSettings(); };
            _p.Children.Add(Ui.Field(label, t));
        }
        Head("Variables propias"); _p.Children.Add(Ui.Text("Escribe {nombre} en un snippet o una plantilla y se sustituirá por su valor sin preguntarte.", "Muted", new(0, 0, 0, 10))); _p.Children.Add(OwnVariables());
    }

    /// <summary>Se usan como {nombre} en snippets y plantillas, y no se vuelven a preguntar.</summary>
    private StackPanel OwnVariables()
    {
        var p = new StackPanel();
        void Draw()
        {
            p.Children.Clear();
            foreach (var k in S.Profile.Keys.Where(k => !TemplateEngine.ProfileFields.ContainsKey(k)).Order().ToList())
            {
                var name = new TextBox { Text = k, Width = 170, Margin = new(0, 0, 6, 0) }.Res(FontFamilyProperty, "Mono"); var value = new TextBox { Text = S.Profile[k], Margin = new(0, 0, 6, 0) }; var key = k;
                AutomationProperties.SetName(name, "Nombre de la variable"); AutomationProperties.SetName(value, "Valor de " + k);
                value.TextChanged += (_, _) => { S.Profile[key] = value.Text; Hub.SaveSettings(); };
                name.LostKeyboardFocus += (_, _) =>
                {
                    var n = new string([.. name.Text.Trim().ToLowerInvariant().Replace(' ', '_').Where(c => char.IsLetterOrDigit(c) || c == '_')]);
                    if (n == key) { name.Text = key; return; }
                    if (n.Length == 0 || S.Profile.ContainsKey(n) || TemplateEngine.Fields("{" + n + "}", new Dictionary<string, string>()).Count == 0) { Hub.Toast("Ese nombre está vacío, repetido o reservado"); name.Text = key; return; }
                    S.Profile.Remove(key, out var v); S.Profile[n] = v ?? ""; key = n; name.Text = n; Hub.SaveSettings();
                };
                var del = Ui.Button("\uE711", () => { S.Profile.Remove(key); Hub.SaveSettings(); Draw(); }, "IconButton", "Quitar"); DockPanel.SetDock(del, Dock.Right);
                p.Children.Add(new DockPanel { Margin = new(0, 0, 0, 6), Children = { del, name, value } });
            }
            var add = Ui.Button("Añadir variable", () => { var i = 1; while (S.Profile.ContainsKey("variable" + i)) i++; S.Profile["variable" + i] = ""; Hub.SaveSettings(); Draw(); }); add.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(add);
        }
        Draw(); return p;
    }

    private void Data()
    {
        Row("Exportar", "Snippets, plantillas, automatizaciones y configuración en un archivo JSON. No incluye el historial.", Ui.Button("Exportar…", Transfer.Export));
        Row("Importar", "Añade lo que falte. Si algo ya existe, eliges si omitirlo, reemplazarlo, combinarlo o conservar ambos.", Ui.Button("Importar…", () => _ = Transfer.ImportAsync()));
        Row("Carpeta de datos", Services.Hub.DataDir, Ui.Button("Abrir", () => Shell.Open(Services.Hub.DataDir)));
        Row("Restaurar configuración", "Vuelve a los ajustes iniciales. Conserva tus datos personales, snippets e historial.", Ui.Button("Restaurar…", async () => { if (await ConfirmWindow.AskAsync("¿Restaurar la configuración?", "Se pierden tus atajos, exclusiones y apariencia.", "Restaurar")) { Hub.ReplaceSettings(new AppSettings { DevSnippetsSeeded = S.DevSnippetsSeeded }); Show("Datos"); } }));
        _p.Children.Add(Ui.Text($"QuickDock {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}", "Muted", new(0, 16, 0, 0)));
    }
}
