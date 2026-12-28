using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.App.Floating;

/// <summary>Qué hacer con cada elemento importado que ya existe. Las elecciones quedan en el plan; aquí no se escribe nada.</summary>
public sealed class ImportWindow : FloatingWindow
{
    private static readonly (ImportAction Action, string Name)[] Options = [(ImportAction.Skip, "Omitir"), (ImportAction.Replace, "Reemplazar"), (ImportAction.Combine, "Combinar"), (ImportAction.KeepBoth, "Conservar ambos")];
    private readonly TaskCompletionSource<bool> _tcs = new();
    protected override PanelPosition Where => PanelPosition.Center;
    protected override bool HideOnBlur => false; // perder el foco no debe tirar lo elegido

    public ImportWindow(ImportPlan plan) : base("Importar", 640, 0)
    {
        var rows = new StackPanel { Margin = new(0, 0, 12, 0) }; var picks = new List<(ImportItem Item, ComboBox Box, List<ImportAction> Actions)>();
        foreach (var c in plan.Conflicts)
        {
            var actions = Options.Where(o => o.Action != ImportAction.Combine || c.CanCombine).ToList();
            var box = Ui.Combo(actions.Select(o => o.Name), 0, i => c.Action = actions[i].Action, 160); box.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(box, $"Qué hacer con {c.Name}"); picks.Add((c, box, actions.Select(o => o.Action).ToList()));
            var kind = c.Kind switch { FavoriteKinds.Snippet => "Snippet", FavoriteKinds.Automation => "Automatización", _ => "Plantilla" };
            var name = Ui.Text(c.Name); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var text = Ui.Stack(name, Ui.Text($"{kind} · " + (c.ByName ? "mismo nombre" : $"mismo disparador que «{c.ExistingName}»"), "Muted")); text.Margin = new(0, 0, 12, 0);
            rows.Children.Add(new DockPanel { Margin = new(0, 0, 0, 10), Children = { box.Dock(Dock.Right), text } });
        }
        ComboBox all = null!;
        all = Ui.Combo(["Elegir…", .. Options.Select(o => o.Name)], 0, i =>
        {
            if (i == 0) return;
            foreach (var (_, box, actions) in picks) box.SelectedIndex = Math.Max(0, actions.IndexOf(Options[i - 1].Action)); // sin esa opción, se omite
        }, 160);
        AutomationProperties.SetName(all, "Qué hacer con todos");
        var n = plan.Conflicts.Count; var title = Ui.Text(n == 1 ? "1 elemento ya existe" : $"{n} elementos ya existen", "Heading"); title.VerticalAlignment = VerticalAlignment.Center;
        var head = new DockPanel { Margin = new(0, 0, 12, 14), Children = { Ui.Row(Ui.Text("Para todos", "Muted"), all).Dock(Dock.Right), title } };
        var help = Ui.Text("Reemplazar pone el del archivo en lugar del tuyo. Combinar conserva el tuyo y le añade lo que falte del archivo. Los que llevan imagen no se pueden combinar.", "Muted", new(0, 8, 0, 0));
        var no = Ui.Button("Cancelar", () => Finish(false)); var buttons = Ui.Row(no, Ui.Button("Importar", () => Finish(true), "Primary")); buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new(0, 18, 0, 0);
        Body = new StackPanel { Margin = new(20), Children = { head, new ScrollViewer { MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = rows }, help, buttons } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !all.IsDropDownOpen && !picks.Any(p => p.Box.IsDropDownOpen)) { e.Handled = true; Finish(false); } };
        Loaded += (_, _) => all.Focus();
        Closed += (_, _) => _tcs.TrySetResult(false);
    }
    private void Finish(bool v) { _tcs.TrySetResult(v); Close(); }
    public override void Dismiss() => Finish(false);
    /// <returns>false si se cancela.</returns>
    public static Task<bool> AskAsync(ImportPlan plan) { var w = new ImportWindow(plan); w.Present(); return w._tcs.Task; }
}
