using System.Text;
using System.Text.RegularExpressions;

namespace QuickDock.Core.Text;

/// <summary>Subconjunto habitual de Markdown. No admite tablas ni listas anidadas.</summary>
public static partial class Markdown
{
    public static string ToHtml(string md)
    {
        var sb = new StringBuilder();
        var para = new List<string>();
        string? list = null;
        var quote = false;
        void Flush()
        {
            if (para.Count > 0) { sb.Append("<p>").Append(Inline(string.Join('\n', para))).Append("</p>\n"); para.Clear(); }
        }
        void CloseList() { if (list is not null) { sb.Append($"</{list}>\n"); list = null; } }
        void CloseQuote() { if (quote) { Flush(); sb.Append("</blockquote>\n"); quote = false; } }
        var lines = md.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith("```"))
            {
                Flush(); CloseList(); CloseQuote();
                var code = new List<string>();
                while (++i < lines.Length && !lines[i].StartsWith("```")) code.Add(lines[i]);
                sb.Append("<pre><code>").Append(Escape(string.Join('\n', code))).Append("</code></pre>\n");
                continue;
            }
            if (line.StartsWith('>'))
            {
                if (!quote) { Flush(); CloseList(); sb.Append("<blockquote>\n"); quote = true; }
                para.Add(line[1..].TrimStart());
                continue;
            }
            CloseQuote();
            if (string.IsNullOrWhiteSpace(line)) { Flush(); CloseList(); continue; }
            if (HeadRx().Match(line) is { Success: true } h)
            {
                Flush(); CloseList();
                var n = h.Groups[1].Length;
                sb.Append($"<h{n}>").Append(Inline(h.Groups[2].Value)).Append($"</h{n}>\n");
                continue;
            }
            if (RuleRx().IsMatch(line)) { Flush(); CloseList(); sb.Append("<hr>\n"); continue; }
            if (ItemRx().Match(line) is { Success: true } it)
            {
                Flush();
                var tag = char.IsDigit(it.Groups[1].Value[0]) ? "ol" : "ul";
                if (list != tag) { CloseList(); sb.Append($"<{tag}>\n"); list = tag; }
                sb.Append("<li>").Append(Inline(it.Groups[2].Value)).Append("</li>\n");
                continue;
            }
            CloseList();
            para.Add(line);
        }
        Flush(); CloseList(); CloseQuote();
        return sb.ToString().TrimEnd();
    }

    /// <summary>Solo lo imprescindible: WebUtility convierte también las tildes en entidades.</summary>
    public static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private static string Inline(string s)
    {
        var codes = new List<string>();
        s = CodeRx().Replace(s, m => { codes.Add($"<code>{Escape(m.Groups[1].Value)}</code>"); return $"\u0001{codes.Count - 1}\u0001"; });
        s = Escape(s);
        s = ImageRx().Replace(s, "<img src=\"$2\" alt=\"$1\">");
        s = LinkRx().Replace(s, "<a href=\"$2\">$1</a>");
        s = BoldRx().Replace(s, "<strong>$2</strong>");
        s = ItalicRx().Replace(s, "<em>$2</em>");
        s = StrikeRx().Replace(s, "<del>$1</del>");
        return SlotRx().Replace(s, m => codes[int.Parse(m.Groups[1].Value)]);
    }

    public static string ToPlain(string md)
    {
        var s = md.ReplaceLineEndings("\n");
        s = Regex.Replace(s, @"(?m)^```.*\n?", "");
        s = Regex.Replace(s, @"(?m)^#{1,6}\s+", "");
        s = Regex.Replace(s, @"(?m)^>\s?", "");
        s = Regex.Replace(s, @"(?m)^(\s*)[*+-]\s+", "$1• ");
        s = ImageRx().Replace(s, "$1");
        s = LinkRx().Replace(s, "$1 ($2)");
        s = BoldRx().Replace(s, "$2");
        s = ItalicRx().Replace(s, "$2");
        s = StrikeRx().Replace(s, "$1");
        return CodeRx().Replace(s, "$1");
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*$")] private static partial Regex HeadRx();
    [GeneratedRegex(@"^\s*([-*_])(\s*\1){2,}\s*$")] private static partial Regex RuleRx();
    [GeneratedRegex(@"^\s*([-*+]|\d+[.)])\s+(.*)$")] private static partial Regex ItemRx();
    [GeneratedRegex(@"`([^`\n]+)`")] private static partial Regex CodeRx();
    [GeneratedRegex(@"!\[([^\]]*)\]\(([^)\s]+)\)")] private static partial Regex ImageRx();
    [GeneratedRegex(@"\[([^\]]+)\]\(([^)\s]+)\)")] private static partial Regex LinkRx();
    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1")] private static partial Regex BoldRx();
    [GeneratedRegex(@"(?<![\w*])([*_])(?=[^\s*_])(.+?)(?<=[^\s*_])\1(?![\w*])")] private static partial Regex ItalicRx();
    [GeneratedRegex(@"~~(.+?)~~")] private static partial Regex StrikeRx();
    [GeneratedRegex("\u0001(\\d+)\u0001")] private static partial Regex SlotRx();
}
