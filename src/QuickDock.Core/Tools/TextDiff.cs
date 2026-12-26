using System.Text;
using System.Text.RegularExpressions;
using QuickDock.Core.Text;

namespace QuickDock.Core.Tools;

public enum DiffKind { Equal, Added, Removed, Modified, Ignored }
public enum DiffUnit { Word, Char }
public sealed record DiffOptions(bool IgnoreSpace = false, bool IgnoreCase = false, bool IgnoreBlank = false, DiffUnit Unit = DiffUnit.Word);
public readonly record struct DiffSpan(int Start, int Length);

/// <summary>Una fila de los dos paneles. Un número 0 indica que en ese lado hay un hueco.</summary>
public sealed record DiffRow(DiffKind Kind, int LeftNo, int RightNo, string Left, string Right, IReadOnlyList<DiffSpan> LeftSpans, IReadOnlyList<DiffSpan> RightSpans);

public sealed class DiffResult
{
    public required List<DiffRow> Rows { get; init; }
    public int Added { get; init; }
    public int Removed { get; init; }
    public int Modified { get; init; }
    /// <summary>De 0 a 1: parte del texto que comparten los dos lados.</summary>
    public double Similarity { get; init; }
    /// <summary>Primera fila de cada grupo de diferencias y cuántas tiene.</summary>
    public required List<(int Row, int Count)> Changes { get; init; }
}

/// <summary>
/// Diferencias por líneas ancladas en las que son únicas (patience) y Myers entre anclas.
/// Myers se corta al llegar a un tope: dos textos enormes sin nada en común no pueden bloquear.
/// </summary>
public static partial class TextDiff
{
    private const int MaxEdits = 1200;

    public static DiffResult Compare(string left, string right, DiffOptions? options = null, CancellationToken ct = default)
    {
        var o = options ?? new();
        var a = Lines(left); var b = Lines(right);
        var ids = new Dictionary<string, int>();
        int Id(string s) { s = Normal(s, o); if (!ids.TryGetValue(s, out var n)) ids[s] = n = ids.Count; return n; }
        bool Skip(string s) => o.IgnoreBlank && string.IsNullOrWhiteSpace(s);
        int[] ai = [.. Enumerable.Range(0, a.Length).Where(i => !Skip(a[i]))], bi = [.. Enumerable.Range(0, b.Length).Where(i => !Skip(b[i]))];
        var blocks = Blocks([.. ai.Select(i => Id(a[i]))], [.. bi.Select(i => Id(b[i]))], ct);

        var rows = new List<DiffRow>(Math.Max(a.Length, b.Length)); int la = 0, lb = 0;
        void Blanks(int toA, int toB) { while (la < toA || lb < toB) { var x = la < toA; var y = lb < toB; rows.Add(new(DiffKind.Ignored, x ? la + 1 : 0, y ? lb + 1 : 0, x ? a[la] : "", y ? b[lb] : "", [], [])); if (x) la++; if (y) lb++; } }
        void Emit(DiffKind k, int i, int j, (List<DiffSpan>, List<DiffSpan>)? s = null)
        {
            Blanks(i >= 0 ? ai[i] : la, j >= 0 ? bi[j] : lb);
            rows.Add(new(k, i >= 0 ? ai[i] + 1 : 0, j >= 0 ? bi[j] + 1 : 0, i >= 0 ? a[ai[i]] : "", j >= 0 ? b[bi[j]] : "", s?.Item1 ?? [], s?.Item2 ?? []));
            if (i >= 0) la = ai[i] + 1; if (j >= 0) lb = bi[j] + 1;
        }
        int x = 0, y = 0;
        foreach (var (sa, na, sb, nb) in blocks.Append((ai.Length, 0, bi.Length, 0)))
        {
            ct.ThrowIfCancellationRequested();
            while (x < sa) Emit(DiffKind.Equal, x++, y++);
            foreach (var (p, q) in Pair([.. ai.Skip(sa).Take(na).Select(i => a[i])], [.. bi.Skip(sb).Take(nb).Select(i => b[i])], ct))
                if (p >= 0 && q >= 0) Emit(DiffKind.Modified, sa + p, sb + q, Inline(a[ai[sa + p]], b[bi[sb + q]], o)); else Emit(p >= 0 ? DiffKind.Removed : DiffKind.Added, p >= 0 ? sa + p : -1, q >= 0 ? sb + q : -1);
            (x, y) = (sa + na, sb + nb);
        }
        Blanks(a.Length, b.Length);

        var changes = new List<(int, int)>();
        for (var i = 0; i < rows.Count; i++) if (rows[i].Kind is not (DiffKind.Equal or DiffKind.Ignored)) { var n = i; while (n < rows.Count && rows[n].Kind is not (DiffKind.Equal or DiffKind.Ignored)) n++; changes.Add((i, n - i)); i = n; }
        double same = 0, total = 0;
        foreach (var r in rows)
        {
            if (r.Kind == DiffKind.Ignored) continue;
            var size = r.Left.Length + r.Right.Length + 2; total += size;
            same += r.Kind switch { DiffKind.Equal => size, DiffKind.Modified => Math.Max(0, r.Left.Length + r.Right.Length - r.LeftSpans.Sum(s => s.Length) - r.RightSpans.Sum(s => s.Length)), _ => 0 };
        }
        return new() { Rows = rows, Changes = changes, Added = rows.Count(r => r.Kind == DiffKind.Added), Removed = rows.Count(r => r.Kind == DiffKind.Removed), Modified = rows.Count(r => r.Kind == DiffKind.Modified), Similarity = total == 0 ? 1 : same / total };
    }

