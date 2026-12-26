using System.Globalization;
using System.Text;
using ZXing;
using ZXing.QrCode.Internal;
using Encoder = ZXing.QrCode.Internal.Encoder;
using FormatException = System.FormatException;

namespace QuickDock.Core.Tools;

public enum QrLevel { L, M, Q, H }

public static class QrCode
{
    /// <summary>Módulos oscuros del código, sin margen. [columna, fila]</summary>
    public static bool[,] Matrix(string text, QrLevel level)
    {
        try
        {
            var m = Encoder.encode(text, level switch { QrLevel.L => ErrorCorrectionLevel.L, QrLevel.Q => ErrorCorrectionLevel.Q, QrLevel.H => ErrorCorrectionLevel.H, _ => ErrorCorrectionLevel.M },
                new Dictionary<EncodeHintType, object> { [EncodeHintType.CHARACTER_SET] = "UTF-8" }).Matrix;
            var r = new bool[m.Width, m.Height]; for (var y = 0; y < m.Height; y++) for (var x = 0; x < m.Width; x++) r[x, y] = m[x, y] == 1;
            return r;
        }
        catch (WriterException) { throw new FormatException("Hay demasiado texto para un código QR. Acórtalo o baja la corrección de errores."); }
    }

    /// <param name="logo">Imagen PNG para el centro.</param>
    public static string Svg(bool[,] m, int margin, Rgba dark, Rgba light, byte[]? logo = null, double logoSize = 0.2)
    {
        var n = m.GetLength(0); var full = n + margin * 2; var d = new StringBuilder();
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) if (m[x, y]) { var from = x; while (x + 1 < n && m[x + 1, y]) x++; d.Append($"M{from + margin} {y + margin}h{x - from + 1}v1h-{x - from + 1}z"); }
        string Fill(Rgba c) => $"fill=\"#{c.R:x2}{c.G:x2}{c.B:x2}\"" + (c.A < 255 ? $" fill-opacity=\"{c.Alpha.ToString(CultureInfo.InvariantCulture)}\"" : "");
        var s = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {full} {full}\" shape-rendering=\"crispEdges\">");
        if (light.A > 0) s.Append($"<rect width=\"{full}\" height=\"{full}\" {Fill(light)}/>");
        s.Append($"<path d=\"{d}\" {Fill(dark)}/>");
        if (logo is not null)
        {
            string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture); double w = n * logoSize, at = (full - w) / 2, pad = w * 0.1;
            s.Append($"<rect x=\"{N(at - pad)}\" y=\"{N(at - pad)}\" width=\"{N(w + pad * 2)}\" height=\"{N(w + pad * 2)}\" rx=\"{N(pad * 2)}\" {Fill(light with { A = 255 })}/><image x=\"{N(at)}\" y=\"{N(at)}\" width=\"{N(w)}\" height=\"{N(w)}\" href=\"data:image/png;base64,{Convert.ToBase64String(logo)}\"/>");
        }
        return s.Append("</svg>").ToString();
    }

    /// <summary>Contenido de los códigos que haya en la imagen. Píxeles BGRA de 32 bits.</summary>
    public static List<string> Read(byte[] bgra, int width, int height)
    {
        // Lo transparente se lee como blanco: un QR sin fondo tiene ahí sus huecos
        for (var i = 0; i < bgra.Length; i += 4) if (bgra[i + 3] is var a && a < 255) for (var c = 0; c < 3; c++) bgra[i + c] = (byte)((bgra[i + c] * a + 255 * (255 - a)) / 255);
        var src = new RGBLuminanceSource(bgra, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
        var reader = new BarcodeReaderGeneric { AutoRotate = true, Options = { TryHarder = true, TryInverted = true, PossibleFormats = [BarcodeFormat.QR_CODE, BarcodeFormat.DATA_MATRIX, BarcodeFormat.AZTEC] } };
        var many = reader.DecodeMultiple(src)?.Select(r => r.Text).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList() ?? [];
        return many.Count > 0 ? many : reader.Decode(src)?.Text is { Length: > 0 } one ? [one] : [];
    }
}
