using QuickDock.Core.Text;

namespace QuickDock.Core.Launcher;

public sealed class LauncherItem
{
    /// <summary>Identidad estable: ordena por uso y sirve de favorito.</summary>
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Glyph { get; init; } = "\uE8A7";
    /// <summary>Ruta de la que la interfaz obtiene un icono real.</summary>
    public string? IconPath { get; init; }
    public string Keywords { get; init; } = "";
    public double Score { get; set; }
    public bool Favorite { get; set; }
    /// <summary>Se calcula solo para el elemento seleccionado.</summary>
    public Func<string?>? Preview { get; init; }
    /// <summary>Si no es null, Enter escribe esto en la búsqueda en lugar de ejecutar.</summary>
    public string? Complete { get; init; }
    public Action? Run { get; init; }
    public Action? RunAlt { get; init; }
}

/// <summary>Punto de extensión. Debe responder rápido: lo lento se carga antes en segundo plano.</summary>
public interface ILauncherProvider
{
    IEnumerable<LauncherItem> Query(string query, CancellationToken ct);
}

/// <summary>Órdenes que empiezan por «>»: solo responden los proveedores que las entienden.</summary>
public interface ICommandLine
{
    IEnumerable<LauncherItem> Command(string line, CancellationToken ct);
}

public static class Fuzzy
{
    /// <returns>0 si no coincide; hasta 100 si es idéntico.</returns>
    public static double Score(string query, string text)
    {
        var q = TextNormalizer.Fold(query);
        var t = TextNormalizer.Fold(text);
        if (q.Length == 0) return 1;
        if (t.Length == 0) return 0;
        if (t == q) return 100;
        if (t.StartsWith(q)) return 90 - Math.Min(10, (t.Length - q.Length) * 0.3);
        var at = t.IndexOf(q, StringComparison.Ordinal);
        if (at > 0) return (IsStart(t, at) ? 78 : 58) - Math.Min(8, at * 0.2);
        if (q.Contains(' ') && q.Split(' ').All(w => t.Contains(w))) return 55;
        // Iniciales y letras sueltas: «vsc» encuentra «Visual Studio Code»
        int ti = 0, starts = 0, gaps = 0, last = -1;
        foreach (var c in q)
        {
            if (c == ' ') continue;
            var found = -1;
            for (var i = ti; i < t.Length; i++) if (t[i] == c && IsStart(t, i)) { found = i; break; }
            var near = t.IndexOf(c, ti);
            if (found < 0 || near == last + 1) found = near;
            if (found < 0) return 0;
            if (IsStart(t, found)) starts++;
            if (last >= 0 && found != last + 1) gaps++;
            last = found; ti = found + 1;
        }
        if (starts == q.Length) return 65;
        return q.Length >= 3 && gaps <= 2 ? Math.Max(5, 35 - gaps * 8 + starts * 3) : 0;
    }

    private static bool IsStart(string t, int i) => i == 0 || !char.IsLetterOrDigit(t[i - 1]);
}

public sealed class LauncherEngine(IReadOnlyList<ILauncherProvider> providers)
{
    public Func<Dictionary<string, (int Count, DateTime Last)>> Usage { get; set; } = () => [];
    public Func<HashSet<string>> Favorites { get; set; } = () => [];

    public List<LauncherItem> Search(string query, int max = 40, CancellationToken ct = default)
    {
        var line = query.TrimStart(); if (line.StartsWith('>')) return Commands(line[1..].Trim(), max, ct);
        var usage = Usage();
        var fav = Favorites();
        var items = new Dictionary<string, LauncherItem>();
        foreach (var p in providers)
        {
            foreach (var item in p.Query(query.Trim(), ct))
            {
                if (ct.IsCancellationRequested) return [];
                if (item.Score <= 0) continue;
                item.Favorite = fav.Contains(item.Key);
                var used = usage.TryGetValue(item.Key, out var u);
                if (query.Trim().Length == 0 && !item.Favorite && !used) continue; // sin búsqueda: solo lo tuyo
                if (used) item.Score += Frecency(u.Count, u.Last, DateTime.Now);
                if (item.Favorite) item.Score += 12;
                if (!items.TryGetValue(item.Key, out var prev) || prev.Score < item.Score) items[item.Key] = item;
            }
        }
        return [.. items.Values.OrderByDescending(i => i.Score).ThenBy(i => i.Title.Length).ThenBy(i => i.Title).Take(max)];
    }

    private List<LauncherItem> Commands(string line, int max, CancellationToken ct)
    {
        var fav = Favorites(); var items = providers.OfType<ICommandLine>().SelectMany(p => p.Command(line, ct)).TakeWhile(_ => !ct.IsCancellationRequested).Where(i => i.Score > 0).ToList();
        foreach (var i in items) if (i.Favorite = fav.Contains(i.Key)) i.Score += 12;
        return [.. items.DistinctBy(i => i.Key).OrderByDescending(i => i.Score).Take(max)];
    }

    /// <summary>Hasta 20 puntos; el uso pierde peso a la mitad cada dos semanas.</summary>
    public static double Frecency(int count, DateTime last, DateTime now) =>
        Math.Min(20, Math.Log2(count + 1) * 5) * Math.Pow(0.5, Math.Max(0, (now - last).TotalDays) / 14);
}