    private static string[] Lines(string s) => s.Length == 0 ? [] : s.ReplaceLineEndings("\n").Split('\n');
    private static string Normal(string s, DiffOptions o) { if (o.IgnoreSpace) s = SpaceRx().Replace(s.Trim(), " "); return o.IgnoreCase ? s.ToLowerInvariant() : s; }

    /// <summary>Bloques distintos: (inicio A, cuántos A, inicio B, cuántos B), en orden.</summary>
    public static List<(int A, int NA, int B, int NB)> Blocks(int[] a, int[] b, CancellationToken ct = default)
    {
        var same = new List<(int, int)>(); Match(0, a.Length, 0, b.Length);
        var r = new List<(int, int, int, int)>(); int x = 0, y = 0;
        foreach (var (i, j) in same.Append((a.Length, b.Length))) { if (i > x || j > y) r.Add((x, i - x, y, j - y)); (x, y) = (i + 1, j + 1); }
        return r;

        void Match(int a0, int a1, int b0, int b1)
        {
            ct.ThrowIfCancellationRequested();
            while (a0 < a1 && b0 < b1 && a[a0] == b[b0]) same.Add((a0++, b0++));
            var tail = 0; while (a0 < a1 - tail && b0 < b1 - tail && a[a1 - tail - 1] == b[b1 - tail - 1]) tail++;
            a1 -= tail; b1 -= tail;
            if (a0 < a1 && b0 < b1)
            {
                var anchors = a1 - a0 + b1 - b0 > 64 ? Anchors(a0, a1, b0, b1) : [];
                if (anchors.Count == 0) Myers(a0, a1, b0, b1);
                else { int x0 = a0, y0 = b0; foreach (var (i, j) in anchors) { Match(x0, i, y0, j); same.Add((i, j)); (x0, y0) = (i + 1, j + 1); } Match(x0, a1, y0, b1); }
            }
            for (; tail > 0; tail--) same.Add((a1++, b1++));
        }
        List<(int, int)> Anchors(int a0, int a1, int b0, int b1)
        {
            var seen = new Dictionary<int, (int I, int J, int CA, int CB)>();
            for (var i = a0; i < a1; i++) seen[a[i]] = seen.TryGetValue(a[i], out var s) ? s with { CA = s.CA + 1 } : (i, 0, 1, 0);
            for (var j = b0; j < b1; j++) if (seen.TryGetValue(b[j], out var s)) seen[b[j]] = s with { J = j, CB = s.CB + 1 };
            var u = seen.Values.Where(s => s is { CA: 1, CB: 1 }).OrderBy(s => s.I).Select(s => (s.I, s.J)).ToList();
            // Subsecuencia creciente más larga
            var tails = new List<int>(); var prev = new int[u.Count];
            for (var i = 0; i < u.Count; i++) { int lo = 0, hi = tails.Count; while (lo < hi) { var m = (lo + hi) / 2; if (u[tails[m]].J < u[i].J) lo = m + 1; else hi = m; } prev[i] = lo > 0 ? tails[lo - 1] : -1; if (lo == tails.Count) tails.Add(i); else tails[lo] = i; }
            var r = new List<(int, int)>(); for (var k = tails.Count > 0 ? tails[^1] : -1; k >= 0; k = prev[k]) r.Add(u[k]); r.Reverse();
            return r;
        }
        void Myers(int a0, int a1, int b0, int b1)
        {
            int n = a1 - a0, m = b1 - b0, max = Math.Min(n + m, MaxEdits), off = max + 1;
            var v = new int[2 * max + 3]; var trace = new List<int[]>();
            for (var d = 0; d <= max; d++)
            {
                if ((d & 63) == 0) ct.ThrowIfCancellationRequested();
                trace.Add(v[(off - d - 1 < 0 ? 0 : off - d - 1)..Math.Min(v.Length, off + d + 2)]);
                for (var k = -d; k <= d; k += 2)
                {
                    var x = k == -d || k != d && v[off + k - 1] < v[off + k + 1] ? v[off + k + 1] : v[off + k - 1] + 1; var y = x - k;
                    while (x < n && y < m && a[a0 + x] == b[b0 + y]) { x++; y++; }
                    v[off + k] = x;
                    if (x < n || y < m) continue;
                    var path = new List<(int, int)>(); (x, y) = (n, m);
                    for (var e = d; e >= 0 && (x > 0 || y > 0); e--)
                    {
                        var t = trace[e]; int At(int q) => t[q + e + 1]; var kk = x - y;
                        var pk = kk == -e || kk != e && At(kk - 1) < At(kk + 1) ? kk + 1 : kk - 1;
                        int px = e == 0 ? 0 : At(pk), py = e == 0 ? 0 : px - pk;
                        while (x > px && y > py) path.Add((a0 + --x, b0 + --y));
                        (x, y) = (px, py);
                    }
                    path.Reverse(); same.AddRange(path);
                    return;
                }
            }
        }
    }

