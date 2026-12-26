using System.Globalization;

namespace QuickDock.Core.Launcher;

/// <summary>+ − × ÷ ^ mod, paréntesis, porcentajes («15% de 200»), constantes y funciones. Admite coma o punto decimal.</summary>
public static class Calculator
{
    public static bool TryEvaluate(string text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 300) return false;
        try
        {
            var p = new Parser(text.ToLowerInvariant().Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace("**", "^"));
            value = p.Parse();
            return double.IsFinite(value);
        }
        catch (FormatException) { return false; }
    }

    /// <summary>Evita que «2024» o «hola» aparezcan como cálculos.</summary>
    public static bool LooksLikeExpression(string s) => s.Any(char.IsDigit) && s.AsSpan().TrimStart("-+ ").IndexOfAny("+-*/^%×÷(") > 0 || s.Contains("sqrt(");

    public static string Format(double v)
    {
        var r = Math.Round(v, 10);
        return (r == 0 && v != 0 ? v : r).ToString("0.##########", CultureInfo.CurrentCulture) is var t && t != "0" || v == 0 ? t : v.ToString("G6", CultureInfo.CurrentCulture);
    }

    private sealed class Parser(string s)
    {
        private int _i, _depth;
        public double Parse() { var v = Sum(); Skip(); return _i == s.Length ? v : throw new FormatException(); }

        private double Sum()
        {
            if (++_depth > 60) throw new FormatException();
            var v = Product();
            while (true)
            {
                if (Eat('+')) v += Rhs(v); else if (Eat('-')) v -= Rhs(v); else { _depth--; return v; }
            }
        }
        // «200 + 10%» suma el 10 % de 200, como una calculadora de mesa.
        private double Rhs(double left)
        {
            var start = _i;
            var v = Product();
            return _i > 0 && s[start.._i].TrimEnd() is var t && t.EndsWith('%') && t.AsSpan().IndexOfAny("*/^(") < 0 ? left * v : v;
        }
        private double Product()
        {
            var v = Unary();
            while (true)
            {
                if (Eat('*') || Word("de")) v *= Unary();
                else if (Eat('/')) v /= Unary();
                else if (Word("mod")) v %= Unary();
                else return v;
            }
        }
        private double Unary() => Eat('-') ? -Unary() : Eat('+') ? Unary() : Power();
        private double Power()
        {
            var v = Atom();
            while (Eat('%')) v /= 100;
            return Eat('^') ? Math.Pow(v, Unary()) : v;
        }
        private double Atom()
        {
            Skip();
            if (Eat('(')) { var v = Sum(); return Eat(')') ? v : throw new FormatException(); }
            var a = _i;
            while (_i < s.Length && (char.IsAsciiDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            if (_i > a) return Number(s[a.._i]);
            while (_i < s.Length && char.IsAsciiLetter(s[_i])) _i++;
            var w = s[a.._i];
            if (w == "pi") return Math.PI;
            if (w == "e") return Math.E;
            Func<double, double> f = w switch
            {
                "sqrt" or "raiz" => Math.Sqrt, "abs" => Math.Abs, "sin" or "sen" => Math.Sin, "cos" => Math.Cos, "tan" => Math.Tan,
                "ln" => Math.Log, "log" => Math.Log10, "round" => Math.Round, "floor" => Math.Floor, "ceil" => Math.Ceiling, _ => throw new FormatException(),
            };
            if (!Eat('(')) throw new FormatException();
            var x = Sum();
            return Eat(')') ? f(x) : throw new FormatException();
        }
        private static double Number(string t)
        {
            // Si hay ambos separadores, el último es el decimal. Si uno se repite, separa miles.
            int c = t.LastIndexOf(','), d = t.LastIndexOf('.');
            if (c >= 0 && d >= 0) t = c > d ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
            else if (c >= 0) t = t.Count(x => x == ',') > 1 ? t.Replace(",", "") : t.Replace(',', '.');
            else if (t.Count(x => x == '.') > 1) t = t.Replace(".", "");
            return double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException();
        }
        private void Skip() { while (_i < s.Length && char.IsWhiteSpace(s[_i])) _i++; }
        private bool Eat(char c) { Skip(); if (_i < s.Length && s[_i] == c) { _i++; return true; } return false; }
        private bool Word(string w)
        {
            Skip();
            if (string.CompareOrdinal(s, _i, w, 0, w.Length) != 0 || _i + w.Length < s.Length && char.IsLetter(s[_i + w.Length])) return false;
            _i += w.Length;
            return true;
        }
    }
}
