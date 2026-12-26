using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickDock.Core.Models;

namespace QuickDock.Windows;

public sealed class ClipboardContent
{
    public string? Text { get; init; }
    public string? Html { get; init; }
    public byte[]? Rtf { get; init; }
    public byte[]? Png { get; init; }
    public IReadOnlyList<string>? Files { get; init; }
    /// <summary>Pide a Windows y a otros gestores que no lo guarden.</summary>
    public bool Private { get; init; }
}

public sealed class ClipboardSnapshot { internal List<(uint Format, byte[] Data)> Items { get; } = []; }

/// <summary>Única puerta al portapapeles. Todo ocurre en su propio hilo, que además es dueño de lo que se escribe.</summary>
public sealed unsafe class ClipboardService : IDisposable
{
    private const int MaxRich = 2 * 1024 * 1024, MaxSnapshot = 64 * 1024 * 1024;
    private static readonly uint Internal = Native.RegisterClipboardFormatW("QuickDock.Internal");
    private static readonly uint HtmlFmt = Native.RegisterClipboardFormatW("HTML Format");
    private static readonly uint RtfFmt = Native.RegisterClipboardFormatW("Rich Text Format");
    private static readonly uint PngFmt = Native.RegisterClipboardFormatW("PNG");
    private static readonly uint Exclude = Native.RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint CanInclude = Native.RegisterClipboardFormatW("CanIncludeInClipboardHistory");
    private static readonly uint ViewerIgnore = Native.RegisterClipboardFormatW("Clipboard Viewer Ignore");

    private readonly MessageLoop _loop;
    private readonly DispatcherTimer _debounce;
    private volatile bool _suppress;
    private uint _ignoreSeq;
    private (string App, string Title) _source;

    /// <summary>Decide si se lee, conociendo solo la app y el título. Así lo excluido nunca llega a memoria.</summary>
    public Func<string, string, bool> ShouldCapture { get; set; } = (_, _) => true;
    public Func<AppSettings> Settings { get; set; } = () => new();
    /// <summary>Se emite en el hilo del portapapeles.</summary>
    public event Action<ClipCapture>? Captured;

    public ClipboardService()
    {
        _loop = new MessageLoop("QuickDock.Clipboard", Hook);
        _debounce = _loop.Dispatcher.Invoke(() =>
        {
            Native.AddClipboardFormatListener(_loop.Hwnd);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            t.Tick += (_, _) => { t.Stop(); Capture(); };
            return t;
        });
    }

