// Las herramientas con datos de ejemplo. No toca el portapapeles de Windows.
using System.Reflection;
using Page = QuickDock.App.Page;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDock.App;
using QuickDock.App.Floating;
using QuickDock.App.Services;
using QuickDock.App.Themes;
using QuickDock.App.Tools;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;
using QuickDock.Windows;

static class ToolShots
{
    private const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static T F<T>(object o, string n) { for (var t = o.GetType(); t is not null; t = t.BaseType) if (t.GetField(n, All | BindingFlags.DeclaredOnly) is { } f) return (T)f.GetValue(o)!; throw new MissingFieldException(o.GetType().Name, n); }
    private static object? Do(object o, string n, params object?[] a) => o.GetType().GetMethods(All).First(m => m.Name == n && m.GetParameters().Length == a.Length).Invoke(o, a);
    private static void Tab(object page, string field, int i) => ((RadioButton)F<Panel>(page, field).Children[i]).IsChecked = true;

    public static void Run(Hub hub, string o, bool light, Action<int> pump, Action<Window, string> save, string only)
    {
        var suffix = light ? "-claro" : ""; hub.Settings.Theme = light ? QuickDock.Core.Models.ThemeMode.Light : QuickDock.Core.Models.ThemeMode.Dark; ThemeManager.Apply(hub.Settings);
        var tmp = Directory.CreateTempSubdirectory("qd-tools").FullName; var now = DateTime.Now;
        var md = "# Informe trimestral\n\nResumen del **segundo trimestre** con los puntos *más importantes* y `total = 12`.\n\n## Resultados\n\n- Ventas un 12 % por encima\n- Dos proveedores nuevos\n  - Uno en Santiago\n- [x] Revisar contratos\n- [ ] Cerrar presupuesto\n\n1. Primero\n2. Segundo\n\n> La próxima reunión es el martes. Lleva el [informe](https://example.com).\n\n| Mes | Ventas | Margen |\n|---|---:|:--:|\n| Abril | 1.200 | 18 % |\n| Mayo | 1.450 | 21 % |\n\n```sql\nSELECT cliente, SUM(total)\nFROM facturas\n```\n\n---\n\n### Siguiente paso\n\nEnviar el borrador ~~hoy~~ mañana.\n";
        hub.Documents.Save(new() { Title = "Informe trimestral", Content = md }); hub.Documents.Save(new() { Title = "Notas de la reunión", Content = "# Notas de la reunión\n\n- Punto uno" });
        hub.Reminders.Save(new() { Title = "Entregar documento", Description = "Versión firmada", Category = "Trabajo", Priority = Priority.High, Start = now.AddHours(-3), Due = now.AddHours(-3), Notified = true }); hub.Reminders.Save(new() { Title = "Revisar el correo", Start = now.AddMinutes(30), Due = now.AddMinutes(30) });
        hub.Reminders.Save(new() { Title = "Revisar tareas", Start = now.AddDays(1), Due = now.AddDays(1), Repeat = new(RepeatKind.Daily) }); hub.Reminders.Save(new() { Title = "Pagar el alquiler", Category = "Pagos", Start = now.AddDays(12), Due = now.AddDays(12), Repeat = new(RepeatKind.Monthly) });
        var r = new Random(3); for (var d = 0; d < 7; d++) for (var i = r.Next(0, 5); i > 0; i--) hub.FocusLog.Add(FocusKind.Focus, DateTime.Today.AddDays(-d).AddHours(8 + i), 1500, r.Next(4) > 0);
        foreach (var c in new[] { "#FF8552", "#2D6BE4", "#6FCF97", "#1E2430", "#F2C94C" }) hub.History.Add("color", c, c); hub.History.SetFavorite(hub.History.List("color")[1], true);
        foreach (var (a, b) in new[] { ("1500/12*3", "375"), ("sqrt(144)", "12"), ("10 km a mi", "6,2137 mi") }) hub.History.Add("calc", a, b);
        hub.Favorites.Set(FavoriteKinds.Module, "json", true);
        foreach (var (n, k) in new[] { ("informe.md", md), ("datos.json", JsonToolkit.Sample("Usuarios", 4)), ("tabla.csv", "id,nombre\n1,Ana\n2,Luis"), ("video.mp4", "x") }) File.WriteAllText(Path.Combine(tmp, n), k);
        var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.DrawRectangle(new LinearGradientBrush(Color.FromRgb(20, 60, 110), Color.FromRgb(240, 150, 90), 60), null, new(0, 0, 1600, 1000)); for (var i = 0; i < 60; i++) c.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, (byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256))), null, new(r.Next(1600), r.Next(1000)), r.Next(20, 160), r.Next(20, 160)); }
        var rt = new RenderTargetBitmap(1600, 1000, 96, 96, PixelFormats.Pbgra32); rt.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(rt)); using (var fs = File.Create(Path.Combine(tmp, "paisaje.png"))) e.Save(fs); File.Copy(Path.Combine(tmp, "paisaje.png"), Path.Combine(tmp, "portada.png")); File.WriteAllBytes(Path.Combine(tmp, "qr.png"), Images.DrawQr(QrCode.Matrix("https://example.com/menu?mesa=4", QrLevel.M), 400, 4, new(0, 0, 0), new(255, 255, 255)));

        var m = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 }; m.Show();
        object Page(string id) { m.GoTo(id); pump(250); return F<Page?[]>(m, "_pages")[Array.FindIndex((Array)typeof(MainWindow).GetField("Sections", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)! is var s ? s.Cast<object>().ToArray() : [], x => (string)x.GetType().GetProperty("Id")!.GetValue(x)! == id)]!; }
        void Shot(string name) => save(m, Path.Combine(o, "h-" + name + suffix + ".png")); bool On(string id) => only.Length == 0 || only.Split(',').Contains(id);
        if (On("markdown")) { var p = Page("markdown"); Do(p, "Select", F<System.Collections.IList>(p, "_open")[0]); pump(500); Shot("markdown"); Do(p, "Zen"); pump(300); Shot("markdown-zen"); Do(p, "Zen"); }
        if (On("compare")) { var p = Page("compare"); F<CodeBox>(F<object>(p, "_a"), "Box").Text = "uno\ndos\ntres cambia aquí\ncuatro\ncinco\nseis\nsiete\nocho"; F<CodeBox>(F<object>(p, "_b"), "Box").Text = "uno\nlínea nueva\notra nueva\ndos\ntres cambió aquí\ncuatro\nseis\nsiete\nocho y más"; pump(700); Do(p, "Step", 1); pump(200); Shot("compare"); }
        if (On("templates")) { Page("templates"); pump(200); Shot("templates"); }
        if (On("json")) { var p = Page("json"); F<CodeBox>(p, "_box").Text = JsonToolkit.Sample("Pedido", 3); pump(700); Shot("json"); Tab(p, "_tabs", 2); F<CodeBox>(p, "_other").Text = F<CodeBox>(p, "_box").Text.Replace("Santo Domingo", "Santiago"); pump(600); Shot("json-comparar"); F<CodeBox>(p, "_box").Text = "{\n  \"a\": 1,\n  \"b\": [1, 2,,]\n}"; Tab(p, "_tabs", 0); pump(500); Shot("json-error"); }
        if (On("color")) { Page("color"); pump(200); Shot("color"); }
        if (On("uuid")) { var p = Page("uuid"); Shot("uuid"); Tab(((DockPanel)((DockPanel)((UserControl)p).Content).Children[0]).Children.OfType<StackPanel>().First() is var row ? new Holder(row.Children.OfType<Panel>().First()) : p, "P", 1); F<TextBox>(p, "_text").Text = "Hola mundo"; pump(400); Shot("uuid-hash"); }
        if (On("convert")) { var p = Page("convert"); Shot("convert-vacio"); Do(p, "Add", (object)Directory.GetFiles(tmp).Where(f => !f.EndsWith("png")).ToArray()); pump(700); Shot("convert"); }
        if (On("image")) { var p = Page("image"); Shot("image-vacio"); Do(p, "Add", new[] { Path.Combine(tmp, "paisaje.png"), Path.Combine(tmp, "portada.png") }, null); pump(2500); Shot("image"); Do(p, "StartCrop"); pump(200); Shot("image-recorte"); Do(p, "EndCrop", false); }
        if (On("qr")) { var p = Page("qr"); F<StackPanel>(p, "_fields").Children.OfType<StackPanel>().SelectMany(s => s.Children.OfType<TextBox>()).First().Text = "https://example.com"; pump(700); Shot("qr"); Tab(p, "_tabs", 1); Do(p, "Read", (Func<byte[]>)(() => File.ReadAllBytes(Path.Combine(tmp, "qr.png")))); pump(700); Shot("qr-leer"); }
        if (On("focus")) { Page("focus"); hub.Focus.Settings.AutoBreak = false; hub.Focus.Start(); pump(1300); Shot("focus"); hub.Focus.Pause(); }
        if (On("calc")) { var p = Page("calc"); F<TextBox>(p, "_in").Text = "(1500/12)*3"; pump(200); Shot("calc"); Tab(new Holder(((DockPanel)((DockPanel)((UserControl)p).Content).Children[0]).Children.OfType<StackPanel>().First().Children.OfType<Panel>().First()), "P", 1); pump(200); Shot("calc-cientifica"); }
        if (On("remind")) { var p = Page("remind"); F<TextBox>(p, "_quick").Text = "mañana 9:00 Llamar al banco"; Do(p, "Open", hub.Reminders.All()[1]); pump(300); Shot("remind"); }
        if (On("Inicio")) { Page("Inicio"); Shot("inicio"); }
        if (On("Atajos")) { m.GoTo("Configuración/Atajos"); pump(400); Shot("atajos"); }
        m.Hide();
        void Off(Window w, string name) { w.ShowActivated = false; w.Left = -20000; w.Top = -20000; w.Show(); pump(300); save(w, Path.Combine(o, "h-" + name + suffix + ".png")); w.Hide(); }
        if (On("flotantes")) { var f = new FocusWindow(hub.Focus); f.Prewarm(); Off(f, "f-enfoque"); var w = new ReminderWindow(); w.Prewarm(); foreach (var x in hub.Reminders.All().Take(1)) F<List<long>>(w, "_ids").Add(x.Id); Do(w, "Fill"); Off(w, "f-recordatorio"); var lens = new MagnifierWindow(); var px = new int[225]; for (var i = 0; i < 225; i++) px[i] = unchecked((int)0xFF000000) | (i * 40 % 255 << 16) | (i % 15 * 16 << 8) | 120; lens.Content.GetType().GetMethod("Set")!.Invoke(lens.Content, [new ScreenSample(640, 480, 15, px)]); Off(lens, "f-lupa"); }
        try { Directory.Delete(tmp, true); } catch (IOException) { }
    }
    private sealed class Holder(Panel p) { public readonly Panel P = p; }
}
