using System.Text.RegularExpressions;
using QuickDock.Core.Models;

namespace QuickDock.Core.Clips;

public static partial class ContentClassifier
{
    public static ClipKind Classify(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return ClipKind.Text;
        if (t.Length < 2100 && !t.Any(char.IsWhiteSpace))
        {
            if (UrlRx().IsMatch(t)) return ClipKind.Url;
            if (EmailRx().IsMatch(t)) return ClipKind.Email;
        }
        if (t.Length < 60 && ColorRx().IsMatch(t)) return ClipKind.Color;
        if (t.Length < 60 && NumberRx().IsMatch(t)) return ClipKind.Number;
        return LooksLikeCode(t) ? ClipKind.Code : ClipKind.Text;
    }

    private static bool LooksLikeCode(string t)
    {
        var sample = t.Length > 4000 ? t[..4000] : t;
        if ((sample[0] == '{' && sample[^1] == '}' || sample[0] == '[' && sample[^1] == ']') && sample.Contains('"') && sample.Contains(':')) return true;
        if (sample.StartsWith("#!/") || sample.StartsWith("<?xml") || sample.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)) return true;
        var lines = sample.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var score = 0;
        score += Math.Min(4, KeywordRx().Count(sample)) * 2;
        score += Math.Min(3, OperatorRx().Count(sample));
        score += Math.Min(3, lines.Count(l => l.TrimEnd() is var x && (x.EndsWith(';') || x.EndsWith('{') || x.EndsWith('}') || x.EndsWith("):"))));
        if (TagRx().Count(sample) >= 2) score += 5;
        if (SqlRx().IsMatch(sample)) score += 5;
        return score >= 5;
    }

    [GeneratedRegex(@"^(https?|ftp|file)://\S+$|^www\.[^\s.]+\.\S+$", RegexOptions.IgnoreCase)] private static partial Regex UrlRx();
    [GeneratedRegex(@"^(mailto:)?[\w.+-]+@[\w-]+(\.[\w-]+)+$", RegexOptions.IgnoreCase)] private static partial Regex EmailRx();
    [GeneratedRegex(@"^#([0-9a-f]{3}|[0-9a-f]{6}|[0-9a-f]{8})$|^(rgb|hsl)a?\([\d\s.,%/]+\)$", RegexOptions.IgnoreCase)] private static partial Regex ColorRx();
    [GeneratedRegex(@"^[+\-(]?\s?(RD\$|US\$|[$€£¥])?\s?\(?\d[\d\s.,()\-/:]*\s?(%|€|\$|USD|EUR|DOP)?$", RegexOptions.IgnoreCase)] private static partial Regex NumberRx();
    [GeneratedRegex(@"(?m)^\s*(public|private|protected|static|function|const|let|var|def|class|import|from|using|namespace|return|if\s*\(|for\s*\(|while\s*\(|#include|fn|func|local|extends|export)\b")] private static partial Regex KeywordRx();
    [GeneratedRegex(@"=>|->|::|==|!=|&&|\|\||\+=|\w\(.*\)\s*[;{]")] private static partial Regex OperatorRx();
    [GeneratedRegex(@"</?[a-z][\w-]*(\s[^<>]*)?/?>", RegexOptions.IgnoreCase)] private static partial Regex TagRx();
    [GeneratedRegex(@"\b(SELECT\s.+\sFROM|INSERT\s+INTO|UPDATE\s+\S+\s+SET|CREATE\s+TABLE|DELETE\s+FROM)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex SqlRx();
}
