using System.Text.RegularExpressions;
using Markdig;

namespace QuickDock.Core.Text;

/// <summary>CommonMark con tablas, tareas y tachado. El HTML incrustado sale como texto: un documento ajeno no puede traer scripts.</summary>
public static partial class Markdown
{
    public static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().UseTaskLists().UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough).UseAutoLinks().UsePreciseSourceLocation().DisableHtml().Build();

    public static string ToHtml(string md) => Markdig.Markdown.ToHtml(md, Pipeline).TrimEnd();

    /// <summary>Página completa, con estilos propios y sin nada externo.</summary>
    public static string ToPage(string md, string title) => $$$"""
        <!doctype html>
        <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{{{Escape(title)}}}</title>
        <style>body{font:16px/1.65 'Segoe UI',system-ui,sans-serif;max-width:46rem;margin:3rem auto;padding:0 1.25rem;color:#1b1838;background:#fff}h1,h2,h3{line-height:1.25;margin:2em 0 .6em}h1{margin-top:0}a{color:#6d35e8}code{font:.9em 'Cascadia Mono',Consolas,monospace;background:#f1edfb;padding:.1em .35em;border-radius:4px}pre{background:#f1edfb;padding:1em;border-radius:8px;overflow:auto}pre code{padding:0;background:none}blockquote{margin:1em 0;padding-left:1em;color:#5c567f;border-left:3px solid #d8d1ee}table{border-collapse:collapse;width:100%}th,td{border:1px solid #d8d1ee;padding:.45em .7em;text-align:left}img{max-width:100%}hr{border:0;border-top:1px solid #d8d1ee;margin:2em 0}@media(prefers-color-scheme:dark){body{color:#f1eefa;background:#0d0d1c}a{color:#a67cff}code,pre{background:#1c1a38}blockquote{color:#a7a2c6;border-color:#312d57}th,td,hr{border-color:#312d57}}</style></head>
        <body>
        {{{ToHtml(md)}}}
        </body></html>
        """;

    /// <summary>Solo lo imprescindible: WebUtility convierte también las tildes en entidades.</summary>
    public static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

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

    [GeneratedRegex(@"`([^`\n]+)`")] private static partial Regex CodeRx();
    [GeneratedRegex(@"!\[([^\]]*)\]\(([^)\s]+)\)")] private static partial Regex ImageRx();
    [GeneratedRegex(@"\[([^\]]+)\]\(([^)\s]+)\)")] private static partial Regex LinkRx();
    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1")] private static partial Regex BoldRx();
    [GeneratedRegex(@"(?<![\w*])([*_])(?=[^\s*_])(.+?)(?<=[^\s*_])\1(?![\w*])")] private static partial Regex ItalicRx();
    [GeneratedRegex(@"~~(.+?)~~")] private static partial Regex StrikeRx();
}