    private nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == Native.WM_RENDERFORMAT)
        {
            handled = true;
            if (_lazy.TryGetValue((uint)w, out var data)) Put((uint)w, data);
            var reader = Native.GetOpenClipboardWindow();
            var pid = reader == 0 ? 0 : WindowInfo.ProcessId(reader);
            if (pid == 0 || pid == _expected) _readAt = Environment.TickCount64; else _otherAt = Environment.TickCount64;
            return 0;
        }
        if (msg == Native.WM_RENDERALLFORMATS)
        {
            handled = true;
            if (Native.OpenClipboard(h)) { if (Native.GetClipboardOwner() == h) foreach (var (f, d) in _lazy) Put(f, d); Native.CloseClipboard(); }
            return 0;
        }
        if (msg != Native.WM_CLIPBOARDUPDATE) return 0;
        handled = true;
        if (_suppress) return 0;
        var fg = Native.GetForegroundWindow();
        var owner = Native.GetClipboardOwner();
        var app = WindowInfo.AppName(owner != 0 ? owner : fg);
        if (app.Length == 0 || app.Equals("svchost", StringComparison.OrdinalIgnoreCase)) app = WindowInfo.AppName(fg);
        _source = (app, WindowInfo.Title(fg));
        _debounce.Stop(); _debounce.Start(); // varias apps publican sus formatos en ráfaga
        return 0;
    }

    private void Capture()
    {
        if (_suppress || Native.GetClipboardSequenceNumber() == _ignoreSeq || !ShouldCapture(_source.App, _source.Title)) return;
        try
        {
            var cap = Open(() =>
            {
                if (Has(Internal) || Has(Exclude) || Has(ViewerIgnore)) return null;
                if (Has(CanInclude) && Bytes(CanInclude, 16) is { Length: >= 4 } b && BitConverter.ToInt32(b) == 0) return null;
                return Read(Settings());
            });
            if (cap is null) return;
            cap.SourceApp = _source.App; cap.SourceTitle = _source.Title;
            if (cap.ImagePng is not null && !FinishImage(cap, Settings().MaxImageMb)) return;
            Captured?.Invoke(cap);
        }
        catch (Exception e) when (e is ExternalException or IOException or NotSupportedException or FileFormatException or OverflowException or ArgumentException or OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine("Portapapeles: " + e.Message);
        }
    }

    private static ClipCapture? Read(AppSettings s)
    {
        if (Has(Native.CF_HDROP)) return s.CaptureFiles && Files() is { Count: > 0 } f ? new() { Files = f } : null;
        if (Has(Native.CF_UNICODETEXT))
        {
            var text = Text();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 5_000_000) return null;
            var c = new ClipCapture { Text = text };
            if (s.CaptureRich)
            {
                if (Bytes(HtmlFmt, MaxRich) is { } h) c.Html = Encoding.UTF8.GetString(h).TrimEnd('\0');
                c.Rtf = Bytes(RtfFmt, MaxRich);
            }
            return c;
        }
        if (!s.CaptureImages) return null;
        var max = Math.Max(1, s.MaxImageMb) * 1024L * 1024;
        if (Bytes(PngFmt, max) is { } png) return new() { ImagePng = png };
        return Bytes(Native.CF_DIB, Math.Max(max, 200L * 1024 * 1024)) is { Length: > 40 } dib ? new() { ImagePng = BmpFile(dib) } : null;
    }

    /// <summary>Fuera del bloqueo del portapapeles: normaliza a PNG y crea la miniatura.</summary>
    public static bool FinishImage(ClipCapture c, int maxMb)
    {
        var src = Decode(c.ImagePng!);
        c.Width = src.PixelWidth; c.Height = src.PixelHeight;
        if (c.ImagePng![0] == 'B') c.ImagePng = Encode(src);
        if (c.ImagePng.Length > Math.Max(1, maxMb) * 1024L * 1024) return false;
        var k = Math.Min(1, Math.Min(480.0 / src.PixelWidth, 320.0 / src.PixelHeight));
        c.ThumbnailPng = k < 1 ? Encode(new TransformedBitmap(src, new ScaleTransform(k, k))) : c.ImagePng;
        return true;
    }

    private static BitmapSource Decode(byte[] data)
    {
        using var ms = new MemoryStream(data);
        return BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
    }
    private static byte[] Encode(BitmapSource s)
    {
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(s));
        using var ms = new MemoryStream(); e.Save(ms); return ms.ToArray();
    }

    private static byte[] BmpFile(byte[] dib)
    {
        int header = BitConverter.ToInt32(dib, 0), bits = BitConverter.ToInt16(dib, 14), comp = BitConverter.ToInt32(dib, 16), used = BitConverter.ToInt32(dib, 32);
        var offset = 14 + header + (header == 40 && comp == 3 ? 12 : 0) + (bits <= 8 ? (used == 0 ? 1 << bits : used) * 4 : 0);
        var f = new byte[14 + dib.Length];
        f[0] = (byte)'B'; f[1] = (byte)'M';
        BitConverter.TryWriteBytes(f.AsSpan(2), f.Length); BitConverter.TryWriteBytes(f.AsSpan(10), offset);
        dib.CopyTo(f, 14);
        return f;
    }

    // ── Operaciones públicas ──────────────────────────────────────────────

    public string? GetText() => _loop.Dispatcher.Invoke(() => Try(() => Open(() => Has(Native.CF_UNICODETEXT) ? Text() : null)));

    /// <summary>Imagen copiada, en PNG. También si lo copiado es un archivo de imagen.</summary>
    public byte[]? GetImage()
    {
        var (raw, file) = _loop.Dispatcher.Invoke(() => Try(() => Open(() => Has(Native.CF_HDROP) && Files().FirstOrDefault(Images.IsImage) is { } f ? (null, f) : (Bytes(PngFmt, 200L << 20) ?? (Bytes(Native.CF_DIB, 400L << 20) is { Length: > 40 } d ? BmpFile(d) : null), (string?)null))));
        try { if (file is not null) return File.ReadAllBytes(file); return raw is null ? null : raw[0] == 'B' ? Encode(Decode(raw)) : raw; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ExternalException or ArgumentException) { return null; }
    }
    public IReadOnlyList<string> GetFiles() => _loop.Dispatcher.Invoke(() => Try(() => Open(() => Has(Native.CF_HDROP) ? Files() : []))) ?? [];

    /// <summary>Envuelve HTML en el formato que esperan Word y los correos, con sus posiciones en bytes.</summary>
    public static string HtmlFormat(string fragment)
    {
        const string head = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n", a = "<html><body><!--StartFragment-->", b = "<!--EndFragment--></body></html>";
        var h = string.Format(head, 0, 0, 0, 0).Length; var n = Encoding.UTF8.GetByteCount(fragment);
        return string.Format(head, h, h + a.Length + n + b.Length, h + a.Length, h + a.Length + n) + a + fragment + b;
    }

    public void Set(ClipboardContent c) => Set(c, false);

    private readonly Dictionary<uint, byte[]> _lazy = [];
    private uint _expected;
    private long _readAt, _otherAt; // solo se comparan con 0 y con el reloj

    /// <summary>
    /// Ofrece el contenido sin entregarlo: Windows avisa cuando alguien lo lee. Así se sabe que la app ya pegó,
    /// en lugar de suponerlo por tiempo.
    /// </summary>
    public void Offer(ClipboardContent c, nint target)
    {
        _expected = WindowInfo.ProcessId(target); Volatile.Write(ref _readAt, 0); Volatile.Write(ref _otherAt, 0);
        Set(c, true);
    }

    /// <summary>Espera a que la app de destino lea lo ofrecido. false si no lo hizo a tiempo.</summary>
    public bool WaitRead(int timeoutMs)
    {
        var start = Environment.TickCount64;
        while (Environment.TickCount64 - start < timeoutMs)
        {
            var now = Environment.TickCount64;
            // Tras la lectura, un margen por si pide más formatos
            if (Volatile.Read(ref _readAt) is var r and > 0 && now - r > 80) return true;
            // Lo leyó otro programa: ya no habrá aviso, solo queda dar un margen amplio
            if (Volatile.Read(ref _otherAt) is var o and > 0 && now - o > 900) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private void Set(ClipboardContent c, bool lazy) => _loop.Dispatcher.Invoke(() =>
    {
        void Put(uint f, byte[] d) { if (lazy) { _lazy[f] = d; Native.SetClipboardData(f, 0); } else ClipboardService.Put(f, d); }
        byte[]? dib = c.Png is null ? null : Dib(c.Png);
        Open(() =>
        {
            Native.EmptyClipboard();
            _lazy.Clear();
            if (c.Text is not null) Put(Native.CF_UNICODETEXT, Encoding.Unicode.GetBytes(c.Text.ReplaceLineEndings("\r\n") + "\0"));
            if (c.Html is not null) Put(HtmlFmt, Encoding.UTF8.GetBytes(c.Html + "\0"));
            if (c.Rtf is not null) Put(RtfFmt, c.Rtf);
            if (c.Png is not null) { Put(PngFmt, c.Png); Put(Native.CF_DIB, dib!); }
            if (c.Files is { Count: > 0 }) Put(Native.CF_HDROP, DropFiles(c.Files));
            ClipboardService.Put(Internal, [1]);
            if (c.Private || lazy) { ClipboardService.Put(Exclude, [1]); ClipboardService.Put(CanInclude, [0, 0, 0, 0]); }
            return true;
        });
    });

    public ClipboardSnapshot Snapshot() => _loop.Dispatcher.Invoke(() =>
    {
        var s = new ClipboardSnapshot();
        Try(() => Open(() =>
        {
            long total = 0;
            var name = new StringBuilder(128);
            for (var f = Native.EnumClipboardFormats(0); f != 0; f = Native.EnumClipboardFormats(f))
            {
                // Formatos que no son memoria global, o que solo tienen sentido para su dueño original
                if (f is Native.CF_BITMAP or Native.CF_METAFILEPICT or Native.CF_PALETTE or Native.CF_ENHMETAFILE or (>= 0x80 and <= 0x8E) or (>= 0x200 and <= 0x3FF)) continue;
                name.Clear();
                if (f >= 0xC000 && Native.GetClipboardFormatNameW(f, name, name.Capacity) > 0 && name.ToString() is "DataObject" or "Ole Private Data") continue;
                if (Bytes(f, MaxSnapshot - total) is not { } b) continue;
                total += b.Length;
                s.Items.Add((f, b));
            }
            return true;
        }));
        return s;
    });

    public void Restore(ClipboardSnapshot s) => _loop.Dispatcher.Invoke(() => Try(() => Open(() =>
    {
        Native.EmptyClipboard();
        foreach (var (f, d) in s.Items) Put(f, d);
        if (!Has(Internal)) Put(Internal, [1]);
        return true;
    })));

    /// <summary>Deja de vigilar mientras QuickDock copia una selección por su cuenta.</summary>
    public void Suppress(bool on) => _loop.Dispatcher.Invoke(() =>
    {
        _suppress = on;
        _debounce.Stop();
        if (!on) _ignoreSeq = Native.GetClipboardSequenceNumber();
    });

    public static uint Sequence => Native.GetClipboardSequenceNumber();

    // ── Bajo nivel ────────────────────────────────────────────────────────

    private static T? Try<T>(Func<T> f) { try { return f(); } catch (ExternalException) { return default; } }

    private T Open<T>(Func<T> work)
    {
        for (var i = 0; !Native.OpenClipboard(_loop.Hwnd); i++)
        {
            if (i == 20) throw new ExternalException("Otra aplicación está usando el portapapeles.");
            Thread.Sleep(10 + i * 2);
        }
        try { return work(); } finally { Native.CloseClipboard(); }
    }

    private static bool Has(uint f) => Native.IsClipboardFormatAvailable(f);

    private static byte[]? Bytes(uint f, long max)
    {
        if (!Has(f)) return null;
        var h = Native.GetClipboardData(f);
        if (h == 0) return null;
        var n = (long)Native.GlobalSize(h);
        if (n == 0 || n > max) return null;
        var p = Native.GlobalLock(h);
        if (p == null) return null;
        try { return new ReadOnlySpan<byte>(p, (int)n).ToArray(); } finally { Native.GlobalUnlock(h); }
    }

    private static string Text()
    {
        var b = Bytes(Native.CF_UNICODETEXT, 200L * 1024 * 1024);
        if (b is null) return "";
        var s = MemoryMarshal.Cast<byte, char>(b);
        var end = s.IndexOf('\0');
        return new string(end >= 0 ? s[..end] : s);
    }

    private static List<string> Files()
    {
        var h = Native.GetClipboardData(Native.CF_HDROP);
        var list = new List<string>();
        if (h == 0) return list;
        var n = Native.DragQueryFileW(h, 0xFFFFFFFF, null, 0);
        for (uint i = 0; i < Math.Min(n, 1000); i++)
        {
            var len = Native.DragQueryFileW(h, i, null, 0) + 1;
            var buf = new char[len];
            fixed (char* p = buf) Native.DragQueryFileW(h, i, p, len);
            list.Add(new string(buf, 0, (int)len - 1));
        }
        return list;
    }

    private static void Put(uint f, byte[] d)
    {
        var h = Native.GlobalAlloc(2, (nuint)d.Length);
        if (h == 0) return;
        d.CopyTo(new Span<byte>(Native.GlobalLock(h), d.Length));
        Native.GlobalUnlock(h);
        if (Native.SetClipboardData(f, h) == 0) Native.GlobalFree(h);
    }

    private static byte[] DropFiles(IReadOnlyList<string> files)
    {
        var names = Encoding.Unicode.GetBytes(string.Join('\0', files) + "\0\0");
        var b = new byte[20 + names.Length];
        b[0] = 20; b[16] = 1; // desplazamiento y nombres Unicode
        names.CopyTo(b, 20);
        return b;
    }

    /// <summary>CF_DIB no tiene transparencia fiable: se compone sobre blanco para quien no lea PNG.</summary>
    private static byte[] Dib(byte[] png)
    {
        var s = new FormatConvertedBitmap(Decode(png), PixelFormats.Bgra32, null, 0);
        int w = s.PixelWidth, h = s.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        s.CopyPixels(px, stride, 0);
        var o = new byte[40 + px.Length];
        BitConverter.TryWriteBytes(o.AsSpan(0), 40); BitConverter.TryWriteBytes(o.AsSpan(4), w); BitConverter.TryWriteBytes(o.AsSpan(8), h);
        o[12] = 1; o[14] = 32; BitConverter.TryWriteBytes(o.AsSpan(20), px.Length);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < stride; x += 4)
            {
                int i = y * stride + x, j = 40 + (h - 1 - y) * stride + x, a = px[i + 3];
                for (var c = 0; c < 3; c++) o[j + c] = (byte)((px[i + c] * a + 255 * (255 - a)) / 255);
                o[j + 3] = 255;
            }
        return o;
    }

    public void Dispose()
    {
        _loop.Dispatcher.Invoke(() => Native.RemoveClipboardFormatListener(_loop.Hwnd));
        _loop.Dispose();
    }
}
