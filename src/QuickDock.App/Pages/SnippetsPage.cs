using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;

namespace QuickDock.App.Pages;

/// <summary>Lista a la izquierda y editor a la derecha, con aviso si hay cambios sin guardar.</summary>
public abstract class EditorPage<T> : Page where T : class
{
    protected readonly ListBox List = new();
    protected readonly TextBox Search = new() { Tag = "Buscar", Margin = new(0, 0, 0, 8) };
    protected readonly Border Editor = new() { Padding = new(24, 0, 0, 0), BorderThickness = new(1, 0, 0, 0), Margin = new(16, 0, 0, 0) };
    protected T? Current;
    private bool _dirty, _switching;
    private Button? _discard;
    protected bool Dirty { get => _dirty; set { _dirty = value; if (_discard is not null) _discard.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
    /// <summary>Solo se ve mientras hay cambios. Cada editor crea el suyo.</summary>
    protected Button DiscardButton() { _discard = Ui.Button("Descartar", Discard, null, "Vuelve a lo último guardado"); _discard.Visibility = Visibility.Collapsed; return _discard; }
    protected abstract IEnumerable<T> Load(string search);
    protected abstract void Edit(T item);
    protected abstract bool Save();
    protected abstract bool Same(T a, T b);

    protected void Build(string title, string name, double width, params UIElement[] actions)
    {
        AutomationProperties.SetName(List, name); AutomationProperties.SetName(Search, "Buscar en " + name.ToLowerInvariant());
        Editor.SetResourceReference(Border.BorderBrushProperty, "Line");
        var head = Header(title, actions);
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(Search, Dock.Top);
        var left = new DockPanel { Width = width, Children = { Search, List } }; DockPanel.SetDock(left, Dock.Left);
        Content = new DockPanel { Children = { head, left, Editor } };
        Search.TextChanged += (_, _) => Reload();
        List.SelectionChanged += async (_, _) =>
        {
            if (_switching || List.SelectedItem is not T next || Current is not null && Same(next, Current)) return;
            if (!await LeaveAsync()) { Select(Current!); return; }
            Open(next); Select(next); // guardar o descartar recarga la lista y mueve la selección
            Motion.Cascade(Editor, x: 26, y: 0, spread: 0.3);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; TrySave(); } };
    }
    protected void Open(T item) { Current = item; Dirty = false; Edit(item); Dirty = false; }
    private void Select(T item) { _switching = true; List.SelectedItem = List.Items.Cast<T>().FirstOrDefault(x => Same(x, item)); if (List.SelectedItem is { } s) List.ScrollIntoView(s); _switching = false; }
    protected void Reload()
    {
        _switching = true;
        var v = new ListCollectionView(Load(Search.Text).ToList());
        if (typeof(T) == typeof(Snippet) || typeof(T) == typeof(Template)) v.GroupDescriptions!.Add(new PropertyGroupDescription("Category"));
        List.ItemsSource = v;
        _switching = false;
        if (Current is not null) Select(Current); else if (List.Items.Count > 0) { Select((T)List.Items[0]); Open((T)List.Items[0]); }
    }
    protected bool TrySave() { if (Current is null || !Save()) return false; Dirty = false; Reload(); Hub.Toast("Guardado"); return true; }
    public override async Task<bool> LeaveAsync()
    {
        if (!Dirty || Current is null) return true;
        return await ConfirmWindow.LeaveAsync(TrySave, Discard);
    }
    /// <summary>Vuelve a lo último guardado. Si es nuevo, lo quita.</summary>
    protected void Discard()
    {
        if (Current is null) return;
        Dirty = false;
        if (IsNew(Current)) { Current = null; Editor.Child = null; Reload(); } else Open(Current);
    }
    private static bool IsNew(T item) => item is IShareable { Id: 0 };
    protected static DataTemplate Tpl(string xaml) => (DataTemplate)System.Windows.Markup.XamlReader.Parse($"""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">{xaml}</DataTemplate>""");
}

public sealed class SnippetsPage : EditorPage<Snippet>
{
    private Func<bool> _save = () => false;

