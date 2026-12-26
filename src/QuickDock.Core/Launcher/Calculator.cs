using System.Globalization;

namespace QuickDock.Core.Launcher;

/// <summary>
/// + − × ÷ ^ mod, paréntesis, porcentajes («15% de 200»), factorial, constantes y funciones. Admite coma o punto decimal.
/// Analizador propio: nunca ejecuta código. Los argumentos se separan con punto y coma: raiz(27;3).
/// </summary>
public static class Calculator
{
    public static bool TryEvaluate(string text, out double value, bool degrees = false, double ans = 0)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 300) return false;
        try { value = Evaluate(text, degrees, ans); return true; }
        catch (FormatException) { return false; }
    }

    /// <exception cref="FormatException">Con el motivo, listo para mostrarse.</exception>
    public static double Evaluate(string text, bool degrees = false, double ans = 0)
    {
        if (text.Length > 1000) throw new FormatException("La expresión es demasiado larga");
        var v = new Parser(text.ToLowerInvariant().Replace('×', '*').Replace('·', '*').Replace('÷', '/').Replace('−', '-').Replace("**", "^").Replace("π", "pi").Replace("²", "^2").Replace("³", "^3"), degrees, ans).Parse();
        return double.IsNaN(v) ? throw new FormatException("Sin resultado real") : double.IsInfinity(v) ? throw new FormatException("División entre cero o número demasiado grande") : v;
    }

    /// <summary>Evita que «2024» o «hola» aparezcan como cálculos.</summary>
    public static bool LooksLikeExpression(string s) => s.Any(char.IsDigit) && s.AsSpan().TrimStart("-+ ").IndexOfAny("+-*/^%×÷(!") > 0 || s.Contains("sqrt(");

    public static string Format(double v)
    {
        var a = Math.Abs(v);
        if (a >= 1e15 || a is > 0 and < 1e-9) return v.ToString("G12", CultureInfo.CurrentCulture);
        // 12 cifras significativas: 0,1+0,2 da 0,3 y no 0,30000000000000004
        var r = a >= 1 ? Math.Round(v, Math.Clamp(14 - (int)Math.Floor(Math.Log10(a)), 0, 10)) : Math.Round(v, 12);
        return r.ToString("0.############", CultureInfo.CurrentCulture);
    }

    public static readonly IReadOnlyList<string> Functions = ["sqrt", "cbrt", "raiz", "abs", "sin", "cos", "tan", "asin", "acos", "atan", "sinh", "cosh", "tanh", "ln", "log", "log2", "exp", "round", "floor", "ceil", "min", "max"];

    private sealed class Parser(string s, bool degrees, double ans)
    {
        private int _i, _depth;
        public double Parse() { var v = Sum(); Skip(); return _i == s.Length ? v : throw Bad(); }
        private FormatException Bad()
        {
            Skip();
            return new(_i >= s.Length ? "La expresión está incompleta" : s[_i] == ')' ? "Sobra un paréntesis de cierre" : $"No entiendo «{s[_i..Math.Min(s.Length, _i + 12)]}»");
        }

        private double Sum()
        {
            if (++_depth > 60) throw new FormatException("Demasiados paréntesis anidados");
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
                if (Eat('*') || Word("de") || Word("of")) v *= Unary();
                else if (Eat('/')) v /= Unary();
                else if (Word("mod")) v %= Unary();
                else if (Implicit()) v *= Power(); // 2pi, 3(4+1)
                else return v;
            }
        }
        private bool Implicit() { Skip(); return _i < s.Length && (s[_i] is '(' or '√' || char.IsAsciiLetter(s[_i])); }
        private double Unary()
        {
            if (++_depth > 120) throw new FormatException("Demasiados signos seguidos");
            var v = Eat('-') ? -Unary() : Eat('+') ? Unary() : Power();
            _depth--; return v;
        }
        private double Power()
        {
            var v = Atom();
            while (true) if (Eat('%')) v /= 100; else if (Eat('!')) v = Factorial(v); else break;
            return Eat('^') ? Math.Pow(v, Unary()) : v;
        }
        private static double Factorial(double v)
        {
            if (v < 0 || v != Math.Floor(v)) throw new FormatException("El factorial necesita un entero positivo");
            if (v > 170) throw new FormatException("El factorial admite hasta 170");
            var r = 1.0; for (var i = 2; i <= v; i++) r *= i; return r;
        }
        private double Atom()
        {
            Skip();
            if (Eat('(')) { var v = Sum(); return Eat(')') ? v : throw Bad(); }
            if (Eat('√')) return Math.Sqrt(Atom());
            var a = _i;
            while (_i < s.Length && (char.IsAsciiDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            if (_i > a)
            {
                var n = Number(s[a.._i]);
                // 2e3 y 2e-3; «2e» a secas es 2 × e
                var j = _i; if (j < s.Length && s[j] == 'e') { j++; if (j < s.Length && s[j] is '+' or '-') j++; var d = j; while (j < s.Length && char.IsAsciiDigit(s[j])) j++; if (j > d && int.TryParse(s[(_i + 1)..j], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var e)) { _i = j; return n * Math.Pow(10, e); } }
                return n;
            }
            while (_i < s.Length && (char.IsAsciiLetter(s[_i]) || _i > a && s[_i] is '2' && s[a.._i] == "log")) _i++;
            var w = s[a.._i];
            if (w.Length == 0) throw Bad();
            switch (w) { case "pi": return Math.PI; case "e": return Math.E; case "tau": return Math.Tau; case "phi": return (1 + Math.Sqrt(5)) / 2; case "ans": return ans; }
            double In(double x) => degrees ? x * Math.PI / 180 : x; double Out(double x) => degrees ? x * 180 / Math.PI : x;
            Func<double[], double>? f = w switch
            {
                "sqrt" => x => Math.Sqrt(x[0]), "raiz" or "root" => x => x.Length > 1 ? Root(x[0], x[1]) : Math.Sqrt(x[0]), "cbrt" => x => Math.Cbrt(x[0]), "abs" => x => Math.Abs(x[0]),
                "sin" or "sen" => x => Math.Sin(In(x[0])), "cos" => x => Math.Cos(In(x[0])), "tan" => x => Math.Abs(Math.Cos(In(x[0]))) < 1e-15 ? double.NaN : Math.Tan(In(x[0])),
                "asin" or "arcsin" => x => Out(Math.Asin(x[0])), "acos" or "arccos" => x => Out(Math.Acos(x[0])), "atan" or "arctan" => x => Out(Math.Atan(x[0])),
                "sinh" => x => Math.Sinh(x[0]), "cosh" => x => Math.Cosh(x[0]), "tanh" => x => Math.Tanh(x[0]),
                "ln" => x => Log(x[0]), "log" => x => x.Length > 1 ? Log(x[0]) / Log(x[1]) : x[0] > 0 ? Math.Log10(x[0]) : double.NaN, "log2" => x => x[0] > 0 ? Math.Log2(x[0]) : double.NaN, "exp" => x => Math.Exp(x[0]),
                "round" => x => Math.Round(x[0], x.Length > 1 ? (int)Math.Clamp(x[1], 0, 15) : 0, MidpointRounding.AwayFromZero), "floor" => x => Math.Floor(x[0]), "ceil" => x => Math.Ceiling(x[0]),
                "min" => x => x.Min(), "max" => x => x.Max(), "pow" => x => x.Length > 1 ? Math.Pow(x[0], x[1]) : double.NaN, _ => null,
            };
            if (f is null) { _i = a; throw Bad(); }
            if (!Eat('(')) throw new FormatException($"Falta un paréntesis después de «{w}»");
            var args = new List<double> { Sum() };
            while (Eat(';')) args.Add(Sum());
            return Eat(')') ? f([.. args]) : throw Bad();
        }
        private static double Log(double x) => x > 0 ? Math.Log(x) : double.NaN;
        private static double Root(double x, double n) => x < 0 && Math.Abs(n % 2) == 1 ? -Math.Pow(-x, 1 / n) : Math.Pow(x, 1 / n);
        private static double Number(string t)
        {
            // Si hay ambos separadores, el último es el decimal. Si uno se repite, separa miles.
            int c = t.LastIndexOf(','), d = t.LastIndexOf('.');
            if (c >= 0 && d >= 0) t = c > d ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
            else if (c >= 0) t = t.Count(x => x == ',') > 1 ? t.Replace(",", "") : t.Replace(',', '.');
            else if (t.Count(x => x == '.') > 1) t = t.Replace(".", "");
            return double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException("Número mal escrito");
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
