using System.Windows;
using System.Windows.Media;
using QuickDock.Core.Models;
using ThemeMode = QuickDock.Core.Models.ThemeMode;
using QuickDock.Windows;

namespace QuickDock.App.Themes;

/// <summary>Convierte los ajustes en recursos dinámicos. Cambiar un valor repinta la app sin reiniciar.</summary>
public static class ThemeManager
{
    public static readonly (string Name, string Hex)[] Accents =
        [("QuickDock", AppSettings.BrandAccent), ("Baliza", "#FF8552"), ("Marea", "#3FBFAE"), ("Boya", "#F2C14E"), ("Horizonte", "#6FA8FF"), ("Coral", "#F0709A")];

    public static bool IsDark { get; private set; } = true;
    public static AnimationLevel Animations { get; private set; }
    public static event Action? Changed;
    /// <summary>Justo antes de cambiar de colores, con los anteriores aún puestos.</summary>
    public static event Action? Changing;
    private static (bool, string)? _look;

    public static void Apply(AppSettings s)
    {
        var dark = s.Theme == ThemeMode.Dark || s.Theme == ThemeMode.System && SystemTheme.IsDark;
        if (_look is not null && _look != (dark, s.Accent)) Changing?.Invoke();
        _look = (dark, s.Accent);
        IsDark = dark;
        Animations = SystemParameters.ClientAreaAnimation ? s.Animations : AnimationLevel.None;
        var r = Application.Current.Resources;
        var (bg, surface, raised, line, text, muted) = IsDark
            ? ("#0D0D1C", "#15152B", "#221F42", "#312D57", "#F1EEFA", "#A7A2C6")
            : ("#F6F4FD", "#FFFFFF", "#EAE5F9", "#D8D1EE", "#1B1838", "#5C567F");
        var back = C(bg);
        Set(r, "Bg", back); Set(r, "Surface", C(surface)); Set(r, "Raised", C(raised)); Set(r, "Line", C(line)); Set(r, "Text", C(text)); Set(r, "Muted", C(muted));
        var chosen = TryColor(s.Accent) ?? C(AppSettings.BrandAccent);
        // El logo usa un morado propio sobre claro; los demás acentos se oscurecen por cálculo
        var accent = Readable(!IsDark && chosen == C(AppSettings.BrandAccent) ? C("#6D35E8") : chosen, back);
        Set(r, "Accent", accent);
        Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)38 : (byte)30, accent.R, accent.G, accent.B));
        var ink = C("#0D0D1C"); var darkInk = Contrast(accent, ink) > Contrast(accent, Colors.White);
        Set(r, "OnAccent", darkInk ? ink : Colors.White);
        // El degradado se aleja del color del texto, así que nunca le quita contraste
        r["AccentFill"] = Gradient(Blend(accent, darkInk ? Colors.White : Colors.Black, 0.22), accent, new(1, 1));
        r["SideBg"] = IsDark ? Gradient(C("#1E1D42"), C("#0F0F21"), new(0.35, 1)) : Gradient(C("#FFFFFF"), C("#EDE8FB"), new(0.35, 1));
        Set(r, "Danger", C(IsDark ? "#FF7A7A" : "#B3261E")); Set(r, "Good", C(IsDark ? "#6FCF97" : "#1E7B45"));
        // Sintaxis y diferencias: legibles sobre Surface en los dos temas
        Set(r, "SynKey", accent); Set(r, "SynString", C(IsDark ? "#8FD9AE" : "#1B7040")); Set(r, "SynNumber", C(IsDark ? "#F2C879" : "#8A5300")); Set(r, "SynWord", C(IsDark ? "#7FB4FF" : "#1F5CB8"));
        Color Tint(string hex, byte a) { var x = C(hex); return Color.FromArgb(a, x.R, x.G, x.B); }
        Set(r, "DiffAdd", Tint("#2FA866", 40)); Set(r, "DiffAddMark", Tint("#2FA866", 110)); Set(r, "DiffDel", Tint("#E5484D", 40)); Set(r, "DiffDelMark", Tint("#E5484D", 110)); Set(r, "DiffGap", Color.FromArgb(IsDark ? (byte)14 : (byte)18, C(text).R, C(text).G, C(text).B)); Set(r, "Found", Tint("#F2C14E", 90));
        var glass = s.Transparency && WindowChromeHelper.SupportsAcrylic && !SystemParameters.HighContrast;
        Set(r, "PanelBg", glass ? Color.FromArgb((byte)(Math.Clamp(s.Opacity, 40, 100) * 255 / 100), back.R, back.G, back.B) : back);
        r["Radius"] = new CornerRadius(s.Radius);
        r["RadiusSmall"] = new CornerRadius(Math.Round(s.Radius * 0.6));
        r["UiScale"] = new ScaleTransform(s.Scale, s.Scale);
        Changed?.Invoke();
    }

    /// <summary>Ajusta el acento hasta que se lea sobre el fondo (4,5:1), conservando su tono.</summary>
    private static Color Readable(Color c, Color bg)
    {
        for (var i = 0; i < 24 && Contrast(c, bg) < 4.5; i++)
        {
            var to = Luminance(bg) > 0.4 ? 0 : 255;
            c = Color.FromRgb(Mix(c.R, to), Mix(c.G, to), Mix(c.B, to));
        }
        return c;
        static byte Mix(byte a, int to) => (byte)(a + (to - a) * 0.08);
    }
    private static double Luminance(Color c)
    {
        static double L(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }
    private static double Contrast(Color a, Color b) { double x = Luminance(a), y = Luminance(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

    public static Color? TryColor(string? s)
    {
        try { return ColorConverter.ConvertFromString(s) as Color?; }
        catch (FormatException) { return null; }
    }
    private static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static LinearGradientBrush Gradient(Color a, Color b, Point end) { var g = new LinearGradientBrush(a, b, new(0, 0), end); g.Freeze(); return g; }
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static void Set(ResourceDictionary r, string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); r[key] = b; }
}