    public SnippetsPage()
    {
        Build("Snippets", "Snippets", 270, Ui.Button("Importar", () => _ = Import()), Ui.Button("Exportar", () => Transfer.Export()), Ui.Button("Nuevo snippet", () => _ = New(), "Primary"));
        List.ItemTemplate = Tpl("""<StackPanel><TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Trigger}" FontFamily="{DynamicResource Mono}" Style="{DynamicResource MutedText}"/><StackPanel.Style><Style TargetType="StackPanel"><Style.Triggers><DataTrigger Binding="{Binding Enabled}" Value="False"><Setter Property="Opacity" Value="0.45"/></DataTrigger></Style.Triggers></Style></StackPanel.Style></StackPanel>""");
        List.GroupStyle.Add(new GroupStyle { HeaderTemplate = Tpl("""<TextBlock Text="{Binding Name}" Style="{DynamicResource MutedText}" FontWeight="SemiBold" Margin="10,12,0,4"/>""") });
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true);
    }
    protected override IEnumerable<Snippet> Load(string s) => Hub.Snippets.All().Where(x => s.Trim() == "" || new[] { x.Name, x.Trigger, x.Category, x.Content }.Any(t => TextNormalizer.Fold(t).Contains(TextNormalizer.Fold(s))));
    protected override bool Same(Snippet a, Snippet b) => a.Id == b.Id;
    protected override bool Save() => _save();
    public override async void Enter(string? sub)
    {
        if (Dirty) return;
        if (long.TryParse(sub, out var id)) Current = Hub.Snippets.All().FirstOrDefault(s => s.Id == id);
        else if (Current is not null) Current = Hub.Snippets.All().FirstOrDefault(s => s.Id == Current.Id);
        if (Current is not null) Open(Current);
        Reload();
        await Task.CompletedTask;
    }
    private async Task Import() { if (await LeaveAsync()) { await Transfer.ImportAsync(); Enter(null); } }
    private async Task New() { if (await LeaveAsync()) { List.SelectedItem = null; Open(new Snippet { Category = "General" }); Motion.Cascade(Editor, y: 26); } }

