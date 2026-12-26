using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using QuickDock.Core.Text;

namespace QuickDock.Core.Tools;

public sealed record ConvertOptions(string OutputDir, bool Overwrite = false);

/// <summary>
/// Conversiones que se hacen por completo en el equipo. El original nunca se toca: se escribe en un temporal
/// y solo al terminar pasa a su sitio, así que cancelar o fallar no deja archivos a medias.
/// </summary>
public static class FileConvert
{
    public const string Extract = "carpeta";
    private static readonly string[] Docs = ["txt", "md", "html", "docx", "pdf"], Data = ["json", "yaml", "csv", "xml"], Archives = ["zip", "tar", "tar.gz"];
    public static readonly IReadOnlyList<string> External = ["doc", "odt", "rtf", "xls", "xlsx", "ods", "ppt", "pptx", "rar", "7z", "epub", "mp3", "mp4", "wav", "avi", "mkv", "mov"];
    public static readonly IReadOnlyList<string> ArchiveFormats = Archives;

    public static string FormatOf(string path)
    {
        var n = Path.GetFileName(path).ToLowerInvariant();
        if (n.EndsWith(".tar.gz") || n.EndsWith(".tgz")) return "tar.gz";
        return Path.GetExtension(n).TrimStart('.') switch { "markdown" => "md", "htm" => "html", "yml" => "yaml", "log" => "txt", var e => e };
    }
    public static string Extension(string format) => "." + format;

    /// <summary>A qué se puede convertir. Vacío = QuickDock no sabe hacerlo; el motivo está en <see cref="Why"/>.</summary>
    public static IReadOnlyList<string> Targets(string path)
    {
        var f = FormatOf(path);
        if (f == "pdf") return ["txt"];
        if (Docs.Contains(f)) return [.. Docs.Where(x => x != f)];
        if (Data.Contains(f)) return [.. Data.Where(x => x != f)];
        if (Archives.Contains(f)) return [Extract, .. Archives.Where(x => x != f)];
        return f == "gz" ? [Extract] : [];
    }
    public static string Why(string path) => FormatOf(path) switch
    {
        "png" or "jpg" or "jpeg" or "webp" or "bmp" or "gif" or "tif" or "tiff" or "ico" => "Las imágenes se convierten en la herramienta Imágenes",
        "doc" or "odt" or "rtf" or "epub" => "Necesita LibreOffice o Word. QuickDock no los incluye ni los usa", "xls" or "xlsx" or "ods" or "ppt" or "pptx" => "Necesita Office o LibreOffice. QuickDock no los incluye ni los usa",
        "rar" or "7z" => "Necesita 7-Zip o WinRAR. QuickDock no los incluye ni los usa", "mp3" or "mp4" or "wav" or "avi" or "mkv" or "mov" => "Necesita FFmpeg. QuickDock no lo incluye ni lo usa", _ => "Formato no compatible. Puedes comprimirlo en ZIP o TAR",
    };

