using System.Security.Cryptography;
using System.Text;

namespace QuickDock.Core.Tools;

public enum IdKind { Uuid, Guid, Random, Alphanumeric, Numeric, Token }
public enum IdFormat { Plain, Quoted, JsonArray, Commas }

public sealed record IdOptions
{
    public IdKind Kind { get; init; } = IdKind.Uuid;
    public int Length { get; init; } = 21;
    public int Count { get; init; } = 1;
    public bool Upper { get; init; } = true;
    public bool Lower { get; init; } = true;
    public bool Digits { get; init; } = true;
    public bool Symbols { get; init; }
    public bool NoAmbiguous { get; init; }
    /// <summary>Texto que se intercala cada <see cref="GroupSize"/> caracteres.</summary>
    public string Separator { get; init; } = "";
    public int GroupSize { get; init; } = 4;
    public IdFormat Format { get; init; }
}

/// <summary>Todo sale del generador criptográfico del sistema, sin sesgo de módulo.</summary>
public static class IdGenerator
{
    public const int MaxCount = 10_000, MaxLength = 512;
    private const string Up = "ABCDEFGHIJKLMNOPQRSTUVWXYZ", Low = "abcdefghijklmnopqrstuvwxyz", Num = "0123456789", Sym = "!#$%&*+-=?@^_~", Confusing = "0O1lI5S2Z8B";

    public static string Alphabet(IdOptions o)
    {
        var s = o.Kind switch
        {
            IdKind.Numeric => Num, IdKind.Token => Up + Low + Num + "-_",
            IdKind.Alphanumeric => (o.Upper ? Up : "") + (o.Lower ? Low : "") + (o.Digits ? Num : ""),
            _ => (o.Upper ? Up : "") + (o.Lower ? Low : "") + (o.Digits ? Num : "") + (o.Symbols ? Sym : ""),
        };
        return o.NoAmbiguous ? string.Concat(s.Where(c => !Confusing.Contains(c))) : s;
    }

    public static List<string> Generate(IdOptions o)
    {
        if (o.Count is < 1 or > MaxCount) throw new FormatException($"La cantidad va de 1 a {MaxCount:N0}");
        if (o.Kind is IdKind.Uuid or IdKind.Guid) return [.. Enumerable.Range(0, o.Count).Select(_ => { var g = Guid.NewGuid(); var s = o.Kind == IdKind.Guid ? g.ToString("B").ToUpperInvariant() : g.ToString(); return o.Kind == IdKind.Uuid && !o.Lower && o.Upper ? s.ToUpperInvariant() : s; })];
        if (o.Length is < 1 or > MaxLength) throw new FormatException($"La longitud va de 1 a {MaxLength}");
        var a = Alphabet(o);
        if (a.Length < 2) throw new FormatException("Elige al menos un tipo de carácter");
        return [.. Enumerable.Range(0, o.Count).Select(_ => Group(RandomNumberGenerator.GetString(a, o.Length), o))];
    }
    private static string Group(string s, IdOptions o) => o.Separator.Length == 0 || o.GroupSize < 1 ? s : string.Join(o.Separator, s.Chunk(o.GroupSize).Select(c => new string(c)));

    /// <summary>Bits de azar de cada identificador; indica lo difícil que es adivinarlo o repetirlo.</summary>
    public static double Entropy(IdOptions o) => o.Kind is IdKind.Uuid or IdKind.Guid ? 122 : Alphabet(o).Length is > 1 and var n ? o.Length * Math.Log2(n) : 0;

    public static string Join(IReadOnlyList<string> ids, IdFormat f) => f switch
    {
        IdFormat.Quoted => string.Join("\n", ids.Select(JsonToolkit.Quote)),
        IdFormat.JsonArray => "[\n" + string.Join(",\n", ids.Select(i => "  " + JsonToolkit.Quote(i))) + "\n]",
        IdFormat.Commas => string.Join(", ", ids), _ => string.Join("\n", ids),
    };
    public static string Csv(IReadOnlyList<string> ids) => "n,id\r\n" + string.Concat(ids.Select((x, i) => $"{i + 1},{DataConvert.Esc(x)}\r\n"));
}

/// <summary>Huellas de un texto o archivo que aporta el usuario. No generan identificadores: la misma entrada da siempre lo mismo.</summary>
public static class Hashes
{
    public static readonly IReadOnlyList<string> Names = ["SHA-256", "SHA-512", "MD5"];
    public static string Of(string name, string text) { using var s = new MemoryStream(Encoding.UTF8.GetBytes(text)); return OfAsync(name, s, default).GetAwaiter().GetResult(); }
    public static async Task<string> OfAsync(string name, Stream s, CancellationToken ct) => Convert.ToHexStringLower(name switch
    {
        "SHA-256" => await SHA256.HashDataAsync(s, ct).ConfigureAwait(false), "SHA-512" => await SHA512.HashDataAsync(s, ct).ConfigureAwait(false),
        "MD5" => await MD5.HashDataAsync(s, ct).ConfigureAwait(false), _ => throw new ArgumentException(name),
    });
}
