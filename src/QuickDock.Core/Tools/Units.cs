using System.Text.RegularExpressions;
using QuickDock.Core.Launcher;
using QuickDock.Core.Text;

namespace QuickDock.Core.Tools;

public sealed record Unit(string Symbol, string Name, double Factor, double Offset, params string[] Words);

/// <summary>Conversión de unidades. Sin divisas: el cambio exige consultar Internet.</summary>
public static partial class Units
{
    // Valor en la unidad base = (v + Offset) × Factor
    public static readonly IReadOnlyList<(string Name, Unit[] Items)> Groups =
    [
        ("Longitud", [U("mm", "Milímetro", 0.001), U("cm", "Centímetro", 0.01), U("m", "Metro", 1), U("km", "Kilómetro", 1000), U("in", "Pulgada", 0.0254, "pulgadas inch inches \""), U("ft", "Pie", 0.3048, "pies feet foot"), U("yd", "Yarda", 0.9144, "yardas yards"), U("mi", "Milla", 1609.344, "millas miles mile"), U("nmi", "Milla náutica", 1852), U("µm", "Micrómetro", 1e-6, "um micras")]),
        ("Masa", [U("mg", "Miligramo", 1e-6), U("g", "Gramo", 0.001), U("kg", "Kilogramo", 1, "kilos kilo"), U("t", "Tonelada", 1000), U("oz", "Onza", 0.028349523125, "ounce ounces"), U("lb", "Libra", 0.45359237, "lbs pound pounds"), U("qq", "Quintal (100 lb)", 45.359237)]),
        ("Temperatura", [new("°C", "Celsius", 1, 0, "c", "celsius"), new("°F", "Fahrenheit", 5 / 9.0, -32, "f", "fahrenheit"), new("K", "Kelvin", 1, -273.15, "k", "kelvin")]),
        ("Volumen", [U("ml", "Mililitro", 0.001, "cc"), U("L", "Litro", 1), U("m³", "Metro cúbico", 1000, "m3"), U("gal", "Galón (EE. UU.)", 3.785411784, "gallon gallons galones"), U("qt", "Cuarto", 0.946352946), U("pt", "Pinta", 0.473176473), U("cup", "Taza", 0.2365882365, "tazas cups"), U("fl oz", "Onza líquida", 0.0295735295625, "floz"), U("tbsp", "Cucharada", 0.01478676478125), U("tsp", "Cucharadita", 0.00492892159375)]),
        ("Área", [U("cm²", "Centímetro cuadrado", 1e-4, "cm2"), U("m²", "Metro cuadrado", 1, "m2"), U("km²", "Kilómetro cuadrado", 1e6, "km2"), U("ha", "Hectárea", 1e4), U("ft²", "Pie cuadrado", 0.09290304, "ft2"), U("ac", "Acre", 4046.8564224), U("tarea", "Tarea dominicana", 628.863)]),
        ("Velocidad", [U("m/s", "Metro por segundo", 1, "ms"), U("km/h", "Kilómetro por hora", 1 / 3.6, "kmh kph"), U("mph", "Milla por hora", 0.44704), U("kn", "Nudo", 1852 / 3600.0, "nudos knots")]),
        ("Tiempo", [U("ms", "Milisegundo", 0.001), U("s", "Segundo", 1, "seg sec"), U("min", "Minuto", 60), U("h", "Hora", 3600, "hours hour"), U("d", "Día", 86400, "days day"), U("sem", "Semana", 604800, "weeks week"), U("año", "Año (365,25 días)", 31557600, "years year")]),
        ("Datos", [U("bit", "Bit", 0.125), U("B", "Byte", 1), U("KB", "Kilobyte", 1e3), U("MB", "Megabyte", 1e6), U("GB", "Gigabyte", 1e9), U("TB", "Terabyte", 1e12), U("KiB", "Kibibyte", 1024), U("MiB", "Mebibyte", 1048576), U("GiB", "Gibibyte", 1073741824), U("TiB", "Tebibyte", 1099511627776)]),
        ("Presión", [U("Pa", "Pascal", 1), U("kPa", "Kilopascal", 1000), U("bar", "Bar", 1e5), U("psi", "PSI", 6894.757293168), U("atm", "Atmósfera", 101325), U("mmHg", "Milímetro de mercurio", 133.322387415)]),
        ("Energía", [U("J", "Julio", 1), U("kJ", "Kilojulio", 1000), U("cal", "Caloría", 4.184), U("kcal", "Kilocaloría", 4184), U("Wh", "Vatio-hora", 3600), U("kWh", "Kilovatio-hora", 3.6e6), U("BTU", "BTU", 1055.05585262)]),
        ("Ángulo", [U("°", "Grado", Math.PI / 180, "deg"), U("rad", "Radián", 1), U("grad", "Gradián", Math.PI / 200), U("vuelta", "Vuelta", Math.Tau)]),
    ];
    private static Unit U(string s, string n, double f, string words = "") => new(s, n, f, 0, [.. words.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);

    public static double Convert(double v, Unit from, Unit to) => (v + from.Offset) * from.Factor / to.Factor - to.Offset;

    /// <summary>«10 km a mi», «72 f en c», «(3+2) kg to lb». null si no es una conversión.</summary>
    public static (double Value, Unit From, double Result, Unit To)? Parse(string text)
    {
        var m = AskRx().Match(text.Trim());
        if (!m.Success || !Calculator.TryEvaluate(m.Groups[1].Value, out var v)) return null;
        // «ms» es milisegundo o m/s: gana la pareja que comparte magnitud
        foreach (var (_, items) in Groups) if (Find(items, m.Groups[2].Value) is { } a && Find(items, m.Groups[3].Value) is { } b) return (v, a, Convert(v, a, b), b);
        return null;
    }
    private static Unit? Find(Unit[] items, string s) => items.FirstOrDefault(u => u.Symbol == s) ?? items.FirstOrDefault(u => u.Symbol.Equals(s, StringComparison.OrdinalIgnoreCase))
        ?? items.FirstOrDefault(u => { var q = TextNormalizer.Fold(s); var n = TextNormalizer.Fold(u.Name).Split('(')[0].Trim(); return u.Words.Contains(q) || q == n || q == n + "s" || q == n + "es"; });

    [GeneratedRegex(@"^(.*?[\d)])\s*([^\d\s()+*^!-][^()+*^!]*?)\s+(?:a|en|to|in)\s+(\S.*?)$", RegexOptions.IgnoreCase)] private static partial Regex AskRx();
}