    /// <returns>Archivo o carpeta creados.</returns>
    public static async Task<string> ConvertAsync(string source, string to, ConvertOptions o, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!Targets(source).Contains(to)) throw new FormatException(Why(source));
        var name = Path.GetFileName(source); var from = FormatOf(source); var stem = name[..^(from == "tar.gz" && name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? 7 : Path.GetExtension(name).Length)];
        Directory.CreateDirectory(o.OutputDir);
        if (to == Extract)
        {
            if (from == "gz") return await Commit(Path.Combine(o.OutputDir, stem.Length > 0 ? stem : "archivo"), [source], o, async t => { await using var z = new GZipStream(File.OpenRead(source), CompressionMode.Decompress); await using var w = File.Create(t); await Copy(z, w, Room(o.OutputDir), ct); });
            var dir = Free(Path.Combine(o.OutputDir, stem), false, []); var tmp = dir + ".qdtmp" + Guid.NewGuid().ToString("N")[..6];
            try { await Task.Run(() => ExtractAll(source, from, tmp, progress, ct), ct); Directory.Move(tmp, dir); return dir; }
            catch { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); throw; }
        }
        return await Commit(Path.Combine(o.OutputDir, stem + Extension(to)), [source], o, t => Task.Run(async () =>
        {
            if (Archives.Contains(to)) { await Repack(source, from, t, to, progress, ct); return; }
            if (Data.Contains(to)) { await File.WriteAllTextAsync(t, DataConvert.Run(ReadText(source), from, to), new UTF8Encoding(to == "csv"), ct); return; } // con BOM, Excel respeta las tildes
            var dir = Path.GetDirectoryName(Path.GetFullPath(source));
            if (from == "pdf") { await File.WriteAllTextAsync(t, PdfFile.ToText(source, ct), ct); return; }
            var md = from switch { "md" => ReadText(source), "txt" => PlainToMd(ReadText(source)), "html" => HtmlReader.ToMarkdown(ReadText(source)), _ => Docx() };
            string Docx() { using var s = File.OpenRead(source); return DocxFile.ToMarkdown(s); }
            switch (to)
            {
                case "txt": await File.WriteAllTextAsync(t, MdModel.ToText(MdModel.Parse(md)), ct); break; case "md": await File.WriteAllTextAsync(t, md, ct); break;
                case "html": await File.WriteAllTextAsync(t, Markdown.ToPage(md, stem), ct); break;
                case "docx": using (var w = File.Create(t)) DocxFile.Write(w, MdModel.Parse(md), dir); break;
                case "pdf": using (var w = File.Create(t)) PdfFile.Write(w, MdModel.Parse(md), stem, dir, ct); break;
            }
        }, ct));
    }
    private static string PlainToMd(string s) => MdModel.Escape(s.ReplaceLineEndings("\n")).Replace("\n", "  \n");

    /// <summary>Reúne archivos y carpetas en uno comprimido.</summary>
    public static Task<string> PackAsync(IReadOnlyList<string> sources, string to, string name, ConvertOptions o, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(o.OutputDir);
        return Commit(Path.Combine(o.OutputDir, name + Extension(to)), sources, o, t => Task.Run(async () =>
        {
            var items = new List<(string Path, string Name)>(); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in sources)
            {
                var root = Path.GetFileName(s.TrimEnd('\\', '/')); var b = root; for (var i = 2; !used.Add(root); i++) root = $"{Path.GetFileNameWithoutExtension(b)} ({i}){Path.GetExtension(b)}";
                if (Directory.Exists(s)) items.AddRange(Directory.EnumerateFiles(s, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Select(f => (f, root + "/" + Path.GetRelativePath(s, f).Replace('\\', '/')))); else items.Add((s, root));
            }
            items.RemoveAll(i => Path.GetFullPath(i.Path).Equals(Path.GetFullPath(t), StringComparison.OrdinalIgnoreCase));
            using var pack = new Packer(t, to); double total = Math.Max(1, items.Sum(i => new FileInfo(i.Path).Length)), done = 0;
            foreach (var (p, n) in items) { ct.ThrowIfCancellationRequested(); using var s = File.OpenRead(p); await pack.Add(n, s, File.GetLastWriteTime(p), ct); done += s.Length; progress?.Report(done / total); }
        }, ct));
    }

    private sealed class Packer : IDisposable
    {
        private readonly ZipArchive? _zip; private readonly TarWriter? _tar; private readonly Stream _out;
        public Packer(string path, string format) { _out = File.Create(path); if (format == "zip") _zip = new(_out, ZipArchiveMode.Create); else { if (format == "tar.gz") _out = new GZipStream(_out, CompressionLevel.Optimal); _tar = new(_out, TarEntryFormat.Pax); } }
        public async Task Add(string name, Stream data, DateTime at, CancellationToken ct)
        {
            if (_zip is not null) { var e = _zip.CreateEntry(name, CompressionLevel.Optimal); if (at.Year is >= 1980 and < 2107) e.LastWriteTime = at; await using var w = e.Open(); await data.CopyToAsync(w, ct); }
            else await _tar!.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data, ModificationTime = at }, ct);
        }
        public void Dispose() { _zip?.Dispose(); _tar?.Dispose(); _out.Dispose(); }
    }

    private static IEnumerable<(string Name, DateTime At, Func<Stream> Open)> Entries(string path, string format, IProgress<double>? progress)
    {
        if (format == "zip")
        {
            using var z = Zip(path); var i = 0;
            foreach (var e in z.Entries) { if (!e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')) yield return (e.FullName, e.LastWriteTime.DateTime, e.Open); progress?.Report(++i / (double)z.Entries.Count); }
            yield break;
        }
        using var f = File.OpenRead(path); using Stream s = format == "tar.gz" ? new GZipStream(f, CompressionMode.Decompress) : f; using var t = new TarReader(s);
        while (t.GetNextEntry(true) is { } e) { if (e.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile) yield return (e.Name, e.ModificationTime.LocalDateTime, () => e.DataStream ?? Stream.Null); progress?.Report(Math.Min(1, f.Position / (double)Math.Max(1, f.Length))); }
    }
    /// <summary>Qué hay dentro de un comprimido, sin extraerlo.</summary>
    public static List<string> Contents(string path, int max = 500) { try { return [.. Entries(path, FormatOf(path), null).Take(max).Select(e => e.Name)]; } catch (InvalidDataException) { throw new FormatException("El archivo comprimido está dañado"); } }
    private static ZipArchive Zip(string path) { try { return ZipFile.OpenRead(path); } catch (InvalidDataException) { throw new FormatException("El archivo comprimido está dañado"); } }

    private static async Task ExtractAll(string path, string format, string dir, IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dir); var root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar; var room = Room(dir);
        try
        {
            foreach (var (name, at, open) in Entries(path, format, progress))
            {
                ct.ThrowIfCancellationRequested();
                // Un comprimido malicioso puede traer «..\..\inicio.exe» para escribir fuera de la carpeta
                var to = Path.GetFullPath(Path.Combine(dir, string.Join('\\', name.Split('/', '\\').Select(Safe))));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase) || name.Split('/', '\\').Contains("..")) throw new FormatException($"El comprimido intenta escribir fuera de su carpeta ({name}). No se ha extraído nada.");
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                await using (var s = open()) await using (var w = File.Create(to)) room -= await Copy(s, w, room, ct);
                if (at.Year > 1980) File.SetLastWriteTime(to, at);
            }
        }
        catch (InvalidDataException) { throw new FormatException("El archivo comprimido está dañado o usa un cifrado que QuickDock no admite"); }
        static string Safe(string s) => string.Concat(s.Select(c => c < 32 || c is '<' or '>' or ':' or '"' or '|' or '?' or '*' ? '_' : c));
    }
    private static async Task Repack(string path, string from, string output, string to, IProgress<double>? progress, CancellationToken ct)
    {
        using var p = new Packer(output, to); var room = Room(Path.GetDirectoryName(output)!);
        try { foreach (var (name, at, open) in Entries(path, from, progress)) { ct.ThrowIfCancellationRequested(); await using var s = open(); if (s.CanSeek) await p.Add(name, s, at, ct); else { var tmp = Path.GetTempFileName(); try { await using var w = File.Open(tmp, FileMode.Create); room -= await Copy(s, w, room, ct); w.Position = 0; await p.Add(name, w, at, ct); } finally { File.Delete(tmp); } } } }
        catch (InvalidDataException) { throw new FormatException("El archivo comprimido está dañado"); }
    }
    /// <summary>Espacio que se puede llenar dejando 500 MB libres: frena las bombas de descompresión.</summary>
    private static long Room(string dir) { try { return Math.Max(0, new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace - 500_000_000); } catch (ArgumentException) { return 50_000_000_000; } }
    private static async Task<long> Copy(Stream s, Stream w, long room, CancellationToken ct)
    {
        var b = new byte[128 * 1024]; long n = 0; int r;
        while ((r = await s.ReadAsync(b, ct)) > 0) { if ((n += r) > room) throw new IOException("No hay espacio suficiente en el disco para descomprimirlo"); await w.WriteAsync(b.AsMemory(0, r), ct); }
        return n;
    }

    private static async Task<string> Commit(string path, IReadOnlyList<string> sources, ConvertOptions o, Func<string, Task> write)
    {
        var tmp = path + ".qdtmp" + Guid.NewGuid().ToString("N")[..6];
        try { await write(tmp); var to = Free(path, o.Overwrite, sources); File.Move(tmp, to, o.Overwrite); return to; }
        catch { try { File.Delete(tmp); } catch (IOException) { } throw; }
    }
    /// <summary>«informe (2).pdf» si ya existe. Aunque se pida sobrescribir, un original nunca se pisa.</summary>
    public static string Free(string path, bool overwrite, IReadOnlyList<string> sources)
    {
        bool Source(string p) => sources.Any(s => Path.GetFullPath(s).Equals(Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase));
        if (!Source(path) && (overwrite && !Directory.Exists(path) || !File.Exists(path) && !Directory.Exists(path))) return path;
        var dir = Path.GetDirectoryName(path)!; var name = Path.GetFileName(path); var dot = name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? name.Length - 7 : name.LastIndexOf('.') is > 0 and var i ? i : name.Length;
        for (var n = 2; ; n++) if (Path.Combine(dir, $"{name[..dot]} ({n}){name[dot..]}") is var p && !File.Exists(p) && !Directory.Exists(p)) return p;
    }

    /// <summary>UTF-8 o UTF-16 con BOM; sin él, UTF-8 si es válido y Windows-1252 si no.</summary>
    public static string ReadText(string path)
    {
        var info = new FileInfo(path); if (info.Length > 200_000_000) throw new FormatException("El archivo pasa de 200 MB");
        var b = File.ReadAllBytes(path);
        if (b.Length > 2 && (b[0], b[1]) is (0xFF, 0xFE) or (0xFE, 0xFF) || b.Length > 3 && (b[0], b[1], b[2]) == (0xEF, 0xBB, 0xBF)) { using var r = new StreamReader(new MemoryStream(b), true); return r.ReadToEnd(); }
        try { return new UTF8Encoding(false, true).GetString(b); }
        catch (DecoderFallbackException) { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(1252).GetString(b); }
    }
}
