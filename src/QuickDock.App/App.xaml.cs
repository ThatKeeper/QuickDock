using System.Windows;
using System.Windows.Threading;
using QuickDock.App.Services;
using QuickDock.Windows;

namespace QuickDock.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _show, _quit;
    private Hub? _hub;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Controls.SmoothScroll.Enable();
        // Con otra carpeta de datos es otra instancia: permite probar sin tocar la real
        var id = Environment.GetEnvironmentVariable("QUICKDOCK_DATA_DIR") is { Length: > 0 } d ? "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(d)))[..8] : "";
        _mutex = new Mutex(true, @"Local\QuickDock.Instance" + id, out var first);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\QuickDock.Show" + id);
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\QuickDock.Quit" + id);
        var quit = e.Args.Contains("--quit");
        if (!first) { (quit ? _quit : _show).Set(); Shutdown(); return; }
        if (quit) { Shutdown(); return; }

        DispatcherUnhandledException += (_, a) => { Hub.LogError(a.Exception); a.Handled = true; _hub?.Toast("Algo falló: " + a.Exception.Message); };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception x) Hub.LogError(x); };
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            a.SetObserved();
            if (a.Exception.InnerException is not FocusLostException) Hub.LogError(a.Exception);
        };
        try { _hub = new Hub(); }
        catch (Exception x)
        {
            Hub.LogError(x);
            MessageBox.Show("QuickDock no pudo abrir sus datos.\n\n" + x.Message, "QuickDock", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(() => _hub.OpenMain()), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => Dispatcher.BeginInvoke(Shutdown), null, -1, false);
        _hub.Start(background: e.Args.Contains("--background"));
    }

    protected override void OnExit(ExitEventArgs e) { _hub?.Dispose(); base.OnExit(e); }
}
