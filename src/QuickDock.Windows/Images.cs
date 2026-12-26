using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickDock.Core.Tools;
using SkiaSharp;

namespace QuickDock.Windows;

public sealed record ImageInfo(string Format, int Width, int Height, int Frames, long Bytes);

/// <summary>Una receta de edición. Se aplica en este orden: recorte, giro, volteo, fondo y tamaño.</summary>
public sealed record ImageEdit
{
    /// <summary>En píxeles de la imagen original.</summary>
    public Int32Rect? Crop { get; init; }
    public int Rotate { get; init; }
    public bool FlipH { get; init; }
    public bool FlipV { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    /// <summary>Con ancho y alto, la imagen se ajusta dentro sin deformarse.</summary>
    public bool KeepRatio { get; init; } = true;
    /// <summary>No ampliar: el tamaño pedido es un máximo.</summary>
    public bool OnlyShrink { get; init; }
    /// <summary>Quita el fondo liso que toca los bordes. Tolerancia de 1 a 100; 0 = no.</summary>
    public int ClearBackground { get; init; }
    /// <summary>Color que se pone detrás de lo transparente.</summary>
    public Rgba? Background { get; init; }
}

/// <summary>Skia para decodificar, transformar y codificar PNG, JPG y WEBP; Windows (WIC) para TIFF, BMP y GIF. Todo admite hilos de fondo.</summary>
public static class Images
{
    public static readonly IReadOnlyList<string> Formats = ["png", "jpg", "webp", "bmp", "gif", "tiff", "ico"];
    public static readonly IReadOnlyList<int> IcoSizes = [16, 24, 32, 48, 64, 128, 256];
    public const string OpenFilter = "Imágenes|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.ico";
    private const long MaxPixels = 100_000_000;
    public static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".ico";
    public static bool HasQuality(string format) => format is "jpg" or "webp";

    public static ImageInfo Info(byte[] data)
    {
        using var ms = new MemoryStream(data);
        using (var c = SKCodec.Create(ms)) if (c is not null)
        {
            var swap = (int)c.EncodedOrigin >= 5;
            return new(c.EncodedFormat.ToString().ToUpperInvariant().Replace("JPEG", "JPG"), swap ? c.Info.Height : c.Info.Width, swap ? c.Info.Width : c.Info.Height, Math.Max(1, c.FrameCount), data.LongLength);
        }
        var d = Wic(data); return new(d.CodecInfo?.FriendlyName.Split(' ')[0].ToUpperInvariant() ?? "", d.Frames[0].PixelWidth, d.Frames[0].PixelHeight, d.Frames.Count, data.LongLength);
    }
    private static BitmapDecoder Wic(byte[] data)
    {
        try { return BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or COMException or OverflowException or ArgumentException) { throw new FormatException("No es una imagen compatible o está dañada"); }
    }

