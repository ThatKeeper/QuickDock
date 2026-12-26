// Prueba de extremo a extremo: lanza QuickDock con datos temporales y teclea en una ventana propia.
// Solo envía teclas si el foco está en esa ventana o en QuickDock. Al acabar restaura el portapapeles.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Windows;

static class P
{
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public ushort vk; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public uint flags; [FieldOffset(16)] public uint time; [FieldOffset(24)] public nuint extra; }
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] p, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanW(char c);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint c, uint t);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out Box r);
    struct Box { public int Left, Top, Right, Bottom; }
    /// <summary>Alturas por las que pasa una ventana mientras se anima.</summary>
    static async Task<List<int>> Heights(string title, int ms) => await Task.Run(() =>
    {
        var seen = new List<int>(); var sw = Stopwatch.StartNew(); nint h = 0;
        while (sw.ElapsedMilliseconds < ms) { if (h == 0) h = FindWindowW(null, title); if (h != 0 && IsWindowVisible(h) && GetWindowRect(h, out var b) && (seen.Count == 0 || seen[^1] != b.Top)) seen.Add(b.Top); Thread.Sleep(2); }
        return seen;
    });
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? c, string t);

    static Window _win = null!; static TextBox _box = null!; static PasswordBox _pwd = null!; static nint _hwnd; static uint _qd;
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT p);
    static double Env(string n, double d) => double.TryParse(Environment.GetEnvironmentVariable(n), out var v) ? v : d;
    static double IdleSeconds() { var l = new LASTINPUT { Size = 8 }; GetLastInputInfo(ref l); return unchecked((uint)Environment.TickCount - l.Time) / 1000.0; }
    static bool _person; // alguien usa el equipo: parar y no tocar su portapapeles
    static string _step = ""; static POINT _mouse; static readonly Stopwatch Clock = Stopwatch.StartNew();
    static int _ok, _bad; static string? _only;
    static readonly ClipboardService Clip = new() { ShouldCapture = (_, _) => false };

    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var exe = args[0]; _only = args.Length > 1 ? args[1] : null;
        // La prueba usa el teclado y el portapapeles reales: solo corre si nadie está usando el equipo
        for (var w = Stopwatch.StartNew(); IdleSeconds() < Env("QD_INACTIVO", 15); Thread.Sleep(500))
            if (w.Elapsed.TotalSeconds > Env("QD_ESPERA", 45)) { Console.WriteLine("NO EJECUTADA: el equipo está en uso"); return 2; }
        GetCursorPos(out _mouse);
        var dir = Directory.CreateTempSubdirectory("qd-e2e").FullName;
        using (var db = new Database(Path.Combine(dir, "quickdock.db")))
        {
            var sn = new SnippetRepository(db); var au = new AutomationRepository(db);
            foreach (var s in Seeds.Snippets()) sn.Save(s);
            foreach (var a in Seeds.Automations()) au.Save(a);
            sn.Save(new() { Name = "bucle", Trigger = "loop:", Content = "x loop: loop: y" });
            sn.Save(new() { Name = "enter", Trigger = "ent", Content = "ENTRADO", Options = new() { Activation = Activation.Enter } });
            sn.Save(new() { Name = "larga", Trigger = "larga:", Content = new string('ñ', 150) });
            new TemplateRepository(db).Save(new() { Name = "plantilla e2e", Trigger = "plan:", Content = "Desde plantilla" });
            new SettingsStore(db).Save(new() { Hotkeys = new(AppSettings.DefaultHotkeys()) { ["action:json-format"] = "Ctrl+Alt+Shift+J" }, FirstRunDone = true, Position = PanelPosition.Mouse, CloseOnFocusLoss = false });
        }
        var before = Clip.Snapshot();
        var psi = new ProcessStartInfo(exe, "--background") { UseShellExecute = false }; psi.Environment["QUICKDOCK_DATA_DIR"] = dir;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _box = new TextBox { AcceptsReturn = true, FontSize = 14, Height = 220, TextWrapping = TextWrapping.Wrap }; _pwd = new PasswordBox();
        _win = new Window { Title = "QuickDock E2E (no tocar)", Width = 520, Height = 330, Topmost = true, Content = new StackPanel { Children = { _box, _pwd } } };
        _win.Show(); _hwnd = new WindowInteropHelper(_win).Handle;
        Process? qd = null; var code = 1;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try { qd = Process.Start(psi)!; _qd = (uint)qd.Id; await Task.Delay(3500); await Run(dir, qd); code = _bad == 0 ? 0 : 1; }
            catch (Exception e) { Console.WriteLine("ABORTADO: " + e.Message); }
            finally
            {
                if (qd is { HasExited: false }) { var q = new ProcessStartInfo(exe, "--quit"); q.Environment["QUICKDOCK_DATA_DIR"] = dir; var cs = Stopwatch.StartNew(); Process.Start(q); var closed = qd.WaitForExit(20000); Console.WriteLine($"      cierre en {cs.ElapsedMilliseconds} ms"); if (!closed) { Console.WriteLine("MAL   no cerró con --quit"); qd.Kill(); code = 1; } }
                if (_person) Console.WriteLine("Portapapeles sin restaurar: puede contener algo tuyo"); else Clip.Restore(before);
                var log = Path.Combine(dir, "errores.log"); if (File.Exists(log)) { Console.WriteLine("errores.log:\n" + File.ReadAllText(log)); code = 1; }
                try { Directory.Delete(dir, true); } catch (IOException) { }
                Console.WriteLine($"\n{_ok} bien, {_bad} mal"); app.Shutdown();
            }
        });
        app.Run();
        return code;
    }

    static async Task Run(string dir, Process qd)
    {
        var today = DateTime.Now.ToString("dd/MM/yyyy");
        // Un ejecutable recién creado puede tardar en arrancar mientras lo revisa el antivirus
        await Focus(); var up = Stopwatch.StartNew();
        do { _box.Clear(); await Key(0x23); await Type("fecha:"); for (var i = 0; i < 25 && Text() != today; i++) await Task.Delay(20); } while (Text() != today && up.ElapsedMilliseconds < 25000);
        Console.WriteLine($"      primera expansión a los {3.5 + up.Elapsed.TotalSeconds:0.0} s del arranque");
        await T("expande fecha:", async () => { await Type("fecha:"); return await Is("" + today); });
        await T("no expande dentro de una palabra", async () => { await Type("xfecha:"); await Task.Delay(300); return Eq("xfecha:"); });
        await T("retroceso deshace", async () => { await Type("fecha:"); if (await Is(today) is { } e) return e; await Key(8); return await Is("fecha:"); });
        await T("atajo deshace", async () => { await Type("fecha:"); if (await Is(today) is { } e) return e; await Chord('Z', 0x11, 0x12); return await Is("fecha:"); });
        await T("escribir de corrido conserva el orden", async () => { await Type("a fecha: fin de linea", 4); return await Is($"a {today} fin de linea"); });
        await T("símbolos y Unicode", async () => { await Type("shrug:"); return await Is("¯\\_(ツ)_/¯"); });
        await T("no hay bucles", async () => { await Type("loop:"); await Task.Delay(900); return Eq("x loop: loop: y"); });
        await T("Enter se retiene", async () => { await Type("ent"); await Key(0x0D); await Task.Delay(400); return Eq("ENTRADO"); });
        await T("texto largo por pegado y portapapeles intacto", async () => { Clip.Set(new() { Text = "MIO" }); await Task.Delay(200); await Type("larga:"); var r = await Is(new string('ñ', 150)); await Task.Delay(700); return r ?? (Clip.GetText() == "MIO" ? null : "portapapeles: " + Clip.GetText()); });
        await T("app bloqueada 1,5 s: pega lo suyo y no lo anterior", async () =>
        {
            Clip.Set(new() { Text = "MIO" }); await Task.Delay(200); await Type("larga:"); Thread.Sleep(1500);
            var r = await Is(new string('ñ', 150)); await Task.Delay(400); return r ?? (Clip.GetText() == "MIO" ? null : "portapapeles: " + Clip.GetText());
        });
        await T("app bloqueada mientras se sigue tecleando", async () => { await Type("a shrug: fin", 4); Thread.Sleep(1200); return await Is("a ¯\\_(ツ)_/¯ fin"); });
        await T("{clipboard}", async () => { Clip.Set(new() { Text = "Ana" }); await Task.Delay(200); await Type("saludo:"); return await Is("Buenos días, Ana"); });
        await T("contraseña: no expande", async () => { _pwd.Clear(); _pwd.Focus(); await Type("fecha:"); await Task.Delay(900); var v = _pwd.Password; _box.Focus(); return v == "fecha:" ? null : $"quedó «{v}»"; });
        await T("automatización con cursor", async () => { await Type("reunion:"); await Until(() => Text().Contains("Próximos pasos")); await Task.Delay(900); await Type("Eva"); await Task.Delay(300); return Text().Contains("Asistentes: Eva\n") && Text().StartsWith("Reunión · ") && !Text().Contains("reunion:") ? null : Text(); });
        await T("formulario de plantilla", async () =>
        {
            await Type("correo:"); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(300);
            await Type("Luis"); await Key(9); await Type("el pedido"); await Key(9); await Key(9); await Type("Yo"); await Key(0x0D);
            await Until(() => Text().Contains("Saludos")); await Task.Delay(600);
            return Text().StartsWith("Hola Luis,\n\nTe escribo para informarte sobre el pedido.\n") && Text().EndsWith("Saludos,\nYo") ? null : Text();
        });
        await T("formulario: la firma queda guardada", async () => { await Type("firma:"); return await Is("Yo"); });
        await T("formulario: cancelar devuelve el texto", async () => { await Type("mail:"); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(300); await Key(0x1B); return await Is("mail:"); });

        await T("historial: pega el último y el segundo", async () =>
        {
            foreach (var x in new[] { "uno", "dos", "tres" }) await Copy(x);
            await Panel(); await Key(0x0D); if (await Is("tres") is { } e) return e;
            await Panel(); await Key(0x28); await Key(0x0D); return await Is("tresdos");
        });
        await T("historial: selección múltiple en orden", async () => { await Panel(); await Key(0x28); await Chord(0x20, 0x11); await Key(0x26); await Chord(0x20, 0x11); await Key(0x0D); return await Is("dos\ntres"); });
        await T("historial: buscar", async () => { await Panel(); await Type("un"); await Task.Delay(150); await Key(0x0D); return await Is("uno"); });
        await T("historial: Supr elimina y Esc cierra", async () => { await Copy("borrame"); await Panel(); await Key(0x2E); await Task.Delay(200); await Key(0x1B); await Until(() => WindowInfo.Foreground == _hwnd); return Count(dir, "borrame") == 0 ? null : "sigue ahí"; });
        await T("no registra contraseñas", async () => { await Copy("Tr0ub4dor&3xyz"); return Count(dir, "Tr0ub4dor") == 0 ? null : "registrada"; });
        await T("respeta el formato de exclusión", async () => { var d = new DataObject(); d.SetText("secreto-gestor"); d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream([1])); Clipboard.SetDataObject(d, true); await Task.Delay(500); return Count(dir, "secreto-gestor") == 0 ? null : "registrado"; });
        await T("imagen copiada", async () => { Clipboard.SetImage(System.Windows.Media.Imaging.BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[40 * 30 * 4], 160)); await Task.Delay(700); return Scalar(dir, "SELECT COUNT(*) FROM clips WHERE kind=6 AND width=40 AND height=30") == 1 ? null : "no se guardó"; });
        await T("transformar la selección", async () => { _box.Text = "hola tú"; _box.SelectAll(); await Chord('T', 0x11, 0x12); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(300); await Type("mayus"); await Task.Delay(300); await Key(0x0D); return await Is("HOLA TÚ"); });
        await T("panel: se desliza y se queda quieto", async () => { var path = Heights("Portapapeles de QuickDock", 900); await Panel(); var p = await path; await Key(0x1B); await Until(() => WindowInfo.Foreground == _hwnd); Console.WriteLine($"      panel, altura: {string.Join(" ", p)}"); return p.Count > 4 ? null : "no se movió"; });
        await T("lanzador: Esc", async () => { await Chord(0x20, 0x11, 0x12); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(800); await Key(0x1B); await Task.Delay(300); return WindowInfo.Foreground == _hwnd ? null : "no devolvió el foco"; });
        await T("aviso breve", async () => { var path = Heights("Aviso de QuickDock", 1500); await Copy("Tr0ub4dor&3xyz"); var p = await path; Console.WriteLine($"      aviso, altura: {string.Join(" ", p)}"); return p.Count > 0 ? null : "no apareció"; });
        await T("lanzador: cálculo", async () => { await Chord(0x20, 0x11, 0x12); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(200); await Type("25*4"); await Task.Delay(400); await Key(0x0D); await Task.Delay(400); return Clip.GetText() == "100" ? null : "copió " + Clip.GetText(); });

        await T("plantilla con disparador", async () => { await Type("plan:"); return await Is("Desde plantilla"); });
        await T("lanzador: > calc", async () => { await Chord(0x20, 0x11, 0x12); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(200); await Type("> calc sqrt(144)"); await Task.Delay(400); await Key(0x0D); await Task.Delay(400); return Clip.GetText() == "12" ? null : "copió " + Clip.GetText(); });
        await T("lanzador: > remind", async () => { await Chord(0x20, 0x11, 0x12); if (!await Until(OwnedByQd)) return "no apareció"; await Task.Delay(200); await Type("> remind 30m Revisar correo"); await Task.Delay(400); await Key(0x0D); await Task.Delay(400); return Scalar(dir, "SELECT COUNT(*) FROM reminders WHERE title='Revisar correo'") == 1 ? null : "no se guardó"; });
        await T("atajo global: formatear JSON copiado", async () => { await Copy("{\"a\":1}"); await Chord('J', 0x11, 0x12, 0x10); await Task.Delay(500); return Clip.GetText()?.ReplaceLineEndings("\n") == "{\n  \"a\": 1\n}" ? null : "quedó " + Clip.GetText(); });

        await T("estrés: 60 expansiones seguidas", async () =>
        {
            var bad = new List<string>();
            var cases = new[] { ("gracias:", "Muchas gracias por tu tiempo."), ("shrug:", "¯\\_(ツ)_/¯"), ("br:", "\n"), ("loop:", "x loop: loop: y") };
            for (var i = 0; i < 60; i++)
            {
                _box.Clear(); await Key(0x23);
                var (t, want) = cases[i % cases.Length]; _step = $"estrés #{i} {t}";
                await Type(t, i % 3 == 0 ? 1 : 12); if (i % 5 == 0) Thread.Sleep(120); // app destino bloqueada
                var sw = Stopwatch.StartNew();
                while (Text() != want && sw.ElapsedMilliseconds < 1500) await Task.Delay(10);
                if (Text() != want)
                {
                    var seen = Text();
                    while (Text() != want && sw.ElapsedMilliseconds < 8000) await Task.Delay(10);
                    // Lento no es lo mismo que perdido: solo lo segundo es un fallo, pero ambos se informan
                    if (Text() == want) Console.WriteLine($"      lenta: #{i} {t} tardó {sw.ElapsedMilliseconds} ms"); else bad.Add($"#{i} {t} → «{seen}», a los 8 s «{Text()}»");
                }
                if (want == "\n" || want[0] == '¯') await Task.Delay(400); // tras pegar, las teclas se retienen ~200 ms y no disparan
            }
            return bad.Count == 0 ? null : string.Join("; ", bad);
        });
        if (_only?.Split('|').Contains("reposo") == true) await Idle(qd);
        if (_only is null or "tiempo")
        {
            var ms = new List<double>();
            for (var i = 0; i < 6; i++)
            {
                await Focus(); var h = FindWindowW(null, "Portapapeles de QuickDock"); var sw = Stopwatch.StartNew(); Send(Down(0x11), Down(0x10), Down('V'), Up('V'), Up(0x10), Up(0x11));
                await Task.Run(() => { while (!IsWindowVisible(h) && sw.ElapsedMilliseconds < 3000) Thread.Sleep(1); }); ms.Add(sw.Elapsed.TotalMilliseconds);
                await Until(OwnedByQd); await Task.Delay(250); await Key(0x1B); await Task.Delay(250);
            }
            Console.WriteLine($"      panel visible en ms: {string.Join(", ", ms.Select(m => m.ToString("0")))}");
            await Idle(qd);
        }
    }

    // Distingue a la persona usando el equipo (el ratón se movió) de un fallo de QuickDock
    static bool Moved() { GetCursorPos(out var m); return m.X != _mouse.X || m.Y != _mouse.Y; }
    static string Where() => $" [{_step}, t={Clock.ElapsedMilliseconds} ms, ratón {(Moved() ? "movido" : "quieto")}]";

    static async Task Idle(Process qd)
    {
        await Task.Delay(4000);
        for (var i = 0; i < (_only?.Contains("largo") == true ? 14 : 3); i++)
        {
            qd.Refresh(); var before = qd.Threads.Cast<ProcessThread>().ToDictionary(t => t.Id, t => t.TotalProcessorTime); var cpu = qd.TotalProcessorTime;
            await Task.Delay(8000); qd.Refresh(); if (IdleSeconds() < 8) Console.Write("      (con uso del equipo, no válida) ");
            var top = qd.Threads.Cast<ProcessThread>().Select(t => { try { return (t.Id, Ms: (t.TotalProcessorTime - before.GetValueOrDefault(t.Id)).TotalMilliseconds); } catch (Exception) { return (t.Id, Ms: 0.0); } }).Where(t => t.Ms > 0).OrderByDescending(t => t.Ms).Take(4);
            var ui = qd.Threads.Cast<ProcessThread>().MinBy(t => t.StartTime)!.Id;
            Console.WriteLine($"      en reposo: CPU {(qd.TotalProcessorTime - cpu).TotalMilliseconds / 80:0.00} % de un núcleo, privada {qd.PrivateMemorySize64 / 1048576} MB, conjunto de trabajo {qd.WorkingSet64 / 1048576} MB; hilos {string.Join(" ", top.Select(t => $"{(t.Id == ui ? "interfaz" : t.Id)}={t.Ms:0}ms"))}");
        }
    }

    static async Task T(string name, Func<Task<string?>> test)
    {
        if (_only is not null && !_only.Split('|').Any(name.Contains)) return;
        _step = name;
        await Focus(); _box.Clear(); await Key(0x23); // Fin: vacía también el búfer de QuickDock
        var e = await test();
        if (e is null) { _ok++; Console.WriteLine("BIEN  " + name); } else { _bad++; Console.WriteLine($"MAL   {name}: {e.Replace("\n", "⏎")}"); if (OwnedByQd()) await Key(0x1B); }
    }
    static async Task Focus()
    {
        for (var i = 0; i < 40 && WindowInfo.Foreground != _hwnd; i++) { _win.Activate(); if (i % 5 == 4) await WindowInfo.ActivateAsync(_hwnd); await Task.Delay(50); }
        if (WindowInfo.Foreground != _hwnd) throw new Exception("la ventana de prueba no consigue el foco");
        _box.Focus();
    }
    static bool OwnedByQd() => WindowInfo.ProcessId(WindowInfo.Foreground) == _qd;
    static async Task Panel() { await Focus(); await Chord('V', 0x11, 0x10); if (!await Until(OwnedByQd)) throw new Exception("el panel no apareció"); await Task.Delay(150); }
    static async Task Copy(string s) { Clipboard.SetText(s); await Task.Delay(450); }
    static string Text() => _box.Text.Replace("\r\n", "\n");
    static string? Eq(string want) => Text() == want ? null : $"esperaba «{want}», quedó «{Text()}»";
    static async Task<string?> Is(string want) { await Until(() => Text() == want); await Task.Delay(120); return Eq(want); }
    static async Task<bool> Until(Func<bool> c) { for (var i = 0; i < 100; i++) { if (c()) return true; await Task.Delay(30); } return false; }
    static long Count(string dir, string text) => Scalar(dir, $"SELECT COUNT(*) FROM clips WHERE text LIKE '%{text}%'");
    static long Scalar(string dir, string sql) { using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(dir, "quickdock.db")};Mode=ReadOnly;Pooling=False"); c.Open(); using var q = c.CreateCommand(); q.CommandText = sql; return (long)q.ExecuteScalar()!; }

    static INPUT K(int vk, bool up) => new() { type = 1, vk = (ushort)vk, scan = (ushort)MapVirtualKeyW((uint)vk, 0), flags = (up ? 2u : 0) | (vk is >= 0x21 and <= 0x2E ? 1u : 0) };
    static INPUT Down(int vk) => K(vk, false); static INPUT Up(int vk) => K(vk, true);
    static void Send(params INPUT[] k)
    {
        if (Moved()) { _person = true; throw new Exception("alguien está usando el equipo" + Where()); }
        var f = WindowInfo.Foreground;
        for (var i = 0; f == 0 && i < 20; i++) { Thread.Sleep(20); f = WindowInfo.Foreground; } // cambio de ventana en curso
        if (f != _hwnd && WindowInfo.ProcessId(f) != _qd) throw new Exception("otra ventana tomó el foco; no envío teclas fuera de la prueba: " + WindowInfo.AppName(f) + Where());
        SendInput((uint)k.Length, k, 40);
    }
    static async Task Key(int vk) { Send(Down(vk), Up(vk)); await Task.Delay(60); }
    static async Task Chord(int vk, params int[] mods) { Send([.. mods.Select(Down), Down(vk), Up(vk), .. mods.Reverse().Select(Up)]); await Task.Delay(120); }
    static async Task Type(string s, int gap = 15)
    {
        foreach (var c in s)
        {
            var k = VkKeyScanW(c); if (k == -1) throw new Exception("sin tecla para " + c);
            var m = new List<int>(); if ((k & 0x100) != 0) m.Add(0x10); if ((k & 0x200) != 0) m.Add(0x11); if ((k & 0x400) != 0) m.Add(0x12);
            Send([.. m.Select(Down), Down(k & 0xFF), Up(k & 0xFF), .. m.Select(Up)]); await Task.Delay(gap);
        }
    }
}
