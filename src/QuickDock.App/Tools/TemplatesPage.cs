using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.App.Pages;
using QuickDock.App.Services;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;

namespace QuickDock.App.Tools;

/// <summary>Biblioteca de plantillas. El disparador, las variables y los formularios son los mismos de los snippets.</summary>
public sealed class TemplatesPage : EditorPage<Template>
{
    private Func<bool> _save = () => false; private readonly ComboBox _filter = new() { Margin = new(0, 0, 0, 8) }; private bool _filling;

    public TemplatesPage()
    {
        Build("Plantillas", "Plantillas", 270, ToolPage.Star("templates"), Ui.Menu("Más", More), Ui.Button("Nueva plantilla", () => _ = New(), "Primary"));
        AutomationProperties.SetName(_filter, "Categoría"); DockPanel.SetDock(_filter, Dock.Top); ((DockPanel)Search.Parent).Children.Insert(1, _filter); _filter.SelectionChanged += (_, _) => { if (!_filling) Reload(); };
        List.ItemTemplate = Tpl("""<StackPanel><TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Description}" TextTrimming="CharacterEllipsis" ><TextBlock.Style><Style TargetType="TextBlock" BasedOn="{StaticResource MutedText}"><Style.Triggers><DataTrigger Binding="{Binding Description}" Value=""><Setter Property="Visibility" Value="Collapsed"/></DataTrigger></Style.Triggers></Style></TextBlock.Style></TextBlock></StackPanel>""");
        List.GroupStyle.Add(new GroupStyle { HeaderTemplate = Tpl("""<TextBlock Text="{Binding Name}" Style="{DynamicResource MutedText}" FontWeight="SemiBold" Margin="10,12,0,4"/>""") });
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true); List.MouseDoubleClick += (_, _) => { if (Current is { Id: > 0 }) Insert(Current); };
    }
    private void FillFilter()
    {
        _filling = true; var was = _filter.SelectedItem as string; var all = Hub.Templates.All().Select(t => t.Category).Distinct().ToList();
        _filter.ItemsSource = new[] { "Todas las categorías", "Favoritas" }.Concat(Core.Models.Template.Categories.Where(all.Contains)).Concat(all.Except(Core.Models.Template.Categories)).ToList(); _filter.SelectedItem = was; if (_filter.SelectedIndex < 0) _filter.SelectedIndex = 0; _filling = false;
    }
    protected override IEnumerable<Template> Load(string s)
    {
        FillFilter(); var cat = _filter.SelectedIndex > 1 ? _filter.SelectedItem as string : null; var fav = _filter.SelectedIndex == 1 ? Hub.Favorites.All().Where(f => f.Kind == FavoriteKinds.Template).Select(f => f.Ref).ToHashSet() : null; var q = TextNormalizer.Fold(s.Trim());
        return Hub.Templates.All().Where(t => (cat is null || t.Category == cat) && (fav is null || fav.Contains(t.Id.ToString())) && (q == "" || new[] { t.Name, t.Description, t.Category, t.Tags, t.Trigger, t.Content }.Any(x => TextNormalizer.Fold(x).Contains(q))));
    }
    protected override bool Same(Template a, Template b) => a.Id == b.Id;
    protected override bool Save() => _save();
    public override void Enter(string? sub)
    {
        if (sub == "new") { _ = New(); return; }
        if (Dirty) return;
        var id = long.TryParse(sub, out var n) ? n : Current?.Id ?? 0; Current = Hub.Templates.All().FirstOrDefault(t => t.Id == id); if (Current is not null) Open(Current); Reload();
        if (Current is null) Editor.Child = Ui.Text("Elige una plantilla o crea la primera.", "Muted");
    }
    private async Task New(Template? from = null) { if (!await LeaveAsync()) return; Reload(); List.SelectedItem = null; Open(from ?? new Template()); Dirty = from is not null; Motion.Cascade(Editor, y: 26); }
    private async void Insert(Template t) { if (await LeaveAsync()) await Hub.InsertBehindAsync(t.AsSnippet()); }

    private IEnumerable<Control> More()
    {
        var snips = Hub.Snippets.All().Where(s => s.Image is null).ToList(); var from = new MenuItem { Header = "Crear desde un snippet", IsEnabled = snips.Count > 0 }; foreach (var s in snips.Take(60)) from.Items.Add(Ui.Item(s.Name.Replace("_", "__"), () => _ = New(new() { Name = s.Name, Description = s.Description, Content = s.Literal ? s.Content.Replace("{", "{{").Replace("}", "}}") : s.Content }), s.Trigger)); yield return from;
        yield return Ui.Item("Crear con el texto copiado", () => { if (Hub.Clipboard.GetText() is { Length: > 0 } t) _ = New(new() { Content = t }); else Hub.Toast("El portapapeles no tiene texto"); }); yield return new Separator();
        yield return Ui.Item("Importar…", async () => { if (await LeaveAsync()) { await Transfer.ImportAsync(); Enter(null); } }); yield return Ui.Item("Exportar todas…", () => Export(Hub.Templates.All(), "plantillas")); if (_filter.SelectedIndex > 0) yield return Ui.Item("Exportar las de esta lista…", () => Export(Load(Search.Text).ToList(), "plantillas-" + (_filter.SelectedItem as string)!.ToLower()));
    }
    private static void Export(List<Template> all, string name)
    {
        var d = new Microsoft.Win32.SaveFileDialog { FileName = name + ".json", Filter = "QuickDock|*.json" }; if (d.ShowDialog() != true) return;
        try { File.WriteAllText(d.FileName, ImportExport.Export(all)); Hub.Toast(all.Count == 1 ? "1 plantilla exportada" : $"{all.Count} plantillas exportadas"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Hub.Toast("No se pudo escribir: " + e.Message); }
    }

    protected override void Edit(Template s)
    {
        var name = new TextBox { Text = s.Name, Tag = "Respuesta a un cliente" }; var cat = new ComboBox { IsEditable = true, ItemsSource = Core.Models.Template.Categories.Concat(Hub.Templates.All().Select(t => t.Category)).Distinct().ToList(), Text = s.Category };
        var desc = new TextBox { Text = s.Description, Tag = "Opcional" }; var tags = new TextBox { Text = s.Tags, Tag = "ventas, urgente" }; var content = new TextBox { Text = s.Content, Height = 210 }.Res(StyleProperty, "Area");
        var trig = new TriggerEditor(o => o is Template x && x.Id == s.Id && s.Id != 0, hotkey: false); trig.Load(s.Trigger, "", s.Options);
        var preview = new TextBox { IsReadOnly = true, Focusable = false, MaxHeight = 220 }.Res(StyleProperty, "Area"); preview.Background = System.Windows.Media.Brushes.Transparent; var fieldsLine = Ui.Text("", "Muted", new(0, 6, 0, 0));
        void Touch()
        {
            Dirty = true; var f = TemplateEngine.Fields(content.Text, Hub.Settings.Profile); preview.Text = TemplateEngine.Render(content.Text, Hub.Expansion.Context("app"), f.ToDictionary(x => x.Name, x => x.Default.Length > 0 ? x.Default : x.Required ? $"[{x.Label}]" : "")).Text;
            fieldsLine.Text = f.Count == 0 ? "Se inserta directamente, sin preguntar nada." : "Al insertarla pregunta: " + string.Join(", ", f.Select(x => x.Label.ToLower() + (x.Required ? "" : " (opcional)"))) + ".";
        }
        foreach (var t in new[] { name, desc, tags, content }) t.TextChanged += (_, _) => Touch(); trig.Changed += Touch;
        cat.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => { if (cat.Text != s.Category) Dirty = true; }));
        void Put(string tok) { content.SelectedText = tok; content.CaretIndex += tok.Length; content.Focus(); }
        var vars = Ui.Menu("Insertar variable", () => TemplateEngine.Variables.Select(v => (Control)Ui.Item(v.Token, () => Put(v.Token), v.Help)).Concat(Hub.Settings.Profile.Where(p => p.Value.Length > 0 && !TemplateEngine.ProfileFields.ContainsKey(p.Key)).Select(p => (Control)Ui.Item("{" + p.Key.Replace("_", "__") + "}", () => Put("{" + p.Key + "}"), "Variable propia"))), "Quiet");
        var field = Ui.Menu("Insertar campo", () => new Control[] { Ui.Item("Obligatorio", () => Put("{campo}"), "{campo}"), Ui.Item("Opcional", () => Put("{campo?}"), "{campo?}"), Ui.Item("Con valor inicial", () => Put("{campo=valor}"), "{campo=valor}"), Ui.Item("Lista de opciones", () => Put("{campo=una|dos|tres}"), "{campo=una|dos}") }, "Quiet", "Se pregunta en un formulario al insertar"); vars.Padding = field.Padding = new(8, 4, 8, 4);
        var bar = new DockPanel { LastChildFill = false, Margin = new(0, 12, 0, 5), Children = { field.Dock(Dock.Right), vars.Dock(Dock.Right), Ui.Text("Contenido", "Muted", new(0, 5, 0, 0)) } }; AutomationProperties.SetName(content, "Contenido"); AutomationProperties.SetName(preview, "Vista previa");
        static Grid Two(UIElement a, UIElement b) => new() { ColumnDefinitions = { new() { Width = new(3, GridUnitType.Star) }, new() { Width = new(16) }, new() { Width = new(2, GridUnitType.Star) } }, Children = { a, b.At(2) } };
        _save = () =>
        {
            if (!trig.Validate()) { Hub.Toast("Revisa el disparador"); trig.FocusTrigger(); return false; }
            if (name.Text.Trim() == "") { Hub.Toast("Ponle un nombre"); name.Focus(); return false; }
            if (content.Text == "") { Hub.Toast("Falta el contenido"); content.Focus(); return false; }
            s.Name = name.Text.Trim(); s.Category = cat.Text.Trim() is { Length: > 0 } g ? g : "Personal"; s.Description = desc.Text.Trim(); s.Tags = string.Join(", ", tags.Text.Split([',', '#'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct()); s.Content = content.Text.ReplaceLineEndings("\n"); s.Trigger = trig.Trigger; s.Options = trig.Options;
            s.Id = Hub.Templates.Save(s); return true;
        };
        var fav = s.Id != 0 && Hub.Favorites.Is(FavoriteKinds.Template, s.Id.ToString()); Button star = null!; star = Ui.Button(fav ? "\uE735" : "\uE734", () => { fav = Hub.Favorites.Toggle(FavoriteKinds.Template, s.Id.ToString()); star.Content = fav ? "\uE735" : "\uE734"; if (_filter.SelectedIndex == 1) Reload(); }, "IconButton", "Favorita");
        var more = Ui.Menu("Acciones", () => new Control[] { Ui.Item("Copiar resultado", async () => { if (await LeaveAsync()) await Hub.CopySnippetAsync(s.AsSnippet()); }), Ui.Item("Copiar texto original", () => Hub.Publish(content.Text)), Ui.Item("Duplicar", () => _ = New(new() { Name = s.Name + " (copia)", Description = s.Description, Category = s.Category, Tags = s.Tags, Content = s.Content })), Ui.Item("Crear snippet", () => ToSnippet(s)), Ui.Item("Exportar…", () => Export([s], s.Name)), new Separator(),
            Ui.Item("Eliminar", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{s.Name}»?", "No se puede deshacer.", "Eliminar")) { Hub.Templates.Delete(s.Id); Current = null; Dirty = false; Editor.Child = null; Reload(); } }) });
        var ins = Ui.Button("Insertar", () => Insert(s), null, "En la ventana que está detrás de QuickDock"); star.Visibility = more.Visibility = ins.Visibility = s.Id == 0 ? Visibility.Collapsed : Visibility.Visible;
        var info = Ui.Text(s.Id == 0 ? "" : $"Creada {ClipVm.Ago(s.CreatedAt)} · modificada {ClipVm.Ago(s.UpdatedAt)}{(s.UseCount > 0 ? $" · {(s.UseCount == 1 ? "1 uso" : s.UseCount + " usos")}" : "")}", "Muted"); info.VerticalAlignment = VerticalAlignment.Center;
        var foot = new DockPanel { Margin = new(0, 14, 0, 0), Children = { Ui.Row(Ui.Button("Guardar", () => TrySave(), "Primary", "Ctrl+S"), DiscardButton(), ins, more, star).Dock(Dock.Right), info } }.Dock(Dock.Bottom);
        Editor.Child = new DockPanel { Children = { foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Margin = new(0, 0, 12, 0), Children = { Two(Ui.Field("Nombre", name), Ui.Field("Categoría", cat)), Two(Ui.Field("Descripción", desc), Ui.Field("Etiquetas", tags)), bar, content, fieldsLine, Ui.Text("Vista previa", "FieldLabel"), preview, trig } } } } };
        var dirty = Dirty; Touch(); Dirty = dirty;
    }
    private static async void ToSnippet(Template t)
    {
        // Dos iguales chocarían: el disparador pasa al snippet solo si se quiere
        var move = t.Trigger.Length > 0 && await ConfirmWindow.AskAsync("¿Pasar también el disparador?", $"«{t.Trigger}» dejaría de estar en la plantilla y pasaría al snippet. Con Cancelar, el snippet se crea sin disparador.", "Pasarlo");
        var trigger = t.Trigger; if (move) { t.Trigger = ""; Hub.Templates.Save(t); }
        var id = Hub.Snippets.Save(new() { Name = t.Name, Category = t.Category, Description = t.Description, Content = t.Content, Trigger = move ? trigger : "", Options = t.Options }); Hub.Toast("Snippet creado", "Ver", () => Hub.OpenMain("Snippets/" + id));
    }
}