    /// <summary>Dentro de un bloque cambiado, decide qué línea se convirtió en cuál. -1 = sin pareja.</summary>
    private static List<(int A, int B)> Pair(string[] a, string[] b, CancellationToken ct)
    {
        var r = new List<(int, int)>();
        if (a.Length * (long)b.Length > 4000 || a.Length == 0 || b.Length == 0)
        {
            // Demasiadas combinaciones: se emparejan por orden si se parecen
            var n = Math.Min(a.Length, b.Length);
            for (var i = 0; i < Math.Max(a.Length, b.Length); i++) if (i < n && Alike(Bag(a[i]), Bag(b[i])) >= 0.35) r.Add((i, i)); else { if (i < a.Length) r.Add((i, -1)); if (i < b.Length) r.Add((-1, i)); }
            return r;
        }
        var ba = a.Select(Bag).ToArray(); var bb = b.Select(Bag).ToArray();
        var s = new double[a.Length + 1, b.Length + 1]; var like = new double[a.Length, b.Length];
        for (var i = a.Length - 1; i >= 0; i--) { ct.ThrowIfCancellationRequested(); for (var j = b.Length - 1; j >= 0; j--) { like[i, j] = Alike(ba[i], bb[j]); s[i, j] = Math.Max(Math.Max(s[i + 1, j], s[i, j + 1]), like[i, j] >= 0.35 ? s[i + 1, j + 1] + like[i, j] : 0); } }
        int x = 0, y = 0;
        while (x < a.Length || y < b.Length)
            if (x < a.Length && y < b.Length && like[x, y] >= 0.35 && s[x, y] == s[x + 1, y + 1] + like[x, y]) r.Add((x++, y++));
            else if (x < a.Length && (y == b.Length || s[x, y] == s[x + 1, y])) r.Add((x++, -1));
            else r.Add((-1, y++));
        return r;
        static Dictionary<int, int> Bag(string s) { var d = new Dictionary<int, int>(); s = s.Trim().ToLowerInvariant(); if (s.Length > 2000) s = s[..2000]; for (var i = 0; i < s.Length; i++) { var k = i + 1 < s.Length ? s[i] << 16 | s[i + 1] : s[i]; d[k] = d.GetValueOrDefault(k) + 1; } return d; }
        static double Alike(Dictionary<int, int> p, Dictionary<int, int> q) { double t = p.Values.Sum() + q.Values.Sum(), c = 0; foreach (var (k, n) in p) if (q.TryGetValue(k, out var m)) c += Math.Min(n, m); return t == 0 ? 1 : 2 * c / t; }
    }

