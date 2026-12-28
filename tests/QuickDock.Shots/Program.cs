// Captura todas las pantallas fuera del escritorio, sin robar el foco. Datos temporales; no registra ni escucha nada.
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickDock.App;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.App.Themes;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

static class P
{
    [STAThread]
    static void Main(string[] args)
    {
        var o = Directory.CreateDirectory(args[0]).FullName;
        var dir = Directory.CreateTempSubdirectory("qd-shots").FullName;
        // Datos inofensivos para medir la app publicada: ni escucha, ni registra, ni ocupa atajos
        if (args.Contains("--datos")) { using var q = new Database(Path.Combine(o, "quickdock.db")); foreach (var x in Seeds.Snippets()) new SnippetRepository(q).Save(x); new SettingsStore(q).Save(new() { FirstRunDone = true, ClipboardEnabled = false, ExpansionEnabled = false, FileSearchEnabled = false, Hotkeys = AppSettings.DefaultHotkeys().Keys.ToDictionary(k => k, _ => "") }); return; }
        Environment.SetEnvironmentVariable("QUICKDOCK_DATA_DIR", dir);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = new QuietApp(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; app.Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/QuickDock;component/Themes/Theme.xaml") });
        using (var db = new Database(Path.Combine(dir, "quickdock.db")))
        {
            var sn = new SnippetRepository(db); foreach (var s in Seeds.Snippets()) sn.Save(s); var au = new AutomationRepository(db); foreach (var a in Seeds.Automations()) au.Save(a);
            foreach (var s in sn.All().Take(6)) for (var i = 0; i < s.Name.Length % 5 + 1; i++) sn.RecordUse(s.Id);
            au.Log(au.All()[1], true, "2 acciones", 240); au.Log(au.All()[0], false, "Paso 1: No hay texto seleccionado.", 510);
            var st = new StatsRepository(db); var r = new Random(4);
            for (var d = 0; d < 200; d++) { for (var i = r.Next(3, 28); i > 0; i--) st.Record(Metrics.Copy, "", 0, DateTime.Today.AddDays(-d)); for (var i = r.Next(0, 8); i > 0; i--) { st.Record(Metrics.Snippet, i % 2 == 0 ? "firma:" : "correo:", 90, DateTime.Today.AddDays(-d)); st.Record(Metrics.Paste, "", 0, DateTime.Today.AddDays(-d)); } if (d % 3 == 0) st.Record(Metrics.Tool, "Formatear JSON", 0, DateTime.Today.AddDays(-d)); }
            new SettingsStore(db).Save(new() { FirstRunDone = true, ClipboardEnabled = false, ExpansionEnabled = false, Hotkeys = AppSettings.DefaultHotkeys(), CloseOnFocusLoss = false, Animations = AnimationLevel.None, Transparency = false });
        }
        if (!args.Contains("--herramientas")) using (var db = new Database(Path.Combine(dir, "ejemplo.db")))
        {
            var sn = new SnippetRepository(db); foreach (var s in Seeds.Snippets().Concat(Seeds.DeveloperSnippets())) sn.Save(s); var au = new AutomationRepository(db); foreach (var a in Seeds.Automations()) au.Save(a);
            File.WriteAllText(Path.Combine(o, "ejemplo.json"), ImportExport.Export(sn, au, new AppSettings(), false));
        }
        var hub = new Hub(); // sin Start(): ni atajos ni gancho
        var now = DateTime.Now;
        void Clip(string t, string a, int min) => hub.Clips.Add(new() { Text = t, SourceApp = a }, now: now.AddMinutes(-min));
        Clip("Reunión con proveedores el martes a las 9:30. Llevar el informe de pasteurizado.", "OUTLOOK", 300); Clip("SELECT cliente, SUM(total)\nFROM facturas\nGROUP BY cliente\nORDER BY 2 DESC;", "Code", 95); Clip("#FF8552", "figma", 60);
        Clip("soporte@ejemplo.com", "brave", 44); Clip("https://learn.microsoft.com/es-es/windows/win32/dataxchg/clipboard", "brave", 31); Clip("Hola,  mundo", "notepad", 21); Clip("hola mundo", "notepad", 20); Clip("RD$ 12,450.00", "EXCEL", 9);
        var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.DrawRectangle(new LinearGradientBrush(Colors.SteelBlue, Colors.DarkSlateGray, 45), null, new(0, 0, 600, 300)); }
        var rt = new RenderTargetBitmap(600, 300, 96, 96, PixelFormats.Pbgra32); rt.Render(v); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(rt)); using (var ms = new MemoryStream()) { png.Save(ms); hub.Clips.Add(new() { ImagePng = ms.ToArray(), ThumbnailPng = ms.ToArray(), Width = 600, Height = 300, SourceApp = "SnippingTool" }, now: now.AddMinutes(-5)); }
        Clip("Quedo atento a tu respuesta.", "OUTLOOK", 1);
        hub.Favorites.Set("clip", "4", true); hub.Clips.SetPinned(1, true); hub.Clips.SetTags(2, ["ventas"]);

