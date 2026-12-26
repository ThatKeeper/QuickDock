using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;

namespace QuickDock.Windows;

/// <summary>AES-GCM con una clave aleatoria guardada bajo DPAPI: solo la abre esta cuenta de Windows.</summary>
public sealed class DpapiCipher(string keyPath) : ICipher
{
    private byte[]? _key;
    private byte[] Key => _key ??= Load();

    private byte[] Load()
    {
        if (File.Exists(keyPath)) return ProtectedData.Unprotect(File.ReadAllBytes(keyPath), null, DataProtectionScope.CurrentUser);
        var k = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(keyPath, ProtectedData.Protect(k, null, DataProtectionScope.CurrentUser));
        return k;
    }

    public byte[] Encrypt(byte[] p)
    {
        var o = new byte[28 + p.Length];
        RandomNumberGenerator.Fill(o.AsSpan(0, 12));
        using var a = new AesGcm(Key, 16);
        a.Encrypt(o.AsSpan(0, 12), p, o.AsSpan(28), o.AsSpan(12, 16));
        return o;
    }
    public byte[] Decrypt(byte[] c)
    {
        var o = new byte[c.Length - 28];
        using var a = new AesGcm(Key, 16);
        a.Decrypt(c.AsSpan(0, 12), c.AsSpan(28), c.AsSpan(12, 16), o);
        return o;
    }
}

public static class Autostart
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "QuickDock";
    public static bool Enabled
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue(Name) is not null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Run);
            if (value) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --background"); else k.DeleteValue(Name, false);
        }
    }
}

public static class SystemTheme
{
    /// <summary>La barra de tareas tiene su propio ajuste, aparte del de las apps.</summary>
    public static bool IsTaskbarDark
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue("SystemUsesLightTheme") is not 1; }
    }
    public static bool IsDark
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue("AppsUseLightTheme") is not 1; }
    }
}

public static class Shell
{
    public static void Open(string target, string arguments = "")
    {
        target = Environment.ExpandEnvironmentVariables(target.Trim());
        using var _ = Process.Start(new ProcessStartInfo(target, Environment.ExpandEnvironmentVariables(arguments)) { UseShellExecute = true });
    }
    public static void Reveal(string path) { using var _ = Process.Start("explorer.exe", $"/select,\"{path}\""); }
}

public sealed record InstalledApp(string Name, string Id) { public string ShellPath => "shell:AppsFolder\\" + Id; }

/// <summary>Apps del menú Inicio, clásicas y de la Tienda, tal como las ve el Explorador.</summary>
public sealed class AppIndex
{
    private DateTime _at;
    private int _busy;
    public IReadOnlyList<InstalledApp> Apps { get; private set; } = [];
    public event Action? Updated;

    public void Refresh()
    {
        if (DateTime.Now - _at < TimeSpan.FromMinutes(10) || Interlocked.Exchange(ref _busy, 1) == 1) return;
        var t = new Thread(() =>
        {
            try
            {
                var list = new List<InstalledApp>();
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (var i in shell.NameSpace("shell:AppsFolder").Items()) list.Add(new((string)i.Name, (string)i.Path));
                Apps = list;
                _at = DateTime.Now;
                Updated?.Invoke();
            }
            catch (Exception e) { Trace.WriteLine("Apps: " + e.Message); }
            finally { _busy = 0; }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }
}

public sealed record IndexedFile(string Path, string Folded, bool IsFolder);

/// <summary>Índice en memoria de las carpetas del usuario. Se crea al abrir el lanzador y caduca solo.</summary>
public sealed class FileIndex
{
    private const int Max = 40000;
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".git", "bin", "obj", ".vs", "__pycache__", "$RECYCLE.BIN", "venv", ".venv" };
    private volatile IndexedFile[] _items = [];
    private DateTime _at;
    private int _busy;

    public bool Truncated { get; private set; }
    public void Clear() { _items = []; _at = default; }

    public void Refresh()
    {
        if (DateTime.Now - _at < TimeSpan.FromMinutes(10) || Interlocked.Exchange(ref _busy, 1) == 1) return;
        new Thread(() =>
        {
            try { _items = Build(); _at = DateTime.Now; }
            catch (Exception e) { Trace.WriteLine("Archivos: " + e.Message); }
            finally { _busy = 0; }
        }) { IsBackground = true, Priority = ThreadPriority.Lowest }.Start();
    }

    private IndexedFile[] Build()
    {
        var list = new List<IndexedFile>();
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var queue = new Queue<string>(new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(profile, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase));
        // Por niveles: si se alcanza el tope, quedan fuera las carpetas más profundas. OneDrive bajo demanda no se descarga al listar.
        var opt = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        while (queue.Count > 0 && list.Count < Max)
        {
            var dir = queue.Dequeue();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", opt))
                {
                    var folder = e is DirectoryInfo;
                    if (folder && (Skip.Contains(e.Name) || e.Name.StartsWith('.'))) continue;
                    list.Add(new(e.FullName, TextNormalizer.Fold(e.Name), folder));
                    if (folder) queue.Enqueue(e.FullName);
                    if (list.Count >= Max) break;
                }
            }
            catch (IOException) { }
        }
        Truncated = list.Count >= Max;
        return [.. list];
    }

    public IEnumerable<IndexedFile> Search(string query, int max)
    {
        var words = TextNormalizer.Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [] : _items.Where(f => words.All(w => f.Folded.Contains(w, StringComparison.Ordinal)))
            .OrderBy(f => f.Folded.StartsWith(words[0], StringComparison.Ordinal) ? 0 : 1).ThenBy(f => f.Folded.Length).Take(max);
    }
}

public static class ShellIcons
{
    private static readonly Dictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Gate = new(2);

    public static async Task<BitmapSource?> GetAsync(string path)
    {
        // Los documentos comparten icono por extensión
        var key = path.StartsWith("shell:") || Path.GetExtension(path).ToLowerInvariant() is "" or ".exe" or ".lnk" or ".ico" ? path : Path.GetExtension(path);
        lock (Cache) if (Cache.TryGetValue(key, out var hit)) return hit;
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var bmp = await Task.Run(() => Load(path)).ConfigureAwait(false);
            lock (Cache) { if (Cache.Count > 400) Cache.Clear(); Cache[key] = bmp; }
            return bmp;
        }
        finally { Gate.Release(); }
    }

    private static BitmapSource? Load(string path)
    {
        try
        {
            Native.SHCreateItemFromParsingName(path, 0, new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), out var f);
            if (f.GetImage(40L | (40L << 32), 0x4, out var h) != 0) return null; // solo icono, sin miniatura
            try { var b = Imaging.CreateBitmapSourceFromHBitmap(h, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            finally { Native.DeleteObject(h); }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }
}