    private static (List<DiffSpan>, List<DiffSpan>) Inline(string a, string b, DiffOptions o)
    {
        List<DiffSpan> Tokens(string s) => o.Unit == DiffUnit.Char ? [.. Graphemes(s)] : [.. TokenRx().Matches(s).Select(m => new DiffSpan(m.Index, m.Length))];
        var ids = new Dictionary<string, int>();
        int[] Ids(string s, List<DiffSpan> t) => [.. t.Select(p => { var k = s.Substring(p.Start, p.Length); if (o.IgnoreCase) k = k.ToLowerInvariant(); if (o.IgnoreSpace && string.IsNullOrWhiteSpace(k)) k = " "; if (!ids.TryGetValue(k, out var n)) ids[k] = n = ids.Count; return n; })];
        var ta = Tokens(a); var tb = Tokens(b); List<DiffSpan> ra = [], rb = [];
        foreach (var (x, nx, y, ny) in Blocks(Ids(a, ta), Ids(b, tb))) { Add(ra, ta, x, nx, a); Add(rb, tb, y, ny, b); }
        return (ra, rb);
        void Add(List<DiffSpan> r, List<DiffSpan> t, int i, int n, string s)
        {
            if (n == 0) return; var p = t[i].Start; var len = t[i + n - 1].Start + t[i + n - 1].Length - p;
            if (o.IgnoreSpace && string.IsNullOrWhiteSpace(s.Substring(p, len))) return;
            r.Add(new(p, len));
        }
    }
    private static IEnumerable<DiffSpan> Graphemes(string s) { for (var i = 0; i < s.Length;) { var n = System.Globalization.StringInfo.GetNextTextElementLength(s, i); yield return new(i, n); i += n; } }

    /// <summary>Un grupo de diferencias, con - y +.</summary>
    public static string Patch(DiffResult d, int change)
    {
        var (row, n) = d.Changes[change]; var part = d.Rows.Skip(row).Take(n).ToList();
        return string.Join("\n", part.Where(r => r.LeftNo > 0).Select(r => "- " + r.Left).Concat(part.Where(r => r.RightNo > 0).Select(r => "+ " + r.Right)));
    }

