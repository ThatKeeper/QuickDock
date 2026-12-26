using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickDock.Core.Tools;

/// <summary>HTML a Markdown: encabezados, párrafos, énfasis, enlaces, imágenes, listas, citas, código y tablas. Lo demás conserva su texto.</summary>
public static partial class HtmlReader
{
    public static string ToMarkdown(string html)
    {
        html = DropRx().Replace(html, "");
        var o = new StringBuilder(); var lists = new Stack<(bool Ordered, int N)>(); var links = new Stack<(int At, string Url)>(); var quotes = new Stack<int>();
        var pre = 0; int cell = -1; List<List<string>>? table = null;
        void Trim() { while (o.Length > 0 && o[^1] is ' ' or '\t') o.Length--; }
        void Break(int n) { if (table is not null) { if (o.Length > 0 && o[^1] != ' ') o.Append(' '); return; } Trim(); if (o.Length == 0) return; var have = 0; while (have < o.Length && o[o.Length - 1 - have] == '\n') have++; o.Append('\n', Math.Max(0, n - have)); }
        void Wrap(string mark, bool open) { if (open) o.Append(mark); else { var sp = 0; while (o.Length > 0 && o[^1] == ' ') { o.Length--; sp++; } if (o.ToString(Math.Max(0, o.Length - mark.Length), Math.Min(mark.Length, o.Length)) == mark) o.Length -= mark.Length; else o.Append(mark); if (sp > 0) o.Append(' '); } }
        foreach (Match m in TokenRx().Matches(html))
        {
            if (!m.Groups["t"].Success)
            {
                var text = WebUtility.HtmlDecode(m.Value);
                if (pre > 0) { o.Append(text.ReplaceLineEndings("\n")); continue; }
                text = SpaceRx().Replace(text, " ");
                if (o.Length == 0 || o[^1] is '\n' or ' ') text = text.TrimStart(' ');
                if (text.Length > 0) o.Append(MdModel.Escape(text));
                continue;
            }
            var tag = m.Groups["t"].Value.ToLowerInvariant(); var open = !m.Groups["c"].Success;
            string Attr(string n) => Regex.Match(m.Value, $@"\s{n}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase) is { Success: true } a ? WebUtility.HtmlDecode(a.Groups[1].Value + a.Groups[2].Value + a.Groups[3].Value) : "";
            switch (tag)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6": Break(2); if (open && table is null) o.Append('#', tag[1] - '0').Append(' '); break;
                case "p" or "div" or "section" or "article" or "header" or "footer" or "main": if (lists.Count > 0 && tag != "p") Break(1); else if (lists.Count == 0) Break(2); break;
                case "br": if (table is null) { Trim(); o.Append("  \n"); } else o.Append(' '); break;
                case "hr": Break(2); o.Append("---"); Break(2); break;
                case "b" or "strong": if (pre == 0) Wrap("**", open); break;
                case "i" or "em": if (pre == 0) Wrap("*", open); break;
                case "s" or "del" or "strike": if (pre == 0) Wrap("~~", open); break;
                case "pre": if (open) { Break(2); o.Append("```\n"); pre++; } else if (pre > 0) { if (o[^1] != '\n') o.Append('\n'); o.Append("```"); pre--; Break(2); } break;
                case "code" or "kbd" or "samp": if (pre == 0) Wrap("`", open); break;
                case "a": if (open) { links.Push((o.Length, Attr("href"))); } else if (links.TryPop(out var l) && l.Url.Length > 0 && l.At <= o.Length) { var t = o.ToString(l.At, o.Length - l.At).Trim(); o.Length = l.At; o.Append(t.Length > 0 ? $"[{t}]({l.Url.Replace(" ", "%20")})" : ""); } break;
                case "img": if (Attr("src") is { Length: > 0 } src && !src.StartsWith("data:")) o.Append($"![{Attr("alt")}]({src.Replace(" ", "%20")})"); break;
                case "ul" or "ol": if (open) { Break(lists.Count > 0 ? 1 : 2); lists.Push((tag == "ol", 0)); } else { lists.TryPop(out _); Break(lists.Count > 0 ? 1 : 2); } break;
                case "li": if (open) { Break(1); var (ord, n) = lists.Count > 0 ? lists.Pop() : (false, 0); lists.Push((ord, n + 1)); o.Append(' ', (lists.Count - 1) * 4).Append(ord ? $"{n + 1}. " : "- "); } break;
                case "blockquote": Break(2); if (open) quotes.Push(o.Length); else if (quotes.TryPop(out var at) && at <= o.Length) { var t = o.ToString(at, o.Length - at).Trim('\n'); o.Length = at; o.Append("> " + t.Replace("\n", "\n> ")); Break(2); } break;
                case "table": if (open) { Break(2); table = []; } else if (table is not null) { var rows = table; table = null; Table(o, rows); Break(2); } break;
                case "tr": if (open) table?.Add([]); break;
                case "td" or "th": if (table is null) break; if (open) cell = o.Length; else if (cell >= 0 && cell <= o.Length) { if (table.Count == 0) table.Add([]); table[^1].Add(o.ToString(cell, o.Length - cell).ReplaceLineEndings(" ").Trim()); o.Length = cell; cell = -1; } break;
            }
        }
        return BlankRx().Replace(o.ToString(), "\n\n").Trim() + "\n";
    }

    internal static void Table(StringBuilder o, List<List<string>> rows)
    {
        rows.RemoveAll(r => r.Count == 0); if (rows.Count == 0) return;
        var n = rows.Max(r => r.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            o.Append("| ").AppendJoin(" | ", Enumerable.Range(0, n).Select(c => c < rows[i].Count ? rows[i][c] : "")).Append(" |\n");
            if (i == 0) o.Append('|').Insert(o.Length, " --- |", n).Append('\n');
        }
    }

    [GeneratedRegex(@"<!--.*?-->|<!doctype[^>]*>|<(script|style|head|template|noscript)\b.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex DropRx();
    [GeneratedRegex(@"<(?<c>/)?(?<t>[a-zA-Z][a-zA-Z0-9]*)(?:""[^""]*""|'[^']*'|[^'"">])*>|[^<]+|<")] private static partial Regex TokenRx();
    [GeneratedRegex(@"\s+")] private static partial Regex SpaceRx();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex BlankRx();
}