    /// <summary>Decodifica en sRGB y ya girada según la cámara.</summary>
    public static SKBitmap Load(byte[] data)
    {
        using var ms = new MemoryStream(data); using var c = SKCodec.Create(ms);
        if (c is null) return FromSource(Wic(data).Frames[0]);
        if ((long)c.Info.Width * c.Info.Height > MaxPixels) throw new FormatException("La imagen pasa de 100 megapíxeles");
        var info = new SKImageInfo(c.Info.Width, c.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()); var b = new SKBitmap(info);
        if (c.GetPixels(info, b.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) { b.Dispose(); throw new FormatException("La imagen está dañada"); }
        if (c.EncodedOrigin == SKEncodedOrigin.TopLeft) return b;
        using (b) return Upright(b, c.EncodedOrigin);
    }
    private static SKBitmap Upright(SKBitmap b, SKEncodedOrigin o)
    {
        var swap = (int)o >= 5; var r = new SKBitmap(new SKImageInfo(swap ? b.Height : b.Width, swap ? b.Width : b.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(r); float w = b.Width, h = b.Height;
        c.SetMatrix(o switch { SKEncodedOrigin.TopRight => new(-1, 0, w, 0, 1, 0, 0, 0, 1), SKEncodedOrigin.BottomRight => new(-1, 0, w, 0, -1, h, 0, 0, 1), SKEncodedOrigin.BottomLeft => new(1, 0, 0, 0, -1, h, 0, 0, 1), SKEncodedOrigin.LeftTop => new(0, 1, 0, 1, 0, 0, 0, 0, 1), SKEncodedOrigin.RightTop => new(0, -1, h, 1, 0, 0, 0, 0, 1), SKEncodedOrigin.RightBottom => new(0, -1, h, -1, 0, w, 0, 0, 1), _ => new(0, 1, 0, -1, 0, w, 0, 0, 1) });
        c.DrawBitmap(b, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest)); return r;
    }

    public static SKBitmap FromSource(BitmapSource s)
    {
        if ((long)s.PixelWidth * s.PixelHeight > MaxPixels) throw new FormatException("La imagen pasa de 100 megapíxeles");
        var p = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0); var b = new SKBitmap(new SKImageInfo(p.PixelWidth, p.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        p.CopyPixels(Int32Rect.Empty, b.GetPixels(), b.ByteCount, b.RowBytes); return b;
    }
    public static BitmapSource ToSource(SKBitmap b) { var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Pbgra32, null, b.GetPixels(), b.ByteCount, b.RowBytes); s.Freeze(); return s; }

    /// <summary>Tamaño final sin procesar la imagen.</summary>
    public static (int W, int H) SizeOf(int w, int h, ImageEdit e)
    {
        if (e.Crop is { } c) (w, h) = (c.Width, c.Height);
        if (e.Rotate % 180 != 0) (w, h) = (h, w);
        double kx = e.Width is > 0 and var a ? a / (double)w : double.NaN, ky = e.Height is > 0 and var b ? b / (double)h : double.NaN;
        if (double.IsNaN(kx) && double.IsNaN(ky)) return (w, h);
        if (e.KeepRatio || double.IsNaN(kx) || double.IsNaN(ky)) kx = ky = double.IsNaN(kx) ? ky : double.IsNaN(ky) ? kx : Math.Min(kx, ky);
        if (e.OnlyShrink) (kx, ky) = (Math.Min(1, kx), Math.Min(1, ky));
        return (Math.Max(1, (int)Math.Round(w * kx)), Math.Max(1, (int)Math.Round(h * ky)));
    }

    public static SKBitmap Apply(SKBitmap src, ImageEdit e, CancellationToken ct = default)
    {
        var crop = e.Crop is { } q ? new SKRectI(Math.Clamp(q.X, 0, src.Width - 1), Math.Clamp(q.Y, 0, src.Height - 1), Math.Clamp(q.X + q.Width, 1, src.Width), Math.Clamp(q.Y + q.Height, 1, src.Height)) : new SKRectI(0, 0, src.Width, src.Height);
        if (crop.Width < 1 || crop.Height < 1) throw new FormatException("El recorte queda fuera de la imagen");
        var (w, h) = SizeOf(src.Width, src.Height, e with { Crop = new(crop.Left, crop.Top, crop.Width, crop.Height) });
        if ((long)w * h > MaxPixels) throw new FormatException("El resultado pasaría de 100 megapíxeles");
        SKBitmap? cut = null;
        try
        {
            if (e.ClearBackground > 0) { cut = new SKBitmap(new SKImageInfo(crop.Width, crop.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var cc = new SKCanvas(cut)) cc.DrawBitmap(src, -crop.Left, -crop.Top, new SKSamplingOptions(SKFilterMode.Nearest)); Clear(cut, e.ClearBackground, ct); crop = new(0, 0, crop.Width, crop.Height); }
            ct.ThrowIfCancellationRequested();
            var r = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(r); c.Clear(e.Background is { } g ? new SKColor(g.R, g.G, g.B, g.A) : SKColors.Transparent);
            c.Translate(w / 2f, h / 2f); c.Scale(e.FlipH ? -1 : 1, e.FlipV ? -1 : 1); c.RotateDegrees(e.Rotate); var (tw, th) = e.Rotate % 180 != 0 ? ((float)h, (float)w) : (w, h);
            using var image = SKImage.FromBitmap(cut ?? src); var same = Math.Abs(tw - crop.Width) < 0.5 && Math.Abs(th - crop.Height) < 0.5; var small = tw < crop.Width || th < crop.Height;
            // Mipmaps al reducir (sin dientes de sierra) y cúbica al ampliar; sin escala, copia exacta
            c.DrawImage(image, new SKRect(crop.Left, crop.Top, crop.Right, crop.Bottom), new SKRect(-tw / 2, -th / 2, tw / 2, th / 2), same ? new SKSamplingOptions(SKFilterMode.Nearest) : small ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.Mitchell));
            return r;
        }
        finally { cut?.Dispose(); }
    }

    /// <summary>Relleno desde los bordes: solo desaparece lo parecido al fondo que está unido a él.</summary>
    private static unsafe void Clear(SKBitmap b, int tolerance, CancellationToken ct)
    {
        int w = b.Width, h = b.Height; var p = (uint*)b.GetPixels(); var limit = tolerance * 4.42; limit *= limit;
        var corners = new[] { p[0], p[w - 1], p[(h - 1) * w], p[h * w - 1] }; var back = corners.GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key;
        bool Like(uint x) { if (x >> 24 == 0) return true; int r = (int)(x >> 16 & 255) - (int)(back >> 16 & 255), g = (int)(x >> 8 & 255) - (int)(back >> 8 & 255), l = (int)(x & 255) - (int)(back & 255); return r * r + g * g + l * l <= limit; }
        var seen = new bool[w * h]; var todo = new Stack<int>(); void Push(int i) { if (!seen[i] && Like(p[i])) { seen[i] = true; todo.Push(i); } }
        for (var x = 0; x < w; x++) { Push(x); Push((h - 1) * w + x); } for (var y = 0; y < h; y++) { Push(y * w); Push(y * w + w - 1); }
        var n = 0;
        while (todo.TryPop(out var i)) { if ((++n & 0xFFFFF) == 0) ct.ThrowIfCancellationRequested(); p[i] = 0; int x = i % w, y = i / w; if (x > 0) Push(i - 1); if (x < w - 1) Push(i + 1); if (y > 0) Push(i - w); if (y < h - 1) Push(i + w); }
        b.NotifyPixelsChanged();
    }

    /// <param name="sizes">Solo para ICO: resoluciones que incluye.</param>
    public static byte[] Encode(SKBitmap b, string format, int quality = 85, IReadOnlyList<int>? sizes = null)
    {
        quality = Math.Clamp(quality, 1, 100);
        switch (format)
        {
            case "png": return Skia(b, SKEncodedImageFormat.Png, 100);
            case "webp": if (b.Width > 16383 || b.Height > 16383) throw new FormatException("WEBP admite hasta 16.383 píxeles por lado"); return Skia(b, SKEncodedImageFormat.Webp, quality);
            case "jpg": using (var o = Opaque(b)) return Skia(o, SKEncodedImageFormat.Jpeg, quality);
            case "bmp": using (var o = Opaque(b)) return Save(new BmpBitmapEncoder(), new FormatConvertedBitmap(ToSource(o), PixelFormats.Bgr24, null, 0));
            case "tiff": return Save(new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw }, new FormatConvertedBitmap(ToSource(b), PixelFormats.Bgra32, null, 0));
            case "gif": return Gif(b);
            case "ico": return Ico(b, sizes is { Count: > 0 } ? sizes : IcoSizes);
            default: throw new ArgumentException(format);
        }
    }
    private static byte[] Skia(SKBitmap b, SKEncodedImageFormat f, int q) { using var i = SKImage.FromBitmap(b); using var d = i.Encode(f, q) ?? throw new FormatException("No se pudo codificar la imagen"); return d.ToArray(); }
    private static byte[] Save(BitmapEncoder e, BitmapSource s) { e.Frames.Add(BitmapFrame.Create(s)); using var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
    private static byte[] Gif(SKBitmap b)
    {
        BitmapSource src = ToSource(b); if (!HasAlpha(b)) return Save(new GifBitmapEncoder(), new FormatConvertedBitmap(src, PixelFormats.Indexed8, new BitmapPalette(src, 256), 0));
        // GIF solo tiene un color transparente: se reserva el último índice y se asigna a mano
        BitmapSource solid; using (var o = Opaque(b)) solid = ToSource(o);
        var colors = new BitmapPalette(solid, 255).Colors.ToList(); var idx = new FormatConvertedBitmap(solid, PixelFormats.Indexed8, new BitmapPalette(colors), 0);
        var px = new byte[b.Width * b.Height]; idx.CopyPixels(px, b.Width, 0); var argb = Pixels(b); while (colors.Count < 255) colors.Add(Colors.Black); colors.Add(Colors.Transparent);
        for (var i = 0; i < px.Length; i++) if (argb[i * 4 + 3] < 128) px[i] = 255;
        var meta = new BitmapMetadata("gif"); meta.SetQuery("/grctlext/TransparencyFlag", true); meta.SetQuery("/grctlext/TransparentColorIndex", (byte)255);
        var e = new GifBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Indexed8, new BitmapPalette(colors), px, b.Width), null, meta, null));
        using var m = new MemoryStream(); e.Save(m); var d = m.ToArray();
        // El codificador de Windows a veces ignora la marca: se comprueba en el bloque de control gráfico
        for (var i = 0; i + 6 < d.Length; i++) if (d[i] == 0x21 && d[i + 1] == 0xF9 && d[i + 2] == 4) { d[i + 3] |= 1; d[i + 6] = 255; break; }
        return d;
    }
    public static unsafe bool HasAlpha(SKBitmap b) { var p = (byte*)b.GetPixels(); for (long i = 3, n = b.ByteCount; i < n; i += 4) if (p[i] < 255) return true; return false; }
    /// <summary>Sobre blanco: JPG y BMP no guardan transparencia y sin esto saldría negro.</summary>
    private static SKBitmap Opaque(SKBitmap b) { var r = new SKBitmap(new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(r); c.Clear(SKColors.White); c.DrawBitmap(b, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest)); return r; }

