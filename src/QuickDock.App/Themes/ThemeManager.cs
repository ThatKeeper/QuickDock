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
        [("Baliza", "#FF8552"), ("Marea", "#3FBFAE"), ("Boya", "#F2C14E"), ("Horizonte", "#6FA8FF"), ("Coral", "#F0709A")];

    public static bool IsDark { get; private set; } = true;
    public static AnimationLevel Animations { get; private set; }
    public static event Action? Changed;

    public static void Apply(AppSettings s)
    {
        IsDark = s.Theme == ThemeMode.Dark || s.Theme == ThemeMode.System && SystemTheme.IsDark;
        Animations = SystemParameters.ClientAreaAnimation ? s.Animations : AnimationLevel.None;
        var r = Application.Current.Resources;
        var (bg, surface, raised, line, text, muted) = IsDark
            ? ("#10161A", "#172026", "#1F2A31", "#2A373F", "#E6ECEE", "#93A3AB")
            : ("#F1F4F4", "#FFFFFF", "#E6EBEC", "#D3DADC", "#152025", "#55666E");
        var back = C(bg);
        Set(r, "Bg", back); Set(r, "Surface", C(surface)); Set(r, "Raised", C(raised)); Set(r, "Line", C(line)); Set(r, "Text", C(text)); Set(r, "Muted", C(muted));
        var accent = Readable(TryColor(s.Accent) ?? C("#FF8552"), back);
        Set(r, "Accent", accent);
        Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)38 : (byte)30, accent.R, accent.G, accent.B));
        Set(r, "OnAccent", Contrast(accent, C("#10161A")) > Contrast(accent, Colors.White) ? C("#10161A") : Colors.White);
        Set(r, "Danger", C(IsDark ? "#FF7A7A" : "#B3261E")); Set(r, "Good", C(IsDark ? "#6FCF97" : "#1E7B45"));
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
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static void Set(ResourceDictionary r, string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); r[key] = b; }
}