    protected override void Edit(Snippet s)
    {
        var name = new TextBox { Text = s.Name, Tag = "Correo del trabajo" };
        var cat = new ComboBox { IsEditable = true, ItemsSource = Hub.Snippets.All().Select(x => x.Category).Distinct().ToList(), Text = s.Category };
        var desc = new TextBox { Text = s.Description, Tag = "Opcional" };
        var content = new TextBox { Text = s.Content, Height = 170 }.Res(StyleProperty, "Area");
        var literal = new CheckBox { Content = "Texto literal: no interpretar llaves", IsChecked = s.Literal, Margin = new(0, 10, 0, 0) };
        var enabled = new CheckBox { Content = "Activado", IsChecked = s.Enabled };
        var trig = new TriggerEditor(o => o is Snippet x && x.Id == s.Id && s.Id != 0);
        trig.Load(s.Trigger, s.Hotkey, s.Options);
        var preview = new TextBox { IsReadOnly = true, Focusable = false, MaxHeight = 150 }.Res(StyleProperty, "Area"); preview.Background = System.Windows.Media.Brushes.Transparent;
        var image = s.Image;
        var img = new Image { MaxHeight = 170, HorizontalAlignment = HorizontalAlignment.Left, StretchDirection = StretchDirection.DownOnly };
        void Touch() { Dirty = true; Preview(); }
        void Preview()
        {
            img.Source = image is null ? null : ClipVm.Load(image, 500);
            content.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
            var fields = literal.IsChecked == true ? [] : TemplateEngine.Fields(content.Text, Hub.Settings.Profile);
            preview.Text = image is not null ? "" : literal.IsChecked == true ? content.Text
                : TemplateEngine.Render(content.Text, Hub.Expansion.Context("app"), fields.ToDictionary(f => f.Name, f => f.Default.Length > 0 ? f.Default : f.Required ? $"[{f.Label}]" : "")).Text;
        }
        foreach (var t in new[] { name, desc, content }) t.TextChanged += (_, _) => Touch();
        cat.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => { if (cat.Text != s.Category) Dirty = true; }));
        foreach (var c in new[] { literal, enabled }) { c.Checked += (_, _) => Touch(); c.Unchecked += (_, _) => Touch(); }
        trig.Changed += Touch;
        var vars = Ui.Button("Insertar variable", () => { }, "Quiet"); vars.Padding = new(8, 4, 8, 4);
        vars.Click += (_, _) =>
        {
            var m = new ContextMenu { PlacementTarget = vars, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var (tok, help) in TemplateEngine.Variables.Append(("{campo}", "Campo que se pide al insertar. {campo?} opcional, {campo=a|b} lista")))
                m.Items.Add(Ui.Item(tok, () => { content.SelectedText = tok; content.CaretIndex += tok.Length; content.Focus(); }, help));
            m.IsOpen = true;
        };
        var pick = Ui.Button(image is null ? "Usar una imagen" : "Quitar imagen", () => { }, "Quiet"); pick.Padding = new(8, 4, 8, 4);
        pick.Click += (_, _) =>
        {
            if (image is not null) image = null;
            else
            {
                var d = new OpenFileDialog { Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
                if (d.ShowDialog() != true) return;
                try { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new Uri(d.FileName), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)); using var ms = new MemoryStream(); e.Save(ms); image = ms.ToArray(); }
                catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException) { Hub.Toast("No se pudo leer la imagen"); return; }
            }
            pick.Content = image is null ? "Usar una imagen" : "Quitar imagen"; Touch();
        };
        var bar = new DockPanel { LastChildFill = false, Margin = new(0, 12, 0, 5) }; bar.Children.Add(Ui.Text("Contenido", "Muted", new(0, 5, 0, 0))); DockPanel.SetDock(vars, Dock.Right); DockPanel.SetDock(pick, Dock.Right); bar.Children.Add(vars); bar.Children.Add(pick);
        AutomationProperties.SetName(content, "Contenido"); AutomationProperties.SetName(preview, "Vista previa");
        var two = new Grid { ColumnDefinitions = { new() { Width = new(3, GridUnitType.Star) }, new() { Width = new(16) }, new() { Width = new(2, GridUnitType.Star) } } };
        var c2 = Ui.Field("Categoría", cat); Grid.SetColumn(c2, 2); two.Children.Add(Ui.Field("Nombre", name)); two.Children.Add(c2);

        _save = () =>
        {
            if (!trig.Validate()) { Hub.Toast("Revisa el disparador"); trig.FocusTrigger(); return false; }
            if (name.Text.Trim() == "") { Hub.Toast("Ponle un nombre"); name.Focus(); return false; }
            if (image is null && content.Text == "") { Hub.Toast("Falta el contenido"); content.Focus(); return false; }
            s.Name = name.Text.Trim(); s.Category = cat.Text.Trim() is { Length: > 0 } g ? g : "General"; s.Description = desc.Text; s.Content = content.Text.ReplaceLineEndings("\n"); s.Literal = literal.IsChecked == true;
            s.Enabled = enabled.IsChecked == true; s.Trigger = trig.Trigger; s.Hotkey = trig.Hotkey; s.Options = trig.Options; s.Image = image;
            Hub.Snippets.Save(s);
            return true;
        };
        var fav = s.Id != 0 && Hub.Favorites.Is(FavoriteKinds.Snippet, s.Id.ToString());
        Button star = null!; star = Ui.Button(fav ? "\uE735" : "\uE734", () => { fav = Hub.Favorites.Toggle(FavoriteKinds.Snippet, s.Id.ToString()); star.Content = fav ? "\uE735" : "\uE734"; }, "IconButton", "Favorito");
        var del = Ui.Button("Eliminar", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{s.Name}»?", "No se puede deshacer.", "Eliminar")) { Hub.Snippets.Delete(s.Id); Current = null; Dirty = false; Editor.Child = null; Reload(); } });
        var toTemplate = Ui.Button("Crear plantilla", () =>
        {
            Hub.Templates.Save(new() { Name = s.Name, Content = s.Literal ? s.Content.Replace("{", "{{").Replace("}", "}}") : s.Content, Description = s.Description, Category = Core.Models.Template.Categories.Contains(s.Category) ? s.Category : "Personal" });
            Hub.Toast("Plantilla creada", "Ver", () => Hub.OpenTool("templates"));
        }, null, "Copia este snippet a la biblioteca de plantillas");
        toTemplate.Visibility = s.Id == 0 || s.Image is not null ? Visibility.Collapsed : Visibility.Visible;
        star.Visibility = del.Visibility = s.Id == 0 ? Visibility.Collapsed : Visibility.Visible;
        var actions = Ui.Row(Ui.Button("Guardar", () => TrySave(), "Primary"), DiscardButton(), toTemplate, del, star); DockPanel.SetDock(actions, Dock.Right);
        var foot = new DockPanel { Margin = new(0, 14, 0, 0), LastChildFill = false, Children = { enabled, actions } }; DockPanel.SetDock(foot, Dock.Bottom);
        Editor.Child = new DockPanel { Children = { foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { two, trig, bar, content, img, literal, Ui.Text("Vista previa", "FieldLabel"), preview, Ui.Field("Descripción", desc) } } } } };
        Preview();
    }
}

