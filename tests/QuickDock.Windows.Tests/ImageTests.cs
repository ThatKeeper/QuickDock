using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using QuickDock.Core.Tools;
using QuickDock.Windows;
using SkiaSharp;

namespace QuickDock.Windows.Tests;

public class ImageTests
{
    /// <summary>Rojo con el cuarto superior izquierdo azul.</summary>
    private static SKBitmap Sample(int w = 80, int h = 40)
    {
        var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(b); c.Clear(SKColors.Red);
        using var p = new SKPaint { Color = SKColors.Blue }; c.DrawRect(0, 0, w / 2, h / 2, p); return b;
    }
    private static bool Near(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) < 40 && Math.Abs(a.Green - b.Green) < 40 && Math.Abs(a.Blue - b.Blue) < 40;

    [Theory] [InlineData("png")] [InlineData("jpg")] [InlineData("webp")] [InlineData("bmp")] [InlineData("gif")] [InlineData("tiff")] [InlineData("ico")]
    public void EveryFormatComesBack(string f)
    {
        using var s = Sample(256, 256); var d = Images.Encode(s, f); using var b = Images.Load(d);
        Assert.True(Near(b.GetPixel(b.Width / 4, b.Height / 4), SKColors.Blue)); Assert.True(Near(b.GetPixel(b.Width * 3 / 4, b.Height * 3 / 4), SKColors.Red));
        var i = Images.Info(d); Assert.Equal(b.Width, i.Width); Assert.Equal(256, i.Width); Assert.Equal(d.Length, i.Bytes);
    }

    [Theory] [InlineData("png", 0)] [InlineData("webp", 0)] [InlineData("tiff", 0)] [InlineData("gif", 0)] [InlineData("jpg", 255)] [InlineData("bmp", 255)]
    public void TransparencyIsKeptOrGoesWhite(string f, int alpha)
    {
        using var b = new SKBitmap(new SKImageInfo(40, 40, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.Transparent); using var p = new SKPaint { Color = SKColors.Green }; c.DrawRect(20, 0, 20, 40, p); }
        using var r = Images.Load(Images.Encode(b, f)); var x = r.GetPixel(5, 20); Assert.Equal(alpha, x.Alpha); if (alpha == 255) Assert.True(Near(x, SKColors.White));
        Assert.Equal(255, r.GetPixel(30, 20).Alpha);
    }

    [Fact]
    public void Sizes()
    {
        Assert.Equal((1920, 960), Images.SizeOf(4000, 2000, new() { Width = 1920, OnlyShrink = true })); Assert.Equal((800, 400), Images.SizeOf(800, 400, new() { Width = 1920, OnlyShrink = true })); Assert.Equal((100, 50), Images.SizeOf(800, 400, new() { Width = 100, Height = 100 }));
        Assert.Equal((100, 100), Images.SizeOf(800, 400, new() { Width = 100, Height = 100, KeepRatio = false })); Assert.Equal((50, 100), Images.SizeOf(800, 400, new() { Rotate = 90, Height = 100 })); Assert.Equal((10, 20), Images.SizeOf(800, 400, new() { Crop = new(0, 0, 10, 20) })); Assert.Equal((1, 1), Images.SizeOf(5000, 1, new() { Width = 1 }));
    }

    [Fact]
    public void RotateFlipAndCropMoveTheRightCorner()
    {
        using var s = Sample();
        using (var r = Images.Apply(s, new() { Rotate = 90 })) { Assert.Equal((40, 80), (r.Width, r.Height)); Assert.Equal(SKColors.Blue, r.GetPixel(30, 10)); Assert.Equal(SKColors.Red, r.GetPixel(5, 10)); }
        using (var r = Images.Apply(s, new() { Rotate = 270 })) Assert.Equal(SKColors.Blue, r.GetPixel(5, 75));
        using (var r = Images.Apply(s, new() { FlipH = true })) Assert.Equal(SKColors.Blue, r.GetPixel(75, 5));
        using (var r = Images.Apply(s, new() { FlipV = true })) Assert.Equal(SKColors.Blue, r.GetPixel(5, 35));
        using (var r = Images.Apply(s, new() { Crop = new(40, 20, 40, 20) })) { Assert.Equal((40, 20), (r.Width, r.Height)); Assert.Equal(SKColors.Red, r.GetPixel(0, 0)); }
        using (var r = Images.Apply(s, new() { Crop = new(30, 0, 500, 500) })) Assert.Equal((50, 40), (r.Width, r.Height));
        using (var r = Images.Apply(s, new() { Width = 40 })) { Assert.Equal(20, r.Height); Assert.True(Near(r.GetPixel(5, 5), SKColors.Blue)); }
    }