    private static byte[] Ico(SKBitmap b, IReadOnlyList<int> sizes)
    {
        var parts = sizes.Where(s => s is >= 8 and <= 256).Distinct().Order().Select(s =>
        {
            using var r = new SKBitmap(new SKImageInfo(s, s, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(r)) { c.Clear(SKColors.Transparent); var k = Math.Min(s / (float)b.Width, s / (float)b.Height); float w = b.Width * k, h = b.Height * k; using var i = SKImage.FromBitmap(b); c.DrawImage(i, new SKRect(0, 0, b.Width, b.Height), new SKRect((s - w) / 2, (s - h) / 2, (s + w) / 2, (s + h) / 2), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)); }
            return (Size: s, Data: Skia(r, SKEncodedImageFormat.Png, 100));
        }).ToList();
        using var m = new MemoryStream(); using var o = new BinaryWriter(m); o.Write((ushort)0); o.Write((ushort)1); o.Write((ushort)parts.Count); var at = 6 + 16 * parts.Count;
        foreach (var (s, d) in parts) { o.Write((byte)(s & 255)); o.Write((byte)(s & 255)); o.Write((ushort)0); o.Write((ushort)1); o.Write((ushort)32); o.Write(d.Length); o.Write(at); at += d.Length; }
        foreach (var (_, d) in parts) o.Write(d);
        return m.ToArray();
    }