public static class Transfer
{
    private static Services.Hub Hub => Services.Hub.Current;
    public static async void Export()
    {
        var personal = Hub.Settings.Profile.Values.Any(v => v.Length > 0) && await ConfirmWindow.AskAsync("¿Incluir tus datos personales?", "Correo, teléfono, dirección y firma. Cancela para exportar sin ellos, por ejemplo si vas a compartir el archivo.", "Incluirlos");
        var d = new SaveFileDialog { FileName = $"quickdock-{DateTime.Now:yyyy-MM-dd}.json", Filter = "QuickDock|*.json" };
        if (d.ShowDialog() != true) return;
        try { File.WriteAllText(d.FileName, ImportExport.Export(Hub.Snippets, Hub.Automations, Hub.Settings, personal, Hub.Templates)); Hub.Toast("Exportado"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Hub.Toast("No se pudo escribir: " + e.Message); }
    }
    public static async Task ImportAsync()
    {
        var d = new OpenFileDialog { Filter = "QuickDock|*.json" };
        if (d.ShowDialog() != true) return;
        // Mientras se decide, un editor abierto podría guardar encima de lo importado
        var main = Application.Current.Windows.OfType<MainWindow>().Where(w => w.IsEnabled).ToList(); main.ForEach(w => w.IsEnabled = false);
        try
        {
            var plan = ImportExport.Plan(File.ReadAllText(d.FileName), Hub.Snippets, Hub.Automations, Hub.Templates);
            if (plan.Conflicts.Count > 0 && !await ImportWindow.AskAsync(plan)) { Hub.Toast("No se ha importado nada"); return; }
            var r = ImportExport.Apply(plan, Hub.Snippets, Hub.Automations, Hub.Templates);
            if (r.Settings is not null && await ConfirmWindow.AskAsync("¿Aplicar también la configuración?", "El archivo incluye ajustes, atajos y apariencia. Sustituirán a los actuales.", "Aplicar")) Hub.ReplaceSettings(r.Settings);
            Hub.Toast($"{r.Snippets} snippets, {r.Templates} plantillas y {r.Automations} automatizaciones importados" + (r.Replaced > 0 ? $"; {r.Replaced} reemplazados" : "") + (r.Combined > 0 ? $"; {r.Combined} combinados" : "") + (r.Skipped > 0 ? $"; {r.Skipped} omitidos porque ya existían" : "") + "."
                + (r.WithoutTrigger > 0 ? $" {r.WithoutTrigger} sin disparador porque estaba ocupado." : "") + (r.Automations > 0 || plan.Conflicts.Any(c => c.Kind == FavoriteKinds.Automation && c.Action != ImportAction.Skip) ? " Las automatizaciones importadas o cambiadas quedan desactivadas." : ""));
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { Hub.Toast(e.Message); }
        catch (Exception e) { Services.Hub.LogError(e); Hub.Toast("No se ha importado nada. El detalle está en errores.log"); }
        finally { main.ForEach(w => w.IsEnabled = true); }
    }
}