    [Fact]
    public void OnlyTheConnectedBackgroundDisappears()
    {
        using var b = new SKBitmap(new SKImageInfo(50, 50, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.White); using var p = new SKPaint { Color = SKColors.Black }; c.DrawRect(10, 10, 30, 30, p); p.Color = SKColors.White; c.DrawRect(20, 20, 10, 10, p); }
        using (var r = Images.Apply(b, new() { ClearBackground = 10 })) { Assert.Equal(0, r.GetPixel(2, 2).Alpha); Assert.Equal(SKColors.Black, r.GetPixel(12, 12)); Assert.Equal(SKColors.White, r.GetPixel(25, 25)); }
        using (var r = Images.Apply(b, new() { ClearBackground = 10, Background = new(0, 255, 0) })) Assert.Equal(new SKColor(0, 255, 0), r.GetPixel(2, 2));
        Assert.Equal(SKColors.White, b.GetPixel(2, 2));
    }

    [Fact]
    public void QualityChangesSizeAndLimitsAreExplained()
    {
        using var b = new SKBitmap(new SKImageInfo(300, 300, SKColorType.Bgra8888, SKAlphaType.Premul)); var r = new Random(1); for (var y = 0; y < 300; y++) for (var x = 0; x < 300; x++) b.SetPixel(x, y, new((byte)r.Next(256), (byte)(x % 256), (byte)(y % 256)));
        foreach (var f in new[] { "jpg", "webp" }) Assert.True(Images.Encode(b, f, 20).Length < Images.Encode(b, f, 95).Length * 0.7);
        Assert.Throws<FormatException>(() => Images.Load([1, 2, 3, 4])); Assert.Throws<FormatException>(() => Images.Load([])); Assert.Throws<FormatException>(() => Images.Apply(b, new() { Width = 100_000 }));
    }

    [Fact]
    public void AnimatedGifGivesFullFrames()
    {
        var e = new GifBitmapEncoder(); foreach (var c in new[] { SKColors.Red, SKColors.Lime, SKColors.Blue }) { using var b = new SKBitmap(new SKImageInfo(20, 20, SKColorType.Bgra8888, SKAlphaType.Premul)); b.Erase(c); e.Frames.Add(BitmapFrame.Create(Images.ToSource(b))); }
        using var m = new MemoryStream(); e.Save(m); Assert.Equal(3, Images.Info(m.ToArray()).Frames);
        var l = Images.Frames(m.ToArray()).ToList(); Assert.Equal([SKColors.Red, SKColors.Lime, SKColors.Blue], l.Select(f => f.GetPixel(10, 10))); l.ForEach(f => f.Dispose());
    }

    [Fact]
    public void IconsCarryEverySize()
    {
        using var s = Sample(); var d = Images.Encode(s, "ico", sizes: [16, 32, 256]); var dec = BitmapDecoder.Create(new MemoryStream(d), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); Assert.Equal([16, 32, 256], dec.Frames.Select(f => f.PixelWidth).Order());
    }

    [Theory] [InlineData("https://ejemplo.com/ñ?a=1&b=2", 512, false)] [InlineData("Línea uno\nlínea dos 🙂", 300, false)] [InlineData("WIFI:T:WPA;S:Casa;P:clave;;", 600, true)]
    public void QrIsReadable(string text, int size, bool logo)
    {
        using var l = Sample(64, 64); var png = logo ? Images.Encode(l, "png") : null; var m = QrCode.Matrix(text, QrLevel.H);
        var img = Images.DrawQr(m, size, 4, new(40, 20, 90), new(255, 255, 255), png); Assert.Equal([text], Images.ReadQr(img)); Assert.Equal([text], Images.ReadQr(Images.DrawQr(m, size, 4, new(0, 0, 0), new(255, 255, 255, 0)))); 
        using var b = Images.Load(img); using var t = Images.Apply(b, new() { Rotate = 90 }); Assert.Equal([text], Images.ReadQr(Images.Encode(t, "jpg", 70)));
        Assert.StartsWith("<svg", QrCode.Svg(m, 4, new(0, 0, 0), new(255, 255, 255), png)); System.Xml.Linq.XDocument.Parse(QrCode.Svg(m, 4, new(0, 0, 0), new(255, 255, 255), png));
    }
    [Fact] public void QrLimits() { Assert.Throws<FormatException>(() => QrCode.Matrix(new string('x', 5000), QrLevel.L)); using var b = Sample(); Assert.Empty(Images.ReadQr(Images.Encode(b, "png"))); }

    [Fact]
    public void ScreenCaptureHasTheRightShape()
    {
        var s = ScreenPicker.Capture(100, 100); Assert.Equal(ScreenPicker.Size * ScreenPicker.Size, s.Pixels.Length); Assert.Equal(255, s.Color.A);
        Assert.All(ScreenPicker.Capture(-30000, -30000).Pixels, p => Assert.Equal(0, p & 0xFFFFFF));
    }
}
