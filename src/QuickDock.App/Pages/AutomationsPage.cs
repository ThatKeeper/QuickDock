using System.Windows;

using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Automations;
using QuickDock.Core.Models;
using Automation = QuickDock.Core.Models.Automation;
using QuickDock.Core.Text;

namespace QuickDock.App.Pages;

public sealed class AutomationsPage : EditorPage<Automation>
{
    private Func<bool> _save = () => false;
    public AutomationsPage()
    {
        Build("Automatizaciones", "Automatizaciones", 250, Ui.Button("Registro", ShowLog), Ui.Button("Nueva automatización", () => _ = New(), "Primary"));
        List.ItemTemplate = Tpl("""<StackPanel><TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Steps.Count, StringFormat='{}{0} acciones'}" Style="{DynamicResource MutedText}"/><StackPanel.Style><Style TargetType="StackPanel"><Style.Triggers><DataTrigger Binding="{Binding Enabled}" Value="False"><Setter Property="Opacity" Value="0.45"/></DataTrigger></Style.Triggers></Style></StackPanel.Style></StackPanel>""");
    }
    protected override IEnumerable<Automation> Load(string s) => Hub.Automations.All().Where(a => s.Trim() == "" || TextNormalizer.Fold(a.Name + " " + a.Trigger + " " + a.Description).Contains(TextNormalizer.Fold(s)));
    protected override bool Same(Automation a, Automation b) => a.Id == b.Id;
    protected override bool Save() => _save();
    public override void Enter(string? sub) { if (Dirty) return; if (Current is not null) Current = Hub.Automations.All().FirstOrDefault(a => a.Id == Current.Id); if (Current is not null) Open(Current); Reload(); }
    private async Task New() { if (await LeaveAsync()) { List.SelectedItem = null; Open(new Automation()); Motion.Cascade(Editor, y: 26); } }

