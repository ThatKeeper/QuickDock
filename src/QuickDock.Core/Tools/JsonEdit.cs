namespace QuickDock.Core.Tools;

/// <summary>Cambios sobre el texto original: solo se toca lo editado, así el resto conserva su formato y se puede deshacer.</summary>
public static class JsonEdit
{
    private static int From(string t, JNode n) => n.RawKey is null ? n.Start : t.LastIndexOf(n.RawKey, n.Start - 1, StringComparison.Ordinal);
    /// <summary>Dónde empieza la clave o el elemento.</summary>
    public static int Start(string text, JNode n) => From(text, n);
    public static string SetValue(string t, JNode n, string literal) => t[..n.Start] + literal + t[n.End..];
    public static string Rename(string t, JNode n, string key) { if (n.RawKey is null) throw new FormatException("Los elementos de una lista no tienen nombre"); if (n.Parent!.Items.Any(i => i != n && i.Key == key)) throw new FormatException($"Ya hay otra clave «{key}» en ese objeto"); var s = From(t, n); return t[..s] + JsonToolkit.Quote(key) + t[(s + n.RawKey.Length)..]; }
    public static string Remove(string t, JNode n)
    {
        if (n.Parent is not { } p) throw new FormatException("No se puede quitar la raíz");
        if (n.Index + 1 < p.Items.Count) return t[..From(t, n)] + t[From(t, p.Items[n.Index + 1])..];
        return n.Index > 0 ? t[..p.Items[n.Index - 1].End] + t[n.End..] : t[..(p.Start + 1)] + t[(p.End - 1)..];
    }
    /// <param name="key">Solo para objetos.</param>
    public static string Add(string t, JNode box, string? key, string literal)
    {
        if (!box.IsContainer) throw new FormatException("Solo se puede añadir dentro de un objeto o una lista");
        if (box.Kind == JKind.Object && (key is null || box.Items.Any(i => i.Key == key))) throw new FormatException(key is null ? "Falta la clave" : $"Ya hay una clave «{key}» en ese objeto");
        var item = (box.Kind == JKind.Object ? JsonToolkit.Quote(key!) + ": " : "") + literal;
        if (box.Items.Count == 0) return t[..(box.Start + 1)] + item + t[(box.End - 1)..];
        var last = box.Items[^1]; var s = From(t, last); var i = s; while (i > 0 && t[i - 1] is ' ' or '\t') i--; var gap = i > 0 && t[i - 1] == '\n' ? "\n" + t[i..s] : " ";
        return t[..last.End] + "," + gap + item + t[last.End..];
    }
}
