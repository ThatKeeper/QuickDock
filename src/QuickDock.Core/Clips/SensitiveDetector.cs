using System.Text.RegularExpressions;

namespace QuickDock.Core.Clips;

/// <summary>
/// Heurística local. Prefiere fallar por exceso con secretos de formato conocido y ser prudente con las contraseñas sueltas,
/// porque un falso positivo hace que el usuario pierda algo que copió.
/// </summary>
public static partial class SensitiveDetector
{
    /// <returns>Motivo legible, o null si no parece sensible.</returns>
    public static string? Detect(string text)
    {
        var t = text.Trim();
        if (t.Length is < 8 or > 20000) return null;
        if (t.Contains("-----BEGIN") && t.Contains("PRIVATE KEY")) return "Clave privada";
        if (TokenRx().IsMatch(t)) return "Token de acceso";
        if (AssignRx().IsMatch(t)) return "Contraseña o clave";
        if (t.Length <= 23 && CardRx().IsMatch(t) && Luhn(t)) return "Número de tarjeta";
        if (LooksLikePassword(t)) return "Posible contraseña";
        return null;
    }

    private static bool LooksLikePassword(string t)
    {
        if (t.Length > 64 || t.Any(char.IsWhiteSpace)) return false;
        if (ContentClassifier.Classify(t) != Models.ClipKind.Text) return false;
        if (t.IndexOfAny(['/', '\\', '(', ')', '<', '>', '{', '}', ';', '"', ',']) >= 0) return false;
        var symbols = t.Count(c => "!@#$%^&*?+=~|".Contains(c));
        return symbols > 0 && t.Any(char.IsLower) && t.Any(char.IsUpper) && t.Any(char.IsDigit);
    }

    private static bool Luhn(string s)
    {
        int sum = 0, n = 0;
        for (var i = s.Length - 1; i >= 0; i--)
        {
            if (!char.IsAsciiDigit(s[i])) continue;
            var d = s[i] - '0';
            if (n++ % 2 == 1 && (d *= 2) > 9) d -= 9;
            sum += d;
        }
        return n is >= 13 and <= 19 && sum % 10 == 0;
    }

    [GeneratedRegex(@"\b(gh[pousr]_[A-Za-z0-9]{30,}|github_pat_\w{40,}|sk-[A-Za-z0-9_-]{20,}|AKIA[0-9A-Z]{16}|xox[abprs]-[\w-]{10,}|AIza[\w-]{35}|eyJ[\w-]{8,}\.eyJ[\w-]{8,}\.[\w-]{10,})")] private static partial Regex TokenRx();
    [GeneratedRegex(@"(?im)^\W*(password|passwd|pwd|contraseña|clave|secret|api[_-]?key|token)\W*\s*[:=]\s*\S{6,}\s*$")] private static partial Regex AssignRx();
    [GeneratedRegex(@"^\d[\d -]{11,21}\d$")] private static partial Regex CardRx();
}