    private void ShowLog()
    {
        var log = Hub.Automations.RecentLog();
        var s = new StackPanel();
        s.Children.Add(Ui.Text("Registro de actividad", "Heading", new(0, 0, 0, 10)));
        if (log.Count == 0) s.Children.Add(Ui.Text("Todavía no se ha ejecutado ninguna.", "Muted"));
        foreach (var l in log)
        {
            var i = Ui.Icon(l.Ok ? "\uE73E" : "\uE783", 13); i.Margin = new(0, 0, 10, 0); i.SetResourceReference(TextBlock.ForegroundProperty, l.Ok ? "Good" : "Danger");
            s.Children.Add(new DockPanel { Margin = new(0, 0, 0, 10), Children = { i, Ui.Stack(Ui.Text(l.Name), Ui.Text($"{l.At:d MMM, HH:mm:ss} · {(l.Ok ? "Correcta" : "Falló")} · {l.Message} · {l.DurationMs} ms", "Muted")) } });
        }
        if (log.Count > 0) { var c = Ui.Button("Borrar registro", () => { Hub.Automations.ClearLog(); ShowLog(); }); c.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(c); }
        if (Dirty) { Hub.Toast("Guarda los cambios antes de ver el registro"); return; }
        Current = null; List.SelectedItem = null;
        Editor.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = s };
    }

    protected override void Edit(Automation a)
    {
        var name = new TextBox { Text = a.Name, Tag = "Nota de reunión" }; var desc = new TextBox { Text = a.Description, Tag = "Opcional" };
        var enabled = new CheckBox { Content = "Activada", IsChecked = a.Enabled };
        var trig = new TriggerEditor(o => o is Automation x && x.Id == a.Id && a.Id != 0); trig.Load(a.Trigger, a.Hotkey, a.Options);
        var steps = a.Steps.Select(s => new AutomationStep { Type = s.Type, Params = new(s.Params) }).ToList();
        var panel = new StackPanel();
        void Touch() => Dirty = true;
        name.TextChanged += (_, _) => Touch(); desc.TextChanged += (_, _) => Touch(); enabled.Checked += (_, _) => Touch(); enabled.Unchecked += (_, _) => Touch(); trig.Changed += Touch;

        void Draw(int focus = -1, int from = -1)
        {
            panel.Children.Clear();
            for (var i = 0; i < steps.Count; i++)
            {
                var n = i; var st = steps[i]; var act = AutomationActions.Find(st.Type);
                var body = new StackPanel { Margin = new(34, 0, 0, 0) };
                foreach (var p in act?.Params ?? []) body.Children.Add(Param(st, p, Touch));
                var num = Ui.Text((i + 1).ToString(), "Muted", new(0, 1, 0, 0)); num.Width = 16;
                var ic = Ui.Icon(act?.Glyph ?? "\uE783"); ic.Margin = new(0, 0, 10, 0); ic.Width = 18; ic.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                var up = Ui.Button("\uE70E", () => { (steps[n - 1], steps[n]) = (steps[n], steps[n - 1]); Touch(); Draw(n - 1, n); }, "IconButton", $"Subir la acción {i + 1}"); up.IsEnabled = i > 0;
                var down = Ui.Button("\uE70D", () => { (steps[n + 1], steps[n]) = (steps[n], steps[n + 1]); Touch(); Draw(n + 1, n); }, "IconButton", $"Bajar la acción {i + 1}"); down.IsEnabled = i < steps.Count - 1;
                var del = Ui.Button("\uE711", () => { steps.RemoveAt(n); Touch(); Draw(); }, "IconButton", $"Quitar la acción {i + 1}");
                var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { up, down, del } }; DockPanel.SetDock(tools, Dock.Right);
                var head = new DockPanel { Children = { tools, num, ic, Ui.Text(act?.Name ?? $"Acción desconocida ({st.Type})", "Heading") } };
                foreach (FrameworkElement f in head.Children) f.VerticalAlignment = VerticalAlignment.Center;
                panel.Children.Add(new Border { Child = Ui.Stack(head, body), Padding = new(12, 6, 6, body.Children.Count > 0 ? 12 : 6), Margin = new(0, 0, 0, 6) }.Res(Border.BackgroundProperty, "Surface").Res(Border.CornerRadiusProperty, "Radius"));
                if (n == focus) (up.IsEnabled ? up : down).Loaded += (s, _) => ((Button)s).Focus();
            }
            var add = Ui.Button("Añadir acción", () => { });
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += (_, _) =>
            {
                var m = new ContextMenu { PlacementTarget = add, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach (var x in AutomationActions.All) m.Items.Add(Ui.Item(x.Name, () => { steps.Add(new() { Type = x.Type, Params = x.Params.ToDictionary(p => p.Key, p => p.Default) }); Touch(); Draw(); Motion.In((FrameworkElement)panel.Children[steps.Count - 1], y: 30, scale: 0.94, ease: Motion.Lively, ms: 620); }));
                m.IsOpen = true;
            };
            panel.Children.Add(add);
            if (from < 0) return;
            // Las dos acciones que se cruzan se ven intercambiar el sitio
            panel.UpdateLayout();
            FrameworkElement a1 = (FrameworkElement)panel.Children[focus], b1 = (FrameworkElement)panel.Children[from]; var up1 = focus < from;
            Panel.SetZIndex(a1, 1);
            Motion.In(a1, y: (b1.ActualHeight + 6) * (up1 ? 1 : -1), ms: 520, fade: false); Motion.In(b1, y: (a1.ActualHeight + 6) * (up1 ? -1 : 1), ms: 520, fade: false);
        }
        Draw();

        _save = () =>
        {
            if (!trig.Validate()) { Hub.Toast("Revisa el disparador"); trig.FocusTrigger(); return false; }
            if (name.Text.Trim() == "") { Hub.Toast("Ponle un nombre"); name.Focus(); return false; }
            if (steps.Count == 0) { Hub.Toast("Añade al menos una acción"); return false; }
            a.Name = name.Text.Trim(); a.Description = desc.Text; a.Enabled = enabled.IsChecked == true; a.Trigger = trig.Trigger; a.Hotkey = trig.Hotkey; a.Options = trig.Options; a.Steps = steps;
            Hub.Automations.Save(a);
            return true;
        };
        var del = Ui.Button("Eliminar", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{a.Name}»?", "No se puede deshacer.", "Eliminar")) { Hub.Automations.Delete(a.Id); Current = null; Dirty = false; Editor.Child = null; Reload(); } });
        del.Visibility = a.Id == 0 ? Visibility.Collapsed : Visibility.Visible;
        var test = Ui.Button("Probar en 3 s", async () =>
        {
            if (Dirty && !TrySave()) return;
            Hub.Toast("Ve a la ventana donde quieras probarla");
            await Task.Delay(3000);
            Hub.CaptureTarget();
            await Hub.RunAutomationAsync(a, Hub.Target);
        });
        var actions = Ui.Row(Ui.Button("Guardar", () => TrySave(), "Primary"), test, del); DockPanel.SetDock(actions, Dock.Right);
        var foot = new DockPanel { Margin = new(0, 14, 0, 0), LastChildFill = false, Children = { enabled, actions } }; DockPanel.SetDock(foot, Dock.Bottom);
        Editor.Child = new DockPanel { Children = { foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { Ui.Field("Nombre", name), Ui.Field("Descripción", desc), trig, Ui.Text("Acciones", "FieldLabel"), panel } } } } };
    }

    private static FrameworkElement Param(AutomationStep st, ParamSpec p, Action touch)
    {
        FrameworkElement input;
        void Set(string v) { if (st.Get(p.Key) == v) return; st.Params[p.Key] = v; touch(); }
        if (p.Kind is ParamKind.Tool or ParamKind.Snippet)
        {
            var c = new ComboBox { DisplayMemberPath = "Value", SelectedValuePath = "Key" };
            c.ItemsSource = p.Kind == ParamKind.Tool ? TextTools.All.Where(t => !t.IsInfo).Select(t => new KeyValuePair<string, string>(t.Id, t.Name)).ToList() : Hub.Snippets.All().Select(s => new KeyValuePair<string, string>(s.Name, s.Name)).ToList();
            c.SelectedValue = st.Get(p.Key); c.SelectionChanged += (_, _) => Set(c.SelectedValue as string ?? "");
            input = c;
        }
        else
        {
            var t = new TextBox { Text = st.Get(p.Key), Tag = p.Hint };
            if (p.Kind == ParamKind.Multiline) { t.SetResourceReference(StyleProperty, "Area"); t.MinHeight = 70; t.MaxHeight = 180; }
            t.TextChanged += (_, _) => Set(t.Text.ReplaceLineEndings("\n"));
            input = t;
        }
        return Ui.Field(p.Label, input);
    }
}