        if (args.Contains("--movimiento")) { Console.OutputEncoding = System.Text.Encoding.UTF8; var bad = MotionCheck.Run(hub, Pump, o); hub.Dispose(); Environment.Exit(bad); }
        app.DispatcherUnhandledException += (_, e) => { Console.WriteLine("ERROR " + e.Exception); e.Handled = true; };
        if (args.Contains("--comprobar")) { Console.OutputEncoding = System.Text.Encoding.UTF8; var bad = ToolCheck.Run(hub, Pump); hub.Dispose(); try { Directory.Delete(dir, true); } catch (IOException) { } Environment.Exit(bad); }
        if (args.Contains("--herramientas")) { ToolShots.Run(hub, o, args.Contains("--claro"), Pump, Save, args.FirstOrDefault(a => a.StartsWith("--solo="))?[7..] ?? ""); hub.Dispose(); try { Directory.Delete(dir, true); } catch (IOException) { } Environment.Exit(0); }
        foreach (var (theme, suffix) in new[] { (QuickDock.Core.Models.ThemeMode.Dark, ""), (QuickDock.Core.Models.ThemeMode.Light, "-claro") })
        {
            hub.Settings.Theme = theme; ThemeManager.Apply(hub.Settings);
            var m = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
            m.Show();
            foreach (var page in new[] { "Inicio", "Portapapeles", "Snippets", "Automatizaciones", "Herramientas", "Lanzador", "Estadísticas", "Configuración/General", "Configuración/Atajos", "Configuración/Apariencia", "Configuración/Privacidad" })
            { m.GoTo(page); Pump(350); Save(m, Path.Combine(o, "p-" + page.Replace("Configuración/", "conf-").ToLowerInvariant() + suffix + ".png")); }
            m.Hide();
            var clip = new ClipboardPanel(); clip.Prewarm(); Call(clip, "Reload", false); Off(clip, () => Save(clip, Path.Combine(o, "f-portapapeles" + suffix + ".png")));
            foreach (var mode in Enum.GetValues<PaletteMode>())
            {
                var w = new PaletteWindow(); w.Prewarm(); hub.Apps.Refresh(); Pump(mode == PaletteMode.Launcher ? 2500 : 100);
                typeof(PaletteWindow).GetProperty("Mode")!.SetValue(w, mode);
                typeof(PaletteWindow).GetField("_input", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(w, "{\"cliente\":\"Ana\",\"total\":[12,40]}");
                var box = (System.Windows.Controls.TextBox)typeof(PaletteWindow).GetField("_search", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!; box.Text = mode switch { PaletteMode.Launcher => "co", PaletteMode.Tools => "json", _ => "" };
                ((System.Windows.Controls.ContentControl)typeof(PaletteWindow).GetField("_foot", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!).Content = typeof(FloatingWindow).GetMethod("Footer", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [new[] { ("Enter", "Abrir"), ("Ctrl+D", "Favorito") }]);
                Call(w, "Refresh"); if (mode == PaletteMode.Launcher) ((FrameworkElement)typeof(PaletteWindow).GetField("_side", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!).Visibility = Visibility.Collapsed;
                Off(w, () => Save(w, Path.Combine(o, "f-" + mode.ToString().ToLowerInvariant() + suffix + ".png")));
            }
            var f = new FormWindow("Correo informativo", TemplateEngine.Fields("{nombre} {asunto} {tono=cordial|formal} {detalle?} {firma}", new Dictionary<string, string>())); f.Prewarm(); Off(f, () => Save(f, Path.Combine(o, "f-formulario" + suffix + ".png")));
            var again = new ExportPackage { Snippets = [.. hub.Snippets.All().Take(3)], Automations = [.. hub.Automations.All().Take(1)] }; again.Snippets.ForEach(s => s.Content += "\nmás"); again.Automations[0].Description += " más";
            var im = new ImportWindow(ImportExport.Plan(System.Text.Json.JsonSerializer.Serialize(again, Json.Options), hub.Snippets, hub.Automations, hub.Templates)); im.Prewarm(); Off(im, () => Save(im, Path.Combine(o, "f-importar" + suffix + ".png")));
            var q = new QuickSnippetWindow("Texto elegido"); q.Prewarm(); Off(q, () => Save(q, Path.Combine(o, "f-snippet" + suffix + ".png")));
        }
        hub.Dispose();
        try { Directory.Delete(dir, true); } catch (IOException) { }
        Environment.Exit(0);
    }
    static void Off(Window w, Action a) { w.ShowActivated = false; w.Left = -20000; w.Top = -20000; w.Show(); Pump(350); a(); w.Hide(); }
    static void Call(object o, string name, params object[] a) => o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(o, a);
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    static void Save(Window w, string path)
    {
        var c = (FrameworkElement)w.Content; int x = (int)Math.Ceiling(w.ActualWidth), y = (int)Math.Ceiling(w.ActualHeight);
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, new(0, 0, x, y)); d.DrawRectangle(new VisualBrush(c) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new(0, 0, c.ActualWidth, c.ActualHeight)); }
        var b = new RenderTargetBitmap(x, y, 96, 96, PixelFormats.Pbgra32); b.Render(v);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var s = File.Create(path); e.Save(s);
        Console.WriteLine(Path.GetFileName(path));
    }
}

/// <summary>Solo aporta los recursos: el arranque normal abriría la app de verdad con estos datos.</summary>
class QuietApp : App { protected override void OnStartup(StartupEventArgs e) { } }
