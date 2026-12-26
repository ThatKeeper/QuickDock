using System.Windows.Interop;
using System.Windows.Threading;

namespace QuickDock.Windows;

/// <summary>Hilo STA con ventana de mensajes propia. Aísla el portapapeles y el teclado de la interfaz.</summary>
public sealed class MessageLoop : IDisposable
{
    public Dispatcher Dispatcher { get; }
    public nint Hwnd { get; }

    public MessageLoop(string name, HwndSourceHook hook, ThreadPriority priority = ThreadPriority.Normal)
    {
        var ready = new TaskCompletionSource<(Dispatcher, nint)>();
        var t = new Thread(() =>
        {
            var src = new HwndSource(new HwndSourceParameters(name) { ParentWindow = Native.HWND_MESSAGE, WindowStyle = 0 });
            src.AddHook(hook);
            ready.SetResult((Dispatcher.CurrentDispatcher, src.Handle));
            Dispatcher.Run();
            src.Dispose();
        }) { IsBackground = true, Name = name, Priority = priority };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        (Dispatcher, Hwnd) = ready.Task.GetAwaiter().GetResult();
    }

    public void Dispose() => Dispatcher.InvokeShutdown();
}
