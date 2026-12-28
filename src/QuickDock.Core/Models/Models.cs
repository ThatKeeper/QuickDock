using System.Text.Json.Serialization;

namespace QuickDock.Core.Models;

public enum ClipKind { Text, Code, Url, Email, Number, Color, Image, Files }

/// <summary>Elemento del historial. En listados, <see cref="Text"/> llega recortado a la vista previa.</summary>
public sealed class Clip
{
    public long Id { get; set; }
    public ClipKind Kind { get; set; }
    public string Text { get; set; } = "";
    public int Length { get; set; }
    public string SourceApp { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int CopyCount { get; set; } = 1;
    public bool Pinned { get; set; }
    public bool Favorite { get; set; }
    public long? FolderId { get; set; }
    public bool Sensitive { get; set; }
    public bool HasRich { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int SimilarCount { get; set; } = 1;
    public string SimilarKey { get; set; } = "";
    public List<string> Tags { get; set; } = [];
}

/// <summary>Contenido leído del portapapeles, antes de clasificarse y guardarse.</summary>
public sealed class ClipCapture
{
    public string? Text { get; set; }
    public string? Html { get; set; }
    public byte[]? Rtf { get; set; }
    public byte[]? ImagePng { get; set; }
    public byte[]? ThumbnailPng { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public List<string>? Files { get; set; }
    public string SourceApp { get; set; } = "";
    public string SourceTitle { get; set; } = "";
}

public sealed record Folder(long Id, string Name, string Color);
public sealed record ClipSequence(long Id, string Name, DateTime CreatedAt, int Count);

[Flags]
public enum Activation { None = 0, Immediate = 1, Space = 2, Enter = 4, Tab = 8 }

public enum InsertMethod { Auto, Type, Paste }

/// <summary>Reglas de disparo compartidas por snippets y automatizaciones.</summary>
public class TriggerOptions
{
    public Activation Activation { get; set; } = Activation.Immediate;
    public bool CaseSensitive { get; set; }
    public bool WholeWord { get; set; } = true;
    public bool KeepDelimiter { get; set; }
    public int DelayMs { get; set; }
    public InsertMethod Method { get; set; } = InsertMethod.Auto;
    public List<string> OnlyApps { get; set; } = [];
    public List<string> ExceptApps { get; set; } = [];
}

/// <summary>Lo que se exporta e importa: snippets, automatizaciones y plantillas.</summary>
public interface IShareable
{
    long Id { get; set; }
    string Name { get; set; }
    string Description { get; set; }
    string Trigger { get; set; }
    string Hotkey { get; set; }
    TriggerOptions Options { get; set; }
}

public sealed class Snippet : IShareable
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Trigger { get; set; } = "";
    public string Content { get; set; } = "";
    public string Category { get; set; } = "General";
    public string Description { get; set; } = "";
    public string Hotkey { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>Si es cierto, las llaves se insertan tal cual. Útil para código.</summary>
    public bool Literal { get; set; }
    public TriggerOptions Options { get; set; } = new();
    public byte[]? Image { get; set; }
    public int UseCount { get; set; }
    public DateTime? LastUsed { get; set; }
}

public sealed class AutomationStep
{
    public string Type { get; set; } = "";
    public Dictionary<string, string> Params { get; set; } = [];
    public string Get(string key) => Params.TryGetValue(key, out var v) ? v : "";
}

public sealed class Automation : IShareable
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Trigger { get; set; } = "";
    public string Hotkey { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public TriggerOptions Options { get; set; } = new();
    public List<AutomationStep> Steps { get; set; } = [];
    public int RunCount { get; set; }
    public DateTime? LastRun { get; set; }
}

public sealed record AutomationLogEntry(long Id, string Name, DateTime At, bool Ok, string Message, int DurationMs);

public static class FavoriteKinds
{
    public const string Clip = "clip", Snippet = "snippet", Automation = "automation", Tool = "tool", Command = "command", Module = "module", Action = "action", Template = "template";
}
