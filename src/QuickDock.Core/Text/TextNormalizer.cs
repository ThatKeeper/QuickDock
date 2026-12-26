using System.Globalization;
using System.Text;

namespace QuickDock.Core.Text;

public static class TextNormalizer
{
    /// <summary>Minúsculas, sin tildes y con los espacios colapsados.</summary>
    public static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = true;
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { if (!space) sb.Append(' '); space = true; continue; }
            sb.Append(char.ToLowerInvariant(c));
            space = false;
        }
        if (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
        return sb.ToString();
    }

    /// <summary>Caracteres visibles: es lo que recorren Retroceso y las flechas.</summary>
    public static int Graphemes(string s) => new StringInfo(s.Replace("\r\n", "\n")).LengthInTextElements;
}
