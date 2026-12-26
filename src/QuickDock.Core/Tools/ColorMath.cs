using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickDock.Core.Tools;

public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public string Hex => A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}{A:X2}";
    public double Alpha => Math.Round(A / 255.0, 2);
    private string AlphaText => Alpha.ToString("0.##", CultureInfo.InvariantCulture);
    public string RgbText => A == 255 ? $"rgb({R}, {G}, {B})" : $"rgba({R}, {G}, {B}, {AlphaText})";
    public string HslText { get { var (h, s, l) = ColorMath.ToHsl(this); return A == 255 ? $"hsl({h:0}, {s * 100:0}%, {l * 100:0}%)" : $"hsla({h:0}, {s * 100:0}%, {l * 100:0}%, {AlphaText})"; } }
    public string HsvText { get { var (h, s, v) = ColorMath.ToHsv(this); return $"hsv({h:0}, {s * 100:0}%, {v * 100:0}%)"; } }
}

public static partial class ColorMath
{
    /// <summary>#RGB, #RRGGBB, #RRGGBBAA (orden de la web), rgb(), hsl() y hsv(), con o sin alfa.</summary>
    public static Rgba? Parse(string? text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant();
        if (HexRx().Match(s) is { Success: true } m)
        {
            var h = m.Groups[1].Value; if (h.Length <= 4) h = string.Concat(h.Select(c => $"{c}{c}"));
            byte At(int i) => byte.Parse(h.AsSpan(i, 2), NumberStyles.HexNumber);
            return new(At(0), At(2), At(4), h.Length == 8 ? At(6) : (byte)255);
        }
        if (FuncRx().Match(s) is not { Success: true } f) return null;
        var p = PartRx().Matches(f.Groups[2].Value).Select(x => (V: double.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture), Pct: x.Groups[2].Value == "%")).ToList();
        if (p.Count is < 3 or > 4) return null;
        var a = p.Count == 4 ? B(p[3].Pct ? p[3].V / 100 : p[3].V) : (byte)255;
        if (f.Groups[1].Value.StartsWith("rgb")) { double C(int i) => p[i].Pct ? p[i].V / 100 : p[i].V / 255; return new(B(C(0)), B(C(1)), B(C(2)), a); }
        double hue = p[0].V, x1 = Math.Clamp(p[1].V / 100, 0, 1), x2 = Math.Clamp(p[2].V / 100, 0, 1);
        return (f.Groups[1].Value[2] == 'l' ? FromHsl(hue, x1, x2) : FromHsv(hue, x1, x2)) with { A = a };
    }

    public static (double H, double S, double L) ToHsl(Rgba c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        return (Hue(r, g, b, max, d), d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1)), l);
    }
    public static (double H, double S, double V) ToHsv(Rgba c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        return (Hue(r, g, b, max, d), max == 0 ? 0 : d / max, max);
    }
    private static double Hue(double r, double g, double b, double max, double d) => d == 0 ? 0 : ((max == r ? (g - b) / d + 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4) % 6) * 60;
    public static Rgba FromHsl(double h, double s, double l) { var c = (1 - Math.Abs(2 * l - 1)) * s; return Wheel(h, c, l - c / 2); }
    public static Rgba FromHsv(double h, double s, double v) => Wheel(h, v * s, v - v * s);
    private static Rgba Wheel(double h, double c, double m)
    {
        h = (h % 360 + 360) % 360 / 60; var x = c * (1 - Math.Abs(h % 2 - 1));
        var (r, g, b) = (int)h switch { 0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x) };
        return new(B(r + m), B(g + m), B(b + m));
    }
    private static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    public static readonly IReadOnlyList<string> Harmonies = ["Complementaria", "Análoga", "Triádica", "Monocromática", "Aleatoria"];
    public static List<Rgba> Palette(string kind, Rgba c)
    {
        var (h, s, l) = ToHsl(c);
        Rgba T(double dh, double dl = 0) => FromHsl(h + dh, s, Math.Clamp(l + dl, 0.05, 0.96));
        return kind switch
        {
            "Complementaria" => [c with { A = 255 }, T(0, l > 0.5 ? -0.22 : 0.22), T(180, l > 0.5 ? -0.22 : 0.22), T(180)],
            "Análoga" => [T(-60), T(-30), c with { A = 255 }, T(30), T(60)],
            "Triádica" => [c with { A = 255 }, T(120), T(240)],
            "Monocromática" => [.. Enumerable.Range(0, 6).Select(i => FromHsl(h, s, 0.14 + i * 0.15))],
            "Aleatoria" => Random5(),
            _ => throw new ArgumentException(kind),
        };
    }
    /// <summary>Al azar, pero con tonos repartidos y luminosidad útil.</summary>
    private static List<Rgba> Random5() { var r = Random.Shared; var h = r.NextDouble() * 360; return [.. Enumerable.Range(0, 5).Select(i => FromHsl(h + i * 137.508, 0.4 + r.NextDouble() * 0.45, 0.28 + r.NextDouble() * 0.45))]; }

    public static double Luminance(Rgba c)
    {
        static double L(byte v) { var x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }
    public static Rgba Over(Rgba top, Rgba back) { byte M(byte a, byte b) => (byte)Math.Round((a * top.A + b * (255 - top.A)) / 255.0); return new(M(top.R, back.R), M(top.G, back.G), M(top.B, back.B)); }
    /// <summary>Contraste WCAG 2, de 1 a 21. La transparencia se resuelve sobre el fondo.</summary>
    public static double Contrast(Rgba text, Rgba back)
    {
        back = Over(back, new(255, 255, 255)); double a = Luminance(Over(text, back)), b = Luminance(back);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
    /// <summary>El color más parecido que alcanza el contraste pedido, conservando el tono. null si ninguno llega.</summary>
    public static Rgba? Fix(Rgba text, Rgba back, double want)
    {
        var (h, s, l) = ToHsl(text);
        for (var d = 0.0; d <= 1; d += 0.01) foreach (var x in new[] { l - d, l + d }) if (x is >= 0 and <= 1 && FromHsl(h, s, x) is var c && Contrast(c, back) >= want) return c;
        return null;
    }

    /// <summary>Colores dominantes por corte de mediana, del más al menos presente. Píxeles en formato 0xAARRGGBB.</summary>
    public static List<Rgba> Extract(ReadOnlySpan<int> pixels, int count = 6)
    {
        var px = new List<Rgba>(); foreach (var p in pixels) if ((uint)p >> 24 > 127) px.Add(new((byte)(p >> 16), (byte)(p >> 8), (byte)p));
        if (px.Count == 0) return [];
        var boxes = new List<List<Rgba>> { px };
        while (boxes.Count < count * 2)
        {
            (int Axis, int Range) Spread(List<Rgba> b) { var best = (0, 0); for (var a = 0; a < 3; a++) { int lo = 255, hi = 0; foreach (var c in b) { var v = Ch(c, a); if (v < lo) lo = v; if (v > hi) hi = v; } if (hi - lo > best.Item2) best = (a, hi - lo); } return best; }
            var pick = boxes.Select(b => (Box: b, S: Spread(b))).Where(x => x.S.Range > 8).OrderByDescending(x => x.S.Range * Math.Sqrt(x.Box.Count)).FirstOrDefault();
            if (pick.Box is null) break;
            // Se corta por el centro del rango y no por la mediana: un detalle pequeño de color propio también sale
            var axis = pick.S.Axis; int min = pick.Box.Min(c => Ch(c, axis)), max = pick.Box.Max(c => Ch(c, axis)), mid = (min + max) / 2;
            boxes.Remove(pick.Box); boxes.Add([.. pick.Box.Where(c => Ch(c, axis) <= mid)]); boxes.Add([.. pick.Box.Where(c => Ch(c, axis) > mid)]);
        }
        var r = new List<Rgba>();
        foreach (var b in boxes.OrderByDescending(b => b.Count))
        {
            var c = new Rgba((byte)b.Average(x => x.R), (byte)b.Average(x => x.G), (byte)b.Average(x => x.B));
            if (r.All(o => Math.Abs(o.R - c.R) + Math.Abs(o.G - c.G) + Math.Abs(o.B - c.B) > 36)) r.Add(c);
            if (r.Count == count) break;
        }
        return r;
        static int Ch(Rgba c, int a) => a == 0 ? c.R : a == 1 ? c.G : c.B;
    }

    [GeneratedRegex(@"^#?([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$")] private static partial Regex HexRx();
    [GeneratedRegex(@"^(rgba?|hsla?|hsva?|hsb)\((.*)\)$")] private static partial Regex FuncRx();
    [GeneratedRegex(@"([+-]?\d*\.?\d+)(%?)")] private static partial Regex PartRx();
}
