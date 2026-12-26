using System.Windows.Media.Imaging;
using FlashCap;

namespace QuickDock.Windows;

/// <summary>Cámara para leer códigos QR. Los fotogramas se analizan en memoria y no se guardan.</summary>
public sealed class CameraReader : IAsyncDisposable
{
    private CaptureDevice? _device; private int _busy; private long _last;
    public event Action<BitmapSource>? Frame;
    public event Action<string>? Found;

    public static List<string> Names() { try { return [.. Usable().Select(d => d.Name)]; } catch (Exception e) when (e is not OutOfMemoryException) { return []; } }
    private static IEnumerable<CaptureDeviceDescriptor> Usable() => new CaptureDevices().EnumerateDescriptors().Where(d => d.Characteristics.Any(c => c.PixelFormat != PixelFormats.Unknown));

    /// <exception cref="InvalidOperationException">No hay cámara, otra app la usa o Windows no da permiso.</exception>
    public async Task StartAsync(int index)
    {
        try
        {
            var d = Usable().ElementAt(index);
            // Cerca de 1280 de ancho basta para un QR y no calienta el equipo
            var c = d.Characteristics.Where(c => c.PixelFormat != PixelFormats.Unknown).OrderBy(c => Math.Abs(c.Width - 1280)).First();
            _device = await d.OpenAsync(c, OnFrame); await _device.StartAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException) { await DisposeAsync(); throw new InvalidOperationException("No se pudo abrir la cámara. Puede que otra app la esté usando o que Windows no dé permiso (Configuración > Privacidad > Cámara).", e); }
    }
    private void OnFrame(PixelBufferScope scope)
    {
        if (Environment.TickCount64 - _last < 90 || Interlocked.Exchange(ref _busy, 1) == 1) return;
        _last = Environment.TickCount64;
        try { using var b = Images.Load(scope.Buffer.CopyImage()); Frame?.Invoke(Images.ToSource(b)); if (Core.Tools.QrCode.Read(Images.Pixels(b), b.Width, b.Height) is [var s, ..]) Found?.Invoke(s); }
        catch (FormatException) { } // fotograma incompleto al arrancar
        finally { _busy = 0; }
    }
    public async ValueTask DisposeAsync() { if (_device is { } d) { _device = null; try { await d.StopAsync(); } finally { await d.DisposeAsync(); } } }
}
