using QuickDock.Core.Models;

namespace QuickDock.Core.Expansion;

/// <param name="Target">Snippet o automatización que se ejecuta.</param>
public sealed record TriggerRule(string Trigger, TriggerOptions Options, object Target);

/// <param name="Typed">Lo que el usuario escribió, para poder restaurarlo.</param>
/// <param name="Delimiter">Tecla que activó la regla, o '\0' si fue inmediata.</param>
public sealed record TriggerMatch(TriggerRule Rule, string Typed, char Delimiter);

/// <summary>Búfer corto en memoria. Se vacía al cambiar de ventana, hacer clic o mover el cursor.</summary>
public sealed class TriggerMatcher
{
    private const int Capacity = 64;
    private readonly char[] _buffer = new char[Capacity];
    private int _length;
    private volatile TriggerRule[] _rules = [];

    public bool HasRules => _rules.Length > 0;
    public void SetRules(IEnumerable<TriggerRule> rules) =>
        _rules = [.. rules.Where(r => r.Trigger.Length is > 0 and < Capacity).OrderByDescending(r => r.Trigger.Length)];

    public void Reset() { Array.Clear(_buffer); _length = 0; }
    public void Backspace() { if (_length > 0) _buffer[--_length] = '\0'; }

    public TriggerMatch? Push(char c, string app)
    {
        var delimiter = c switch { ' ' => Activation.Space, '\r' or '\n' => Activation.Enter, '\t' => Activation.Tab, _ => Activation.None };
        if (delimiter != Activation.None)
        {
            var hit = Find(delimiter, app, c);
            if (hit is not null || delimiter != Activation.Space) { Reset(); return hit; }
        }
        if (_length == Capacity) { Array.Copy(_buffer, 1, _buffer, 0, Capacity - 1); _length--; }
        _buffer[_length++] = c;
        var match = Find(Activation.Immediate, app, '\0');
        if (match is not null) Reset();
        return match;
    }

    private TriggerMatch? Find(Activation how, string app, char delimiter)
    {
        foreach (var r in _rules)
        {
            var t = r.Trigger;
            if ((r.Options.Activation & how) == 0 || t.Length > _length) continue;
            var start = _length - t.Length;
            if (!_buffer.AsSpan(start, t.Length).Equals(t, r.Options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) continue;
            if (r.Options.WholeWord && start > 0 && IsWord(_buffer[start - 1])) continue;
            if (!AppAllowed(r.Options, app)) continue;
            return new TriggerMatch(r, new string(_buffer, start, t.Length), delimiter);
        }
        return null;
    }

    public static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    public static bool AppAllowed(TriggerOptions o, string app)
    {
        if (o.OnlyApps.Count > 0 && !AppList.Contains(o.OnlyApps, app)) return false;
        return !AppList.Contains(o.ExceptApps, app);
    }
}

public static class AppList
{
    public static bool Contains(IEnumerable<string> list, string app) =>
        app.Length > 0 && list.Any(a => Clean(a).Equals(Clean(app), StringComparison.OrdinalIgnoreCase));
    private static string Clean(string s) { s = s.Trim(); return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s[..^4] : s; }
}

public sealed record TriggerConflict(string A, string B, bool Blocking, string Message);

public static class ConflictDetector
{
    /// <summary>Compara un disparador con los demás. Los elementos del mismo objeto se ignoran.</summary>
    public static List<TriggerConflict> Check(TriggerRule rule, IEnumerable<TriggerRule> others)
    {
        var list = new List<TriggerConflict>();
        var t = rule.Trigger;
        if (t.Length == 0) return list;
        if (t.Any(char.IsWhiteSpace)) list.Add(new(t, "", true, "Un disparador no puede llevar espacios."));
        if (t.Length == 1) list.Add(new(t, "", false, "Con un solo carácter se activará al escribir normalmente."));
        else if (rule.Options.Activation.HasFlag(Activation.Immediate) && TriggerMatcher.IsWord(t[^1]))
            list.Add(new(t, "", false, "Termina en letra: puede saltar a mitad de una palabra. Prueba a terminarlo en «:» o a activarlo con espacio."));
        foreach (var o in others)
        {
            if (o.Trigger.Length == 0 || ReferenceEquals(o.Target, rule.Target) || !Overlap(rule.Options, o.Options)) continue;
            var cmp = rule.Options.CaseSensitive && o.Options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (t.Equals(o.Trigger, cmp)) list.Add(new(t, o.Trigger, true, $"«{o.Trigger}» ya está en uso."));
            else if (Shadows(rule, o, cmp)) list.Add(new(t, o.Trigger, true, $"«{t}» saltaría antes de terminar de escribir «{o.Trigger}»."));
            else if (Shadows(o, rule, cmp)) list.Add(new(t, o.Trigger, true, $"«{o.Trigger}» saltaría antes de terminar de escribir «{t}»."));
        }
        return list;
    }

    private static bool Shadows(TriggerRule a, TriggerRule b, StringComparison cmp)
    {
        if (!a.Options.Activation.HasFlag(Activation.Immediate)) return false;
        for (var i = b.Trigger.IndexOf(a.Trigger, cmp); i >= 0 && i + a.Trigger.Length < b.Trigger.Length; i = b.Trigger.IndexOf(a.Trigger, i + 1, cmp))
            if (i == 0 || !a.Options.WholeWord || !TriggerMatcher.IsWord(b.Trigger[i - 1])) return true;
        return false;
    }

    private static bool Overlap(TriggerOptions a, TriggerOptions b)
    {
        if (a.OnlyApps.Count > 0 && b.OnlyApps.Count > 0) return a.OnlyApps.Any(x => AppList.Contains(b.OnlyApps, x));
        if (a.OnlyApps.Count > 0) return !a.OnlyApps.All(x => AppList.Contains(b.ExceptApps, x));
        if (b.OnlyApps.Count > 0) return !b.OnlyApps.All(x => AppList.Contains(a.ExceptApps, x));
        return true;
    }
}
