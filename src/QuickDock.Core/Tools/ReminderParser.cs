using System.Globalization;
using System.Text.RegularExpressions;
using QuickDock.Core.Text;

namespace QuickDock.Core.Tools;

public enum RepeatKind { None, Daily, Weekly, Monthly, Custom }
public enum Priority { Low, Normal, High }

/// <summary>Cada cuánto se repite. Weekly admite varios días; Custom es «cada N días».</summary>
public sealed record Repeat(RepeatKind Kind = RepeatKind.None, int Every = 1, IReadOnlyList<DayOfWeek>? Days = null)
{
    public static readonly Repeat Never = new();

    /// <summary>Próxima vez estrictamente posterior a <paramref name="after"/>, a partir de la fecha original.</summary>
    public DateTime? Next(DateTime start, DateTime after)
    {
        var n = Math.Max(1, Every);
        switch (Kind)
        {
            case RepeatKind.None: return start > after ? start : null;
            case RepeatKind.Monthly:
                // Desde la fecha original: el día 31 pasa por febrero y vuelve al 31
                for (var i = Math.Max(0, ((after.Year - start.Year) * 12 + after.Month - start.Month) / n - 1); ; i++) if (start.AddMonths(i * n) is var m && m > after) return m;
            case RepeatKind.Weekly when Days is { Count: > 0 }:
                var week = start.Date.AddDays(-(int)start.DayOfWeek); var from = start > after ? start.Date : after.Date;
                for (var d = from; ; d = d.AddDays(1)) if (Days.Contains(d.DayOfWeek) && (int)(d - week).TotalDays / 7 % n == 0 && d + start.TimeOfDay is var t && t > after && t >= start) return t;
            default:
                var step = Kind == RepeatKind.Weekly ? 7 * n : Kind == RepeatKind.Daily && Every < 1 ? 1 : n;
                if (start > after) return start;
                var next = start.AddDays(Math.Ceiling((after - start).TotalDays / step) * step);
                return next > after ? next : next.AddDays(step);
        }
    }

    public string Describe(CultureInfo? c = null)
    {
        c ??= CultureInfo.CurrentCulture; var n = Math.Max(1, Every);
        return Kind switch
        {
            RepeatKind.Daily => n == 1 ? "Cada día" : $"Cada {n} días", RepeatKind.Custom => n == 1 ? "Cada día" : $"Cada {n} días", RepeatKind.Monthly => n == 1 ? "Cada mes" : $"Cada {n} meses",
            RepeatKind.Weekly => (n == 1 ? "Cada semana" : $"Cada {n} semanas") + (Days is { Count: > 0 } ? ": " + string.Join(", ", Days.OrderBy(d => ((int)d + 6) % 7).Select(d => c.DateTimeFormat.GetDayName(d))) : ""),
            _ => "Una vez",
        };
    }
}

public sealed record ParsedReminder(string Title, DateTime When, Repeat Repeat, string Note = "");

/// <summary>
/// «30m Revisar correo», «mañana 9:00 Entregar», «cada lunes 18:00 …», «tomorrow at 9 …».
/// Devuelve todas las lecturas razonables: si hay más de una, el usuario elige y nada se da por supuesto.
/// </summary>
public static partial class ReminderParser
{
    private static readonly Dictionary<string, DayOfWeek> Days = new()
    {
        ["lunes"] = DayOfWeek.Monday, ["martes"] = DayOfWeek.Tuesday, ["miercoles"] = DayOfWeek.Wednesday, ["jueves"] = DayOfWeek.Thursday, ["viernes"] = DayOfWeek.Friday, ["sabado"] = DayOfWeek.Saturday, ["domingo"] = DayOfWeek.Sunday,
        ["monday"] = DayOfWeek.Monday, ["tuesday"] = DayOfWeek.Tuesday, ["wednesday"] = DayOfWeek.Wednesday, ["thursday"] = DayOfWeek.Thursday, ["friday"] = DayOfWeek.Friday, ["saturday"] = DayOfWeek.Saturday, ["sunday"] = DayOfWeek.Sunday,
    };
    private static readonly string[] Months = ["enero|january|ene|jan", "febrero|february|feb", "marzo|march|mar", "abril|april|abr|apr", "mayo|may", "junio|june|jun", "julio|july|jul", "agosto|august|ago|aug", "septiembre|september|sep|sept", "octubre|october|oct", "noviembre|november|nov", "diciembre|december|dic|dec"];