    /// <summary>Formato unificado, el que entienden git y patch.</summary>
    public static string Unified(DiffResult d, string nameA = "a", string nameB = "b", int context = 3)
    {
        var sb = new StringBuilder($"--- {nameA}\n+++ {nameB}\n");
        for (var c = 0; c < d.Changes.Count; c++)
        {
            var from = Math.Max(0, d.Changes[c].Row - context); var end = c;
            while (end + 1 < d.Changes.Count && d.Changes[end + 1].Row - (d.Changes[end].Row + d.Changes[end].Count) <= context * 2) end++;
            var to = Math.Min(d.Rows.Count, d.Changes[end].Row + d.Changes[end].Count + context); var part = d.Rows.GetRange(from, to - from); c = end;
            int First(Func<DiffRow, int> no) => part.Select(no).FirstOrDefault(v => v > 0) is > 0 and var v ? v : d.Rows.Take(from).Select(no).DefaultIfEmpty().Max();
            sb.Append($"@@ -{First(r => r.LeftNo)},{part.Count(r => r.LeftNo > 0)} +{First(r => r.RightNo)},{part.Count(r => r.RightNo > 0)} @@\n");
            for (var i = 0; i < part.Count; i++)
            {
                if (part[i].Kind is DiffKind.Equal) { sb.Append(' ').Append(part[i].Left).Append('\n'); continue; }
                var j = i; while (j < part.Count && part[j].Kind != DiffKind.Equal) j++;
                foreach (var r in part.Skip(i).Take(j - i).Where(r => r.LeftNo > 0)) sb.Append('-').Append(r.Left).Append('\n');
                foreach (var r in part.Skip(i).Take(j - i).Where(r => r.RightNo > 0)) sb.Append('+').Append(r.Right).Append('\n');
                i = j - 1;
            }
        }
        return sb.ToString();
    }

    public static string Html(DiffResult d)
    {
        var sb = new StringBuilder("<!doctype html><html lang=\"es\"><meta charset=\"utf-8\"><title>Comparación</title><style>body{font:14px/1.5 'Segoe UI',sans-serif;margin:24px;color:#1b1838}table{border-collapse:collapse;width:100%;table-layout:fixed;font:12.5px/1.5 'Cascadia Mono',Consolas,monospace}td{padding:1px 8px;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere}td.n{width:44px;color:#8a84a8;text-align:right;user-select:none}.a{background:#e3f6ea}.r{background:#fde8e8}.a mark{background:#a5e2bd}.r mark{background:#f5b5b5}</style>");
        sb.Append($"<h1>Comparación</h1><p>{d.Added} añadidas · {d.Removed} eliminadas · {d.Modified} modificadas · {d.Similarity:P0} de similitud</p><table>");
        foreach (var r in d.Rows)
        {
            var (l, g) = r.Kind switch { DiffKind.Added => ("", "a"), DiffKind.Removed => ("r", ""), DiffKind.Modified => ("r", "a"), _ => ("", "") };
            sb.Append($"<tr><td class=\"n\">{No(r.LeftNo)}<td class=\"{l}\">{Mark(r.Left, r.LeftSpans)}<td class=\"n\">{No(r.RightNo)}<td class=\"{g}\">{Mark(r.Right, r.RightSpans)}\n");
        }
        return sb.Append("</table></html>").ToString();
        static string No(int n) => n > 0 ? n.ToString() : "";
        static string Mark(string s, IReadOnlyList<DiffSpan> spans) { var b = new StringBuilder(); var p = 0; foreach (var x in spans) { b.Append(Markdown.Escape(s[p..x.Start])).Append("<mark>").Append(Markdown.Escape(s.Substring(x.Start, x.Length))).Append("</mark>"); p = x.Start + x.Length; } return b.Append(Markdown.Escape(s[p..])).ToString(); }
    }

    [GeneratedRegex(@"\s+")] private static partial Regex SpaceRx();
    [GeneratedRegex(@"\w+|\s+|[^\w\s]")] private static partial Regex TokenRx();
}
