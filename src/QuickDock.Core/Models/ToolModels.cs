using System.Text.Json.Serialization;
using QuickDock.Core.Tools;

namespace QuickDock.Core.Models;

public sealed class Document
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    /// <summary>Archivo del que salió o en el que se guardó. Vacío si solo vive en QuickDock.</summary>
    public string Path { get; set; } = "";
    public int Caret { get; set; }
    public bool IsOpen { get; set; } = true;
    public DateTime UpdatedAt { get; set; }
}

public sealed class Template : IShareable
{
    public static readonly IReadOnlyList<string> Categories = ["Correos electrónicos", "Respuestas frecuentes", "Trabajo", "Documentación", "Programación", "Formularios", "Personal"];
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Personal";
    public string Tags { get; set; } = "";
    public string Content { get; set; } = "";
    public string Trigger { get; set; } = "";
    string IShareable.Hotkey { get => ""; set { } } // las plantillas solo tienen disparador
    public TriggerOptions Options { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int UseCount { get; set; }
    public DateTime? LastUsed { get; set; }

    /// <summary>El motor de expansión trabaja con snippets. El identificador negativo dice que detrás hay una plantilla.</summary>
    public Snippet AsSnippet() => new() { Id = -Id, Name = Name, Trigger = Trigger, Content = Content, Category = Category, Description = Description, Options = Options, UseCount = UseCount, LastUsed = LastUsed };
}

public sealed class Reminder
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public Priority Priority { get; set; } = Priority.Normal;
    /// <summary>Primera fecha. Las repeticiones se calculan desde ella para no derivar.</summary>
    public DateTime Start { get; set; }
    public DateTime Due { get; set; }
    public Repeat Repeat { get; set; } = Repeat.Never;
    public bool Sound { get; set; } = true;
    public bool Notify { get; set; } = true;
    public DateTime? SnoozedUntil { get; set; }
    public bool Notified { get; set; }
    public DateTime? DoneAt { get; set; }
    [JsonIgnore] public DateTime Effective => SnoozedUntil ?? Due;
    [JsonIgnore] public bool Repeats => Repeat.Kind != RepeatKind.None;
}

public enum FocusKind { Focus, ShortBreak, LongBreak, Free }
public sealed record FocusEntry(FocusKind Kind, DateTime Started, int Seconds, bool Completed);
public sealed record HistoryEntry(long Id, string Tool, string Input, string Output, string Detail, DateTime At, bool Favorite);