    public static List<ParsedReminder> Parse(string text, DateTime? at = null, CultureInfo? culture = null)
    {
        var now = at ?? DateTime.Now; culture ??= CultureInfo.CurrentCulture; now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries); var p = 0;
        string W(int i) => p + i < words.Length ? Plain(words[p + i]) : "";
        bool Take(params string[] any) { if (!any.Contains(W(0))) return false; p++; return true; }

        // Dentro de un rato: «30m», «1h30», «en 2 horas»
        var save = p; Take("en", "in", "dentro"); Take("de");
        if (Span(ref p) is { } span && span > TimeSpan.Zero) { Take("para", "to"); return Title() is { Length: > 0 } t0 ? [new(t0, now + span, Repeat.Never)] : []; }
        p = save;

        var repeat = Repeat.Never; List<DateTime> dates = []; var noteDate = ""; bool named = false, yearless = false;
        if (Take("cada", "every", "todos", "todas", "diario", "daily") is var rep && rep)
        {
            var first = Plain(words[p - 1]); if (first is "todos" or "todas") Take("los", "las");
            var n = 1; if (int.TryParse(W(0), out var k) && k is > 0 and < 1000) { n = k; p++; }
            if (first is "diario" or "daily" || Take("dia", "dias", "day", "days")) repeat = new(n == 1 ? RepeatKind.Daily : RepeatKind.Custom, n);
            else if (Take("semana", "semanas", "week", "weeks")) repeat = new(RepeatKind.Weekly, n);
            else if (Take("mes", "meses", "month", "months")) repeat = new(RepeatKind.Monthly, n);
            else if (Take("laborable", "laborables", "weekday", "weekdays")) repeat = new(RepeatKind.Weekly, 1, [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]);
            else
            {
                var list = new List<DayOfWeek>();
                while (true)
                {
                    var i = p; if (list.Count > 0) Take("y", "and");
                    if (Day(W(0)) is { } d) { if (!list.Contains(d)) list.Add(d); p++; } else { p = i; break; }
                }
                if (list.Count == 0) return [];
                repeat = new(RepeatKind.Weekly, n, list);
            }
        }
        else Date();

        var times = Time(out var noteTime, dates.Count > 0 || rep);
        if (times.Count > 0 && dates.Count == 0 && !rep) Date(); // «9:00 mañana Llamar»
        if (dates.Count == 0 && !rep && times.Count == 0) return [];
        if (times.Count == 0) { times = [new(9, 0, 0)]; noteTime = "sin hora: a las 9:00"; }
        var title = Title(); if (title.Length == 0) return [];

        var r = new List<ParsedReminder>();
        if (dates.Count == 0) dates.Add(now.Date);
        foreach (var d in dates) foreach (var t in times)
        {
            var w = d + t; var note = string.Join(" · ", new[] { dates.Count > 1 ? noteDate : "", noteTime }.Where(x => x.Length > 0));
            // «cada 3 días 9:00» empieza en cuanto se pueda, no dentro de tres días
            if (rep) w = w <= now && repeat.Kind is RepeatKind.Daily or RepeatKind.Custom && w <= now ? w.AddDays(1) : repeat.Next(w, now) ?? w;
            else if (w <= now)
            {
                if (named) continue;
                if (yearless) w = w.AddYears(1);
                else if (dates.Count > 1) continue; // «miércoles» con la hora de hoy pasada: queda la otra lectura
                else { w = w.AddDays(1); note = note.Length > 0 ? note + " · la hora de hoy ya pasó" : "la hora de hoy ya pasó"; }
            }
            if (w > now) r.Add(new(title, w, repeat, note));
        }
        return [.. r.DistinctBy(x => x.When).Take(4)];

