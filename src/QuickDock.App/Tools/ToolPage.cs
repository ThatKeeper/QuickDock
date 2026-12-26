using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using QuickDock.App.Controls;
using QuickDock.Core.Models;

namespace QuickDock.App.Tools;

/// <summary>Base de las herramientas: cabecera con favorito, errores explicados y tareas que no bloquean la ventana.</summary>
public abstract class ToolPage : Page
{
    protected readonly ToolDef Tool;
    protected ToolPage(string id) => Tool = Toolbox.Get(id);

    public static Button Star(string tool)
    {
        var on = Hub.Favorites.Is(FavoriteKinds.Module, tool); Button star = null!;
        star = Ui.Button(on ? "\uE735" : "\uE734", () => { var now = (Window.GetWindow(star) as MainWindow)?.ToggleFavorite(tool) ?? Hub.Favorites.Toggle(FavoriteKinds.Module, tool); star.Content = now ? "\uE735" : "\uE734"; }, "IconButton", "Favorita: aparece arriba en el menú"); return star;
    }
    protected FrameworkElement Head(params UIElement[] actions)
    {
        var star = Star(Tool.Id);
        star.VerticalAlignment = VerticalAlignment.Center; var right = Ui.Row(actions); DockPanel.SetDock(right, Dock.Right); right.VerticalAlignment = VerticalAlignment.Center;
        return new DockPanel { Margin = new(0, 0, 0, 14), LastChildFill = false, Children = { Ui.Text(Tool.Name, "Title"), star.Gap(6, 4), right } }.Dock(Dock.Top);
    }

    /// <summary>Ejecuta algo que puede fallar por los datos o el disco y lo cuenta en lugar de callarlo.</summary>
    protected static bool Try(Action work)
    {
        try { work(); return true; }
        catch (Exception e) when (Expected(e)) { Hub.Toast(e.Message); return false; }
    }
    protected static async Task<bool> TryAsync(Func<Task> work)
    {
        try { await work(); return true; }
        catch (OperationCanceledException) { return false; }
        catch (Exception e) when (Expected(e)) { Hub.Toast(e.Message); return false; }
    }
    public static bool Expected(Exception e) => e is FormatException or IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception or OutOfMemoryException or System.Runtime.InteropServices.ExternalException;

    /// <summary>Espera a que se deje de escribir antes de trabajar.</summary>
    protected static Action Later(int ms, Action work) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); work(); }; return () => { t.Stop(); t.Start(); }; }

    protected static string? PickFile(string filter) { var d = new OpenFileDialog { Filter = filter }; return d.ShowDialog() == true ? d.FileName : null; }
    protected static string[] PickFiles(string filter) { var d = new OpenFileDialog { Filter = filter, Multiselect = true }; return d.ShowDialog() == true ? d.FileNames : []; }
    protected static string? PickFolder(string? from) { var d = new OpenFolderDialog(); if (Directory.Exists(from)) d.InitialDirectory = from; return d.ShowDialog() == true ? d.FolderName : null; }
    protected static string? PickSave(string name, string filter) { foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' '); var d = new SaveFileDialog { FileName = name.Trim(), Filter = filter, AddExtension = true }; return d.ShowDialog() == true ? d.FileName : null; }
    protected static bool SaveText(string name, string filter, string text) => PickSave(name, filter) is { } f && Try(() => { File.WriteAllText(f, text, new System.Text.UTF8Encoding(f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))); Saved(f); });
    protected static void Saved(string f) => Hub.Toast("Guardado: " + Path.GetFileName(f), "Ver en la carpeta", () => QuickDock.Windows.Shell.Reveal(f));

    protected void OnFiles(UIElement zone, Action<string[]> take)
    {
        zone.AllowDrop = true;
        zone.PreviewDragOver += (_, e) => { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = DragDropEffects.Copy; e.Handled = true; };
        zone.PreviewDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is not string[] f) return; e.Handled = true; Dispatcher.BeginInvoke(() => take(f)); }; // fuera del arrastre: Explorador quedaría congelado
    }

    /// <summary>Hueco vacío que invita a soltar archivos.</summary>
    protected FrameworkElement DropZone(string title, string hint, string glyph, Action browse, Action<string[]> take)
    {
        var icon = Ui.Icon(glyph, 34); icon.HorizontalAlignment = HorizontalAlignment.Center; icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var t = Ui.Text(title, "Heading", new(0, 14, 0, 4)); var h = Ui.Text(hint, "Muted"); t.TextAlignment = h.TextAlignment = TextAlignment.Center; h.MaxWidth = 420;
        var b = Ui.Button("Elegir archivos", browse, "Primary"); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new(0, 16, 0, 0);
        var line = new System.Windows.Shapes.Rectangle { StrokeThickness = 1.5, StrokeDashArray = [5, 4], RadiusX = 10, RadiusY = 10 }; line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Line");
        var g = new Grid { Background = System.Windows.Media.Brushes.Transparent, MinHeight = 240, Children = { line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(24), Children = { icon, t, h, b } } } };
        OnFiles(g, take); g.DragEnter += (_, _) => line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent"); g.DragLeave += (_, _) => line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Line"); g.Drop += (_, _) => line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Line");
        return g;
    }
    protected static TextBlock Empty(string s) { var t = Ui.Text(s, "Muted"); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.TextAlignment = TextAlignment.Center; t.MaxWidth = 380; return t; }
    protected static string Bytes(long n) => n < 1024 ? $"{n} B" : n < 1024 * 1024 ? $"{n / 1024.0:0.#} KB" : n < 1L << 30 ? $"{n / 1048576.0:0.##} MB" : $"{n / 1073741824.0:0.##} GB";
    protected static bool Ctrl(KeyEventArgs e, Key k, bool shift = false) => e.Key == k && Keyboard.Modifiers == (shift ? ModifierKeys.Control | ModifierKeys.Shift : ModifierKeys.Control);
}