    /// <summary>Cada fotograma completo, ya compuesto sobre los anteriores.</summary>
    public static IEnumerable<SKBitmap> Frames(byte[] data)
    {
        using var ms = new MemoryStream(data); using var c = SKCodec.Create(ms) ?? throw new FormatException("No es una imagen animada");
        if ((long)c.Info.Width * c.Info.Height > MaxPixels) throw new FormatException("La imagen pasa de 100 megapíxeles");
        var info = new SKImageInfo(c.Info.Width, c.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        for (var i = 0; i < Math.Max(1, c.FrameCount); i++) { var b = new SKBitmap(info); if (c.GetPixels(info, b.GetPixels(), new SKCodecOptions(i)) != SKCodecResult.Success) { b.Dispose(); yield break; } yield return b; }
    }

    /// <summary>Muestra de píxeles para extraer una paleta.</summary>
    public static int[] Sample(byte[] data, int side = 120)
    {
        using var b = Load(data); using var s = Apply(b, new() { Width = side, Height = side, OnlyShrink = true }); var p = new int[s.Width * s.Height];
        for (var y = 0; y < s.Height; y++) for (var x = 0; x < s.Width; x++) p[y * s.Width + x] = unchecked((int)(uint)s.GetPixel(x, y));
        return p;
    }

    public static byte[] Pixels(SKBitmap b) { var p = new byte[b.Width * b.Height * 4]; for (var y = 0; y < b.Height; y++) Marshal.Copy(b.GetPixels() + y * b.RowBytes, p, y * b.Width * 4, b.Width * 4); return p; }
    /// <summary>Lee códigos QR. Una foto muy grande se reduce antes: el código sigue siendo legible y tarda mucho menos.</summary>
    public static List<string> ReadQr(byte[] image)
    {
        using var b = Load(image);
        if (Math.Max(b.Width, b.Height) > 1600) { using var s = Apply(b, new() { Width = 1600, Height = 1600, OnlyShrink = true }); if (QrCode.Read(Pixels(s), s.Width, s.Height) is { Count: > 0 } hit) return hit; }
        return QrCode.Read(Pixels(b), b.Width, b.Height);
    }

    /// <summary>Dibuja el QR con módulos de tamaño entero, para que los bordes queden nítidos.</summary>
    public static byte[] DrawQr(bool[,] m, int size, int margin, Rgba dark, Rgba light, byte[]? logo = null, double logoSize = 0.2)
    {
        var n = m.GetLength(0); var cell = Math.Max(1, size / (n + margin * 2)); var side = Math.Max(size, cell * (n + margin * 2)); var at = (side - cell * n) / 2;
        using var b = new SKBitmap(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(b); c.Clear(new SKColor(light.R, light.G, light.B, light.A)); using var p = new SKPaint { Color = new SKColor(dark.R, dark.G, dark.B, dark.A), IsAntialias = false };
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) if (m[x, y]) c.DrawRect(at + x * cell, at + y * cell, cell, cell, p);
        if (logo is not null)
        {
            using var l = Load(logo); var w = (float)(cell * n * logoSize); var o = (side - w) / 2; var pad = w * 0.1f; using var bg = new SKPaint { Color = new SKColor(light.R, light.G, light.B), IsAntialias = true }; c.DrawRoundRect(o - pad, o - pad, w + pad * 2, w + pad * 2, pad * 2, pad * 2, bg);
            var k = Math.Min(w / l.Width, w / l.Height); float lw = l.Width * k, lh = l.Height * k; using var i = SKImage.FromBitmap(l); c.DrawImage(i, new SKRect(0, 0, l.Width, l.Height), new SKRect((side - lw) / 2, (side - lh) / 2, (side + lw) / 2, (side + lh) / 2), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        return Skia(b, SKEncodedImageFormat.Png, 100);
    }
}
