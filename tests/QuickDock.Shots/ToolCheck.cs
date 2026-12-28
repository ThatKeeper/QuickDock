// Las herramientas funcionando dentro de la app de verdad, sin tocar el portapapeles ni mostrar avisos.
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using QuickDock.App;
using QuickDock.App.Services;
using QuickDock.App.Tools;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;
using QuickDock.Windows;

static class ToolCheck
{
    private const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static T F<T>(object o, string n) { for (var t = o.GetType(); t is not null; t = t.BaseType) if (t.GetField(n, All | BindingFlags.DeclaredOnly) is { } f) return (T)f.GetValue(o)!; throw new MissingFieldException(o.GetType().Name, n); }
    private static object? Do(object o, string n, params object?[] a) => o.GetType().GetMethods(All).First(m => m.Name == n && m.GetParameters().Length == a.Length).Invoke(o, a);

    private static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject { for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) { var c = System.Windows.Media.VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; } }

    public static int Run(Hub hub, Action<int> pump)
    {
        QuickDock.App.Themes.ThemeManager.Apply(hub.Settings);
        int ok = 0, bad = 0; var tmp = Directory.CreateTempSubdirectory("qd-check").FullName;
        void T(string name, Func<string?> f) { string? r; try { r = f(); } catch (Exception e) { r = (e.InnerException ?? e).ToString(); } if (r is null) { ok++; Console.WriteLine("  ok  " + name); } else { bad++; Console.WriteLine($"MAL   {name}: {r}"); } }
        bool Until(Func<bool> f, int ms = 8000) { for (var s = Stopwatch.StartNew(); s.ElapsedMilliseconds < ms; pump(30)) if (f()) return true; return f(); }
        string? Eq(object? want, object? got) => Equals(want, got) ? null : $"esperaba «{want}» y salió «{got}»";
        var m = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 }; m.Show(); pump(300);
        var ids = ((Array)typeof(MainWindow).GetField("Sections", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Cast<object>().Select(x => (string)x.GetType().GetProperty("Id")!.GetValue(x)!).ToList();
        object Page(string id) { var n = ids.IndexOf(id.Split((char)47)[0]); m.GoTo(id); if (!Until(() => F<QuickDock.App.Page?[]>(m, "_pages")[n] is not null)) throw new TimeoutException("la página no apareció"); pump(60); return F<QuickDock.App.Page?[]>(m, "_pages")[n]!; }
        QuickDock.Core.Launcher.LauncherItem? First(string q) => hub.Launcher.Search(q).FirstOrDefault();

        T("«>» enseña las doce herramientas", () => Eq(12, hub.Launcher.Search(">").Count(i => i.Key.StartsWith("module:"))));
        foreach (var t in Toolbox.All) T($"> {t.Command[0]}", () => hub.Launcher.Search("> " + t.Command[0]).Any(i => i.Key == "module:" + t.Id) ? null : "no ofrece abrirla");
        foreach (var (q, r) in new[] { ("> calc 25*4", "100"), ("> calc (1500/12)*3", "375"), ("> calc sqrt(144)", "12") }) T(q, () => Eq(r, First(q)?.Title));
        foreach (var (q, r) in new[] { ("> remind 30m Revisar correo", "Revisar correo"), ("> remind tomorrow 09:00 Entregar documento", "Entregar documento"), ("> remind every day 18:00 Revisar tareas", "Revisar tareas") }) T(q, () => Eq(r, First(q)?.Title));
        T("> color, > qr, > uuid 5 y > focus 10 actúan sin abrir", () => First("> color #2D6BE4")?.Title == "#2D6BE4" && First("> qr hola")?.Run is not null && First("> uuid 5")?.Title.Contains('5') == true && First("> focus 10")?.Title.Contains("10") == true ? null : "falta alguna");
        T("las plantillas salen al insertar", () => hub.Insertable().Any(s => s.Id < 0) ? null : "ninguna");
        T("identificadores de acción sin repetir", () => Eq(Toolbox.Actions.Count, Toolbox.Actions.Select(a => a.Id).Distinct().Count()));

        hub.Alerts.Start();
        T("un recordatorio salta solo y no se repite", () =>
        {
            var id = hub.Reminders.Save(new() { Title = "prueba", Start = DateTime.Now.AddMilliseconds(700), Due = DateTime.Now.AddMilliseconds(700), Notify = false, Sound = false });
            return hub.Reminders.All().First(r => r.Id == id).Notified ? "saltó antes de tiempo" : Until(() => hub.Reminders.All().First(r => r.Id == id).Notified, 4000) ? null : "no saltó";
        });
        T("enfoque: termina, se anota y pasa al descanso", () =>
        {
            var s = hub.Focus.Settings; (s.Notify, s.Sound, s.AutoBreak, s.Focus) = (false, false, false, 0.02); hub.Focus.SettingsChanged(); var n = hub.FocusLog.Between(DateTime.Today, DateTime.Today.AddDays(1)).Count(); hub.Focus.Start();
            if (!Until(() => hub.Focus.Kind == FocusKind.ShortBreak, 5000)) return "no terminó"; return Eq(n + 1, hub.FocusLog.Between(DateTime.Today, DateTime.Today.AddDays(1)).Count()) ?? Eq(1, hub.Focus.Done);
        });
        T("enfoque: pausa y sigue al reabrir", () => { hub.Focus.Choose(FocusKind.ShortBreak); hub.Focus.Start(); pump(300); hub.Focus.Pause(); using var again = new FocusService(hub); return again.Started && !again.Running && Math.Abs((again.Shown - hub.Focus.Shown).TotalSeconds) < 0.2 ? null : $"{again.Started} {again.Shown} {hub.Focus.Shown}"; });

        T("Markdown guarda solo", () => { var p = Page("markdown/new"); pump(200); F<CodeBox>(p, "_box").Text = "# Autoguardado\n\nhola"; return Until(() => hub.Documents.Recent("Autoguardado", 5).Any(), 5000) ? null : "no se guardó"; });
        T("JSON formatea y deshace", () => { var b = F<CodeBox>(Page("json"), "_box"); b.Text = "{\"a\":[1,2],\"b\":1.50}"; Do(Page("json"), "Format"); if (!Until(() => b.Text.Contains("\n  \"b\": 1.50"))) return b.Text; b.Undo(); return Eq("{\"a\":[1,2],\"b\":1.50}", b.Text); });
        T("comparar 20 000 líneas no congela la ventana", () =>
        {
            var p = Page("compare"); var a = string.Join('\n', Enumerable.Range(0, 20000).Select(i => $"línea número {i} con algo de texto")); var b = a.Replace("número 500 ", "número quinientos ").Replace("línea número 19000 con algo de texto\n", "");
            F<CodeBox>(F<object>(p, "_a"), "Box").Text = a; F<CodeBox>(F<object>(p, "_b"), "Box").Text = b; double gap = 0; var w = Stopwatch.StartNew(); var t = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(10) }; t.Tick += (_, _) => { gap = Math.Max(gap, w.Elapsed.TotalMilliseconds); w.Restart(); }; t.Start(); pump(4000); t.Stop();
            Console.WriteLine($"      pausa más larga: {gap:0} ms"); return gap < 400 ? null : $"{gap:0} ms";
        });
        T("convertidor: lote completo, originales intactos", () =>
        {
            File.WriteAllText(Path.Combine(tmp, "n.md"), "# Hola\n\ntexto"); File.WriteAllText(Path.Combine(tmp, "d.json"), "[{\"a\":1}]"); File.WriteAllText(Path.Combine(tmp, "roto.json"), "{"); var files = Directory.GetFiles(tmp); var was = files.Select(File.ReadAllText).ToList();
            var p = Page("convert"); Do(p, "Add", (object)files); pump(200); Do(p, "Run"); if (!Until(() => F<object?>(p, "_run") is null, 20000)) return "no terminó";
            return File.Exists(Path.Combine(tmp, "n.pdf")) && File.Exists(Path.Combine(tmp, "d.yaml")) && !File.Exists(Path.Combine(tmp, "roto.yaml")) && files.Select(File.ReadAllText).SequenceEqual(was) && Directory.GetFiles(tmp).Length == 5 ? null : string.Join(", ", Directory.GetFiles(tmp).Select(Path.GetFileName));
        });
        T("imágenes: guarda el lote sin tocar el original", () =>
        {
            var png = Images.DrawQr(QrCode.Matrix("x", QrLevel.M), 400, 4, new(0, 0, 0), new(255, 255, 255)); var d = Directory.CreateDirectory(Path.Combine(tmp, "img")).FullName; foreach (var n in new[] { "a.png", "b.png" }) File.WriteAllBytes(Path.Combine(d, n), png);
            var p = Page("image"); Do(p, "Add", Directory.GetFiles(d), null); if (!Until(() => F<object?>(p, "_src") is not null)) return "no cargó"; pump(300); Do(p, "Save"); return Until(() => Directory.GetFiles(d).Length >= 4, 10000) && Directory.GetFiles(d, "*.png").Length >= 2 && File.ReadAllBytes(Path.Combine(d, "a.png")).SequenceEqual(png) ? null : string.Join(", ", Directory.GetFiles(d).Select(Path.GetFileName));
        });
        T("QR leído: enseña el enlace y no lo abre", () => { var p = Page("qr"); Do(p, "Read", (Func<byte[]>)(() => Images.DrawQr(QrCode.Matrix("https://example.com/x", QrLevel.M), 300, 4, new(0, 0, 0), new(255, 255, 255)))); return Until(() => F<StackPanel>(p, "_found").Children.Count == 1) ? null : "no leyó"; });
        T("cada herramienta abre deprisa la segunda vez", () => { var slow = new List<string>(); foreach (var t in Toolbox.All) { Page(t.Id); Page("Inicio"); var w = Stopwatch.StartNew(); m.GoTo(t.Id); m.UpdateLayout(); if (w.ElapsedMilliseconds > 250) slow.Add($"{t.Id} {w.ElapsedMilliseconds} ms"); } return slow.Count == 0 ? null : string.Join(", ", slow); });
        T("descartar vuelve a lo guardado y quita lo nuevo", () =>
        {
            var id = hub.Snippets.Save(new() { Name = "Prueba descartar", Content = "original" }); var p = Page("Snippets/" + id); bool Dirty() => (bool)p.GetType().GetProperty("Dirty", All)!.GetValue(p)!;
            TextBox Box() => Find<TextBox>(F<Border>(p, "Editor")).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Contenido");
            m.UpdateLayout(); Box().Text = "cambiado"; if (!Dirty()) return "no marcó cambios"; Do(p, "Discard"); m.UpdateLayout(); if (Dirty() || Box().Text != "original") return Box().Text;
            Do(p, "New"); m.UpdateLayout(); Box().Text = "borrador"; var n = hub.Snippets.All().Count; Do(p, "Discard"); return Dirty() ? "sigue con cambios" : Eq(n, hub.Snippets.All().Count);
        });
        T("la ventana de importar aplica «para todos»", () =>
        {
            var one = hub.Snippets.All().First(s => s.Image is null); one.Content += "\notra línea"; var json = System.Text.Json.JsonSerializer.Serialize(new QuickDock.Core.Storage.ExportPackage { Snippets = [one] }, QuickDock.Core.Storage.Json.Options);
            var plan = QuickDock.Core.Storage.ImportExport.Plan(json, hub.Snippets, hub.Automations, hub.Templates); var w = new QuickDock.App.Floating.ImportWindow(plan) { ShowActivated = false, Left = -20000, Top = -20000 }; w.Show(); w.UpdateLayout();
            Find<ComboBox>(w).First().SelectedIndex = 2; w.Close(); return Eq(QuickDock.Core.Storage.ImportAction.Replace, plan.Conflicts.Single().Action);
        });
        var log = Path.Combine(Environment.GetEnvironmentVariable("QUICKDOCK_DATA_DIR")!, "errores.log"); T("sin errores anotados", () => File.Exists(log) ? File.ReadAllText(log)[..Math.Min(1500, (int)new FileInfo(log).Length)] : null);
        m.Hide(); try { Directory.Delete(tmp, true); } catch (IOException) { }
        Console.WriteLine($"\n{ok} bien, {bad} mal"); return bad;
    }
}
