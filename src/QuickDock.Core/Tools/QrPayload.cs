using System.Globalization;
using System.Text;

namespace QuickDock.Core.Tools;

/// <summary>Construye el texto que entienden los móviles para cada tipo de código.</summary>
public static class QrPayload
{
    public static readonly IReadOnlyList<(string Id, string Name, string Glyph, (string Id, string Label, string Hint)[] Fields)> Types =
    [
        ("text", "Texto", "\uE8D2", [("text", "Texto", "Lo que quieras guardar en el código")]),
        ("url", "Enlace", "\uE71B", [("url", "Dirección", "https://ejemplo.com")]),
        ("wifi", "Wi-Fi", "\uE701", [("ssid", "Nombre de la red", ""), ("password", "Contraseña", "Vacía si la red es abierta"), ("security", "Seguridad", "WPA|WEP|Abierta"), ("hidden", "Red oculta", "No|Sí")]),
        ("email", "Correo", "\uE715", [("to", "Para", "nombre@ejemplo.com"), ("subject", "Asunto", ""), ("body", "Mensaje", "")]),
        ("phone", "Teléfono", "\uE717", [("phone", "Número", "+1 809 555 0100")]),
        ("sms", "SMS", "\uE8BD", [("phone", "Número", "+1 809 555 0100"), ("message", "Mensaje", "")]),
        ("vcard", "Contacto", "\uE77B", [("name", "Nombre", ""), ("last", "Apellidos", ""), ("org", "Empresa", ""), ("title", "Cargo", ""), ("phone", "Teléfono", ""), ("email", "Correo", ""), ("url", "Web", ""), ("address", "Dirección", "")]),
        ("geo", "Ubicación", "\uE707", [("lat", "Latitud", "18.4861"), ("lon", "Longitud", "-69.9312"), ("label", "Nombre del sitio", "")]),
        ("event", "Evento", "\uE787", [("title", "Título", ""), ("start", "Empieza", "aaaa-mm-dd hh:mm"), ("end", "Termina", "aaaa-mm-dd hh:mm"), ("place", "Lugar", ""), ("notes", "Notas", "")]),
    ];

    /// <exception cref="FormatException">Falta un dato o no es válido.</exception>
    public static string Build(string type, IReadOnlyDictionary<string, string> v)
    {
        string G(string k) => v.GetValueOrDefault(k, "").Trim();
        string Need(string k, string what) => G(k) is { Length: > 0 } s ? s : throw new FormatException("Falta " + what);
        string Phone() { var s = string.Concat(Need("phone", "el número").Where(c => char.IsAsciiDigit(c) || c is '+' or '*' or '#')); return s.Length > 2 ? s : throw new FormatException("El número no es válido"); }
        switch (type)
        {
            case "text": return v.GetValueOrDefault("text", "") is { Length: > 0 } t ? t : throw new FormatException("Falta el texto");
            case "url": var u = Need("url", "la dirección"); if (!u.Contains("://") && !u.StartsWith("mailto:")) u = "https://" + u; return Uri.TryCreate(u, UriKind.Absolute, out var ok) && ok.Host.Length > 0 ? u : throw new FormatException("La dirección no es válida");
            case "wifi":
                static string W(string s) => string.Concat(s.Select(c => c is '\\' or ';' or ',' or ':' or '"' ? "\\" + c : c.ToString()));
                var open = G("security") == "Abierta" || v.GetValueOrDefault("password", "").Length == 0;
                return $"WIFI:T:{(open ? "nopass" : G("security") == "WEP" ? "WEP" : "WPA")};S:{W(Need("ssid", "el nombre de la red"))};{(open ? "" : $"P:{W(v["password"])};")}{(G("hidden") == "Sí" ? "H:true;" : "")};";
            case "email":
                var q = new[] { ("subject", G("subject")), ("body", G("body")) }.Where(x => x.Item2.Length > 0).Select(x => $"{x.Item1}={Uri.EscapeDataString(x.Item2)}").ToList();
                return "mailto:" + (Need("to", "el destinatario") is var to && to.Contains('@') ? to : throw new FormatException("El correo no es válido")) + (q.Count > 0 ? "?" + string.Join('&', q) : "");
            case "phone": return "tel:" + Phone();
            case "sms": return $"SMSTO:{Phone()}:{G("message")}";
            case "vcard":
                if (G("name").Length + G("last").Length == 0) throw new FormatException("Falta el nombre");
                var b = new StringBuilder("BEGIN:VCARD\r\nVERSION:3.0\r\n").Append($"N:{E(G("last"))};{E(G("name"))};;;\r\nFN:{E((G("name") + " " + G("last")).Trim())}\r\n");
                foreach (var (k, p) in new[] { ("org", "ORG"), ("title", "TITLE"), ("phone", "TEL;TYPE=CELL"), ("email", "EMAIL"), ("url", "URL") }) if (G(k).Length > 0) b.Append($"{p}:{E(G(k))}\r\n");
                if (G("address").Length > 0) b.Append($"ADR:;;{E(G("address"))};;;;\r\n");
                return b.Append("END:VCARD").ToString();
            case "geo":
                double N(string k, double max, string what) => double.TryParse(Need(k, what).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && Math.Abs(d) <= max ? d : throw new FormatException($"Revisa {what}");
                var at = $"{N("lat", 90, "la latitud").ToString(CultureInfo.InvariantCulture)},{N("lon", 180, "la longitud").ToString(CultureInfo.InvariantCulture)}";
                return "geo:" + at + (G("label").Length > 0 ? $"?q={at}({Uri.EscapeDataString(G("label"))})" : "");
            case "event":
                DateTime D(string k, string what) => DateTime.TryParse(Need(k, what), CultureInfo.CurrentCulture, out var d) ? d : throw new FormatException($"Revisa {what}");
                var (s0, s1) = (D("start", "cuándo empieza"), D("end", "cuándo termina")); if (s1 < s0) throw new FormatException("El evento termina antes de empezar");
                var e = new StringBuilder($"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nSUMMARY:{E(Need("title", "el título"))}\r\nDTSTART:{s0:yyyyMMdd'T'HHmmss}\r\nDTEND:{s1:yyyyMMdd'T'HHmmss}\r\n");
                if (G("place").Length > 0) e.Append($"LOCATION:{E(G("place"))}\r\n"); if (G("notes").Length > 0) e.Append($"DESCRIPTION:{E(G("notes"))}\r\n");
                return e.Append("END:VEVENT\r\nEND:VCALENDAR").ToString();
            default: throw new ArgumentException(type);
        }
        static string E(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").ReplaceLineEndings("\\n");
    }

    /// <summary>Qué contiene un código leído, para mostrarlo antes de ofrecer nada.</summary>
    public static string Describe(string s) => s switch
    {
        _ when s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) => "Enlace", _ when s.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase) => "Red Wi-Fi",
        _ when s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("MATMSG:") => "Correo", _ when s.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) => "Teléfono", _ when s.StartsWith("sms", StringComparison.OrdinalIgnoreCase) => "SMS",
        _ when s.StartsWith("BEGIN:VCARD") || s.StartsWith("MECARD:") => "Contacto", _ when s.StartsWith("geo:", StringComparison.OrdinalIgnoreCase) => "Ubicación", _ when s.Contains("BEGIN:VEVENT") => "Evento", _ => "Texto",
    };
}
