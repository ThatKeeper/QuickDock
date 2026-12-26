namespace QuickDock.Core.Models;

public enum ThemeMode { System, Dark, Light }
public enum AnimationLevel { Full, Reduced, None }
public enum PanelPosition { Caret, Mouse, Center, Last }
public enum SensitivePolicy { Skip, Encrypt, Allow }
public enum WindowCorner { Round, Small, Square }

public sealed class SearchEngine
{
    public string Keyword { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}

public sealed class QuickLink
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
}

public sealed class AppSettings
{
    // Módulos
    public bool ClipboardEnabled { get; set; } = true;
    public bool ExpansionEnabled { get; set; } = true;
    public bool StatsEnabled { get; set; } = true;
    public bool FileSearchEnabled { get; set; } = true;
    public bool DeveloperMode { get; set; }

    // Portapapeles
    public int MaxClips { get; set; } = 1000;
    public int MaxDays { get; set; } = 60;
    public int MaxImageMb { get; set; } = 15;
    public bool CaptureImages { get; set; } = true;
    public bool CaptureRich { get; set; } = true;
    public bool CaptureFiles { get; set; } = true;
    public bool GroupSimilar { get; set; } = true;
    public bool ContextSuggestions { get; set; } = true;
    public bool RestoreClipboard { get; set; } = true;
    public string JoinSeparator { get; set; } = "\\n";
    public SensitivePolicy Sensitive { get; set; } = SensitivePolicy.Skip;
    public int SensitiveMinutes { get; set; } = 10;
    public List<string> ExcludedApps { get; set; } =
        ["KeePass", "KeePassXC", "1Password", "Bitwarden", "LastPass", "Dashlane", "NordPass", "Enpass", "ProtonPass", "RoboForm"];
    public List<string> ExcludedTitles { get; set; } = ["contraseña", "password", "InPrivate", "Incógnito", "Incognito"];

    // Expansión
    public bool BackspaceUndo { get; set; } = true;
    public int TypeLimit { get; set; } = 60;
    public List<string> ExpansionExcludedApps { get; set; } = ["KeePass", "KeePassXC", "1Password", "Bitwarden"];
    public Dictionary<string, string> Profile { get; set; } = [];

    // Atajos: acción -> combinación
    public Dictionary<string, string> Hotkeys { get; set; } = DefaultHotkeys();

    // Lanzador
    public List<SearchEngine> SearchEngines { get; set; } =
    [
        new() { Keyword = "google", Name = "Google", Url = "https://www.google.com/search?q={q}" },
        new() { Keyword = "ddg", Name = "DuckDuckGo", Url = "https://duckduckgo.com/?q={q}" },
        new() { Keyword = "yt", Name = "YouTube", Url = "https://www.youtube.com/results?search_query={q}" },
        new() { Keyword = "wiki", Name = "Wikipedia", Url = "https://es.wikipedia.org/w/index.php?search={q}" },
        new() { Keyword = "maps", Name = "Google Maps", Url = "https://www.google.com/maps/search/{q}" },
    ];
    public List<QuickLink> QuickLinks { get; set; } =
    [
        new() { Name = "github", Target = "https://github.com" },
        new() { Name = "gmail", Target = "https://mail.google.com" },
        new() { Name = "descargas", Target = "%USERPROFILE%\\Downloads" },
    ];

    // Apariencia
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    /// <summary>Morado del logo.</summary>
    public const string BrandAccent = "#A67CFF";
    public string Accent { get; set; } = BrandAccent;
    /// <summary>0 en los ajustes de la 1.0.0, cuyo acento inicial era naranja.</summary>
    public int LookVersion { get; set; }
    public bool Transparency { get; set; } = true;
    public int Opacity { get; set; } = 82;
    public int Radius { get; set; } = 8;
    public WindowCorner Corner { get; set; } = WindowCorner.Round;
    public double Scale { get; set; } = 1.0;
    public AnimationLevel Animations { get; set; } = AnimationLevel.Full;
    public PanelPosition Position { get; set; } = PanelPosition.Caret;
    public double LastX { get; set; } = double.NaN;
    public double LastY { get; set; } = double.NaN;
    public bool CloseOnFocusLoss { get; set; } = true;

    // Sistema
    public bool CloseToTray { get; set; } = true;
    public bool StartMinimized { get; set; } = true;
    public bool FirstRunDone { get; set; }
    public bool DevSnippetsSeeded { get; set; }

    // Estadísticas
    public int TypingCpm { get; set; } = 200;
    public double SecondsPerPaste { get; set; } = 2;

    /// <summary>Pone al día ajustes de versiones anteriores. Solo cambia el acento si era el inicial.</summary>
    public AppSettings Upgrade()
    {
        if (LookVersion < 1 && Accent.Equals("#FF8552", StringComparison.OrdinalIgnoreCase)) Accent = BrandAccent;
        LookVersion = 1;
        return this;
    }

    public static Dictionary<string, string> DefaultHotkeys() => new()
    {
        ["clipboard"] = "Ctrl+Shift+V",
        ["launcher"] = "Alt+Space",
        ["launcherAlt"] = "Ctrl+Alt+Space",
        ["insert"] = "Ctrl+Alt+I",
        ["tools"] = "Ctrl+Alt+T",
        ["newSnippet"] = "Ctrl+Alt+N",
        ["pasteQueue"] = "Ctrl+Alt+V",
        ["undo"] = "Ctrl+Alt+Z",
    };
}