        string Title() => string.Join(' ', words.Skip(p)).Trim(' ', ',', ':', '-');

        void Date()
        {
            var s = p; Take("el", "on", "this", "este"); var next = Take("proximo", "next");
            var w = W(0);
            if (w is "hoy" or "today") { p++; dates.Add(now.Date); named = false; return; }
            if (w is "manana" or "tomorrow") { p++; dates.Add(now.Date.AddDays(1)); return; }
            if (w == "pasado" && W(1) == "manana") { p += 2; dates.Add(now.Date.AddDays(2)); return; }
            if (Day(w) is { } day)
            {
                p++; var d = ((int)day - (int)now.DayOfWeek + 7) % 7; dates.Add(now.Date.AddDays(d));
                // «el lunes» siendo lunes puede ser hoy o dentro de una semana
                if (d == 0) { if (next) dates[0] = now.Date.AddDays(7); else { dates.Add(now.Date.AddDays(7)); noteDate = "hoy también es " + culture.DateTimeFormat.GetDayName(day); } }
                return;
            }
            if (IsoRx().Match(w) is { Success: true } iso && Make(G(iso, 1), G(iso, 2), G(iso, 3)) is { } a) { p++; named = true; dates.Add(a); return; }
            if (SlashRx().Match(w) is { Success: true } m)
            {
                int x = G(m, 1), y = G(m, 2), year = m.Groups[3].Success ? G(m, 3) is var z && z < 100 ? 2000 + z : G(m, 3) : 0; (named, yearless) = (year > 0, year == 0);
                var dayFirst = culture.DateTimeFormat.ShortDatePattern.IndexOf('d') < culture.DateTimeFormat.ShortDatePattern.IndexOf('M');
                foreach (var (dd, mm) in dayFirst ? new[] { (x, y), (y, x) } : [(y, x), (x, y)]) if (Make(year > 0 ? year : now.Year, mm, dd) is { } d) dates.Add(d);
                dates = [.. dates.Distinct()]; noteDate = "día y mes pueden leerse al revés";
                if (dates.Count > 0) { p++; return; }
            }
            if (int.TryParse(w, out var dn) && dn is > 0 and < 32) // «25 de diciembre»
            {
                var i = W(1) is "de" or "of" ? 2 : 1; var mo = Array.FindIndex(Months, q => q.Split('|').Contains(W(i)));
                if (mo >= 0 && Make(now.Year, mo + 1, dn) is { } d) { p += i + 1; yearless = true; dates.Add(d); return; }
            }
            p = s;
        }
        List<TimeSpan> Time(out string note, bool dated)
        {
            note = ""; var s = p; var said = Take("a", "at"); if (said) Take("las", "la");
            var m = TimeRx().Match(W(0));
            if (!m.Success || !said && !m.Groups[2].Success && !m.Groups[3].Success && !(W(1) is "am" or "pm") && !(dated && W(1).Length > 0 && !Units.IsMatch(W(1)))) { p = s; return []; }
            int h = G(m, 1), min = m.Groups[2].Success ? G(m, 2) : 0; var half = m.Groups[3].Value.Replace(".", "");
            if (h > 23 || min > 59) { p = s; return []; }
            p++; if (half.Length == 0 && W(0) is "am" or "pm") { half = W(0); p++; }
            if (half.Length > 0) { if (h is 0 or > 12) { p = s; return []; } return [new(h % 12 + (half == "pm" ? 12 : 0), min, 0)]; }
            if (W(0) == "de" && W(1) == "la" && W(2) is "manana" or "tarde" or "noche") { var pm = W(2) != "manana"; p += 3; return [new(h % 12 + (pm ? 12 : 0), min, 0)]; }
            // «a las 5» sin minutos: por la mañana o por la tarde. «05:00» y «17:00» son exactas.
            if (m.Groups[2].Success || h is 0 or > 11) return [new(h, min, 0)];
            note = "¿mañana o tarde?"; return h < 7 ? [new(h + 12, 0, 0), new(h, 0, 0)] : [new(h, 0, 0), new(h + 12, 0, 0)];
        }
        TimeSpan? Span(ref int at)
        {
            var total = TimeSpan.Zero; var any = false;
            while (at < words.Length)
            {
                var w = Plain(words[at]);
                if (HourMinRx().Match(w) is { Success: true } hm) { total += new TimeSpan(G(hm, 1), G(hm, 2), 0); at++; any = true; continue; }
                var m = SpanRx().Match(w); var one = 1;
                if (!m.Success && at + 1 < words.Length && (int.TryParse(w, out one) || w is "un" or "una" or "an" or "a" && (one = 1) == 1) && Unit(Plain(words[at + 1])) is { } u) { total += u * one; at += 2; any = true; }
                else if (m.Success && Unit(m.Groups[2].Value) is { } v && G(m, 1) < 100000) { total += v * G(m, 1); at++; any = true; }
                else if (any && w is "y" or "and" && at + 1 < words.Length && (char.IsDigit(words[at + 1][0]) || Plain(words[at + 1]) == "media")) { if (Plain(words[at + 1]) == "media") { total += TimeSpan.FromMinutes(30); at++; } at++; }
                else break;
            }
            return any && total < TimeSpan.FromDays(3660) ? total : null;
        }
        DateTime? Make(int y, int m, int d) => y is > 2000 and < 2200 && m is > 0 and < 13 && d > 0 && d <= DateTime.DaysInMonth(y, m) ? new DateTime(y, m, d) : null;
    }
    private static DayOfWeek? Day(string w) => Days.TryGetValue(w, out var d) ? d : w.Length > 0 && Days.TryGetValue(w.TrimEnd('s'), out d) ? d : w == "sabados" ? DayOfWeek.Saturday : w == "domingos" ? DayOfWeek.Sunday : null;
    private static TimeSpan? Unit(string s) => s switch
    {
        "s" or "seg" or "segundo" or "segundos" or "sec" or "second" or "seconds" => TimeSpan.FromSeconds(1), "m" or "min" or "mins" or "minuto" or "minutos" or "minute" or "minutes" => TimeSpan.FromMinutes(1),
        "h" or "hr" or "hora" or "horas" or "hour" or "hours" => TimeSpan.FromHours(1), "d" or "dia" or "dias" or "day" or "days" => TimeSpan.FromDays(1), "sem" or "semana" or "semanas" or "w" or "week" or "weeks" => TimeSpan.FromDays(7), _ => null,
    };
    private static string Plain(string s) => TextNormalizer.Fold(s).TrimEnd(',').Trim();
    private static int G(Match m, int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
    private static readonly Regex Units = new("^(de|/)$");

    [GeneratedRegex(@"^(\d{4})-(\d{1,2})-(\d{1,2})$")] private static partial Regex IsoRx();
    [GeneratedRegex(@"^(\d{1,2})[/.-](\d{1,2})(?:[/.-](\d{4}|\d{2}))?$")] private static partial Regex SlashRx();
    [GeneratedRegex(@"^(\d{1,2})(?:[:.h](\d{2}))?(am|pm|a\.m\.?|p\.m\.?)?$")] private static partial Regex TimeRx();
    [GeneratedRegex(@"^(\d{1,2})h(\d{1,2})m?$")] private static partial Regex HourMinRx();
    [GeneratedRegex(@"^(\d{1,6})([a-z]+)$")] private static partial Regex SpanRx();
}
