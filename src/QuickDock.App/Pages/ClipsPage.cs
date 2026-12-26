using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.App.Floating;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.App.Pages;

public sealed class ClipsPage : Page
{
    private readonly TextBox _search = new() { Tag = "Buscar por contenido, app o etiqueta" };
    private readonly ListBox _views = new() { Width = 176, Margin = new(0, 0, 16, 0) }, _list = new() { SelectionMode = SelectionMode.Extended };
    private readonly Border _detail = new() { Width = 300, Margin = new(16, 0, 0, 0), Padding = new(16, 0, 0, 0), BorderThickness = new(1, 0, 0, 0) };
    private readonly TextBlock _empty = Ui.Text("No hay elementos aquí.", "Muted");
    private sealed record View(string Name, string Glyph, Action<ClipFilter> Set, long? Folder = null, long? Sequence = null) { public string AccessibleName => Name; }

    private string _view = "";
    private long _seen;

    public ClipsPage()
    {
        AutomationProperties.SetName(_search, "Buscar en el historial"); AutomationProperties.SetName(_views, "Vistas y carpetas"); AutomationProperties.SetName(_list, "Elementos");
        _detail.SetResourceReference(Border.BorderBrushProperty, "Line");
        _views.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><DockPanel><TextBlock Style="{DynamicResource Icon}" Width="26" FontSize="13" Foreground="{DynamicResource Muted}" Text="{Binding Glyph}"/><TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/></DockPanel></DataTemplate>""");
        var more = Ui.Button("Carpeta nueva", () => _ = NewFolder());
        var clear = Ui.Button("Vaciar historial", () => _ = Clear());
        var head = Header("Portapapeles", more, clear);
        _search.Margin = new(0, 0, 0, 10);
        _empty.HorizontalAlignment = HorizontalAlignment.Center; _empty.Margin = new(0, 60, 0, 0);
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(_views, Dock.Left); DockPanel.SetDock(_detail, Dock.Right); DockPanel.SetDock(_search, Dock.Top);
        Content = new DockPanel { Children = { head, _views, _detail, new DockPanel { Children = { _search, new Grid { Children = { _empty, _list } } } } } };
        _search.TextChanged += (_, _) => Reload();
        _views.SelectionChanged += (_, _) => { if (_views.SelectedItem is not View v) return; Reload(); if (v.Name != _view && _view != "") Motion.Cascade(_list, y: 22, spread: 0.3); _view = v.Name; };
        _views.MouseRightButtonUp += (_, _) => ViewMenu();
        _list.SelectionChanged += (_, _) => { Detail(); if (_list.SelectedItem is ClipVm v && v.Clip.Id != _seen && _detail.Child is FrameworkElement d) { _seen = v.Clip.Id; Motion.In(d, x: 20, ms: 420); } };
        _list.MouseDoubleClick += (_, _) => { if (_list.SelectedItem is ClipVm v) Hub.CopyClip(v.Clip.Id); };
        _list.KeyDown += (_, e) => { if (e.Key == Key.Delete) Remove(); else if (e.Key == Key.Enter && _list.SelectedItem is ClipVm v) Hub.CopyClip(v.Clip.Id); };
        Loaded += (_, _) => { Hub.Clips.Changed += Later; Hub.Favorites.Changed += Later; };
        Unloaded += (_, _) => { Hub.Clips.Changed -= Later; Hub.Favorites.Changed -= Later; };
    }
    private void Later() => Dispatcher.BeginInvoke(() => { Views(); Reload(); });
    public override void Enter(string? sub) { Views(); Reload(); _search.Focus(); }

    private void Views()
    {
        var old = (_views.SelectedItem as View)?.Name ?? "Todo";
        List<View> v =
        [
            new("Todo", "\uE81C", _ => { }), new("Favoritos", "\uE734", f => f.FavoritesOnly = true), new("Fijados", "\uE718", f => f.PinnedOnly = true),
            new("Texto", "\uE8D2", f => f.Kind = ClipKind.Text), new("Código", "\uE943", f => f.Kind = ClipKind.Code), new("Enlaces", "\uE71B", f => f.Kind = ClipKind.Url), new("Imágenes", "\uEB9F", f => f.Kind = ClipKind.Image), new("Archivos", "\uE8A5", f => f.Kind = ClipKind.Files),
            .. Hub.Clips.Folders().Select(x => new View(x.Name, "\uE8B7", f => f.FolderId = x.Id, x.Id)),
            .. Hub.Clips.AllTags().Select(t => new View("#" + t, "\uE8EC", f => f.Tag = t)),
            .. Hub.Clips.Sequences().Select(q => new View(q.Name, "\uE8FD", _ => { }, Sequence: q.Id)),
        ];
        _views.ItemsSource = v;
        _views.SelectedItem = v.FirstOrDefault(x => x.Name == old) ?? v[0];
    }

    private void Reload()
    {
        if (_views.SelectedItem is not View v) return;
        var keep = (_list.SelectedItem as ClipVm)?.Clip.Id;
        List<Clip> clips;
        if (v.Sequence is { } sq) clips = [.. Hub.Clips.SequenceItems(sq).Select(Hub.Clips.Get).OfType<Clip>()];
        else { var f = new ClipFilter { Search = _search.Text, GroupSimilar = Hub.Settings.GroupSimilar, Limit = 500 }; v.Set(f); clips = Hub.Clips.List(f); }
        var vms = clips.ConvertAll(c => new ClipVm(c, id => Hub.Clips.Data(id, "thumb")));
        _list.ItemsSource = vms;
        _list.SelectedItem = vms.FirstOrDefault(x => x.Clip.Id == keep) ?? vms.FirstOrDefault();
        _empty.Visibility = vms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Detail();
    }

    private List<Clip> Selected => [.. _list.SelectedItems.Cast<ClipVm>().Select(v => v.Clip)];

    private void Detail()
    {
        var sel = Selected;
        if (sel.Count == 0) { _detail.Child = null; return; }
        if (sel.Count > 1)
        {
            var ordered = _list.Items.Cast<ClipVm>().Where(v => sel.Contains(v.Clip)).Select(v => v.Clip.Id).ToList();
            _detail.Child = Buttons($"{sel.Count} elementos", ("Copiar juntos", () => { Hub.Clipboard.Set(new() { Text = Hub.Join(ordered.Select(Hub.Clips.Get).OfType<Clip>()) }); Hub.Toast("Copiados juntos"); }),
                ("Poner en cola de pegado", () => Hub.SetQueue(ordered)), ("Guardar como secuencia…", async () => { if (await PromptWindow.AskAsync("Nombre de la secuencia") is { Length: > 0 } n) Hub.Clips.SaveSequence(n, ordered); }), ("Eliminar", Remove));
            return;
        }
        var c = Hub.Clips.Get(sel[0].Id);
        if (c is null) { _detail.Child = null; return; }
        var editable = c.Kind is not (ClipKind.Image or ClipKind.Files);
        FrameworkElement body;
        TextBox? box = null;
        if (c.Kind == ClipKind.Image) body = new Image { Source = Hub.Clips.Data(c.Id, "png") is { } b ? ClipVm.Load(b, 600) : null, MaxHeight = 260, StretchDirection = StretchDirection.DownOnly };
        else body = box = new TextBox { Text = c.Sensitive ? "" : c.Text, Tag = c.Sensitive ? "Contenido cifrado. Pulsa Mostrar." : "", IsReadOnly = !editable || c.Sensitive, Height = 200 }.Res(StyleProperty, "Area");
        AutomationProperties.SetName(body, "Contenido");
        var save = Ui.Button("Guardar cambios", () => { Hub.Clips.UpdateText(c.Id, box!.Text); Hub.Toast("Guardado"); }, "Primary");
        save.Visibility = Visibility.Collapsed; save.Margin = new(0, 8, 0, 0);
        if (box is not null) box.TextChanged += (_, _) => save.Visibility = editable && !box.IsReadOnly && box.Text.ReplaceLineEndings("\n") != c.Text.ReplaceLineEndings("\n") ? Visibility.Visible : Visibility.Collapsed;
        var folder = new ComboBox { DisplayMemberPath = "Name", ItemsSource = new[] { new Folder(0, "Sin carpeta", "") }.Concat(Hub.Clips.Folders()).ToList() };
        folder.SelectedItem = folder.Items.Cast<Folder>().First(f => f.Id == (c.FolderId ?? 0));
        folder.SelectionChanged += (_, _) => Hub.Clips.SetFolder(c.Id, ((Folder)folder.SelectedItem).Id is var id && id == 0 ? null : id);
        var tags = new TextBox { Text = string.Join(", ", c.Tags), Tag = "trabajo, urgente" };
        tags.LostKeyboardFocus += (_, _) => { if (tags.Text != string.Join(", ", c.Tags)) Hub.Clips.SetTags(c.Id, tags.Text.Split(',')); };
        tags.KeyDown += (_, e) => { if (e.Key == Key.Enter) Hub.Clips.SetTags(c.Id, tags.Text.Split(',')); };
        var row = Ui.Row(Ui.Button("Copiar", () => Hub.CopyClip(c.Id), "Primary"), Ui.Button(c.Favorite ? "\uE735" : "\uE734", () => Hub.Favorites.Toggle(FavoriteKinds.Clip, c.Id.ToString()), "IconButton", c.Favorite ? "Quitar de favoritos" : "Añadir a favoritos"),
            Ui.Button(c.Pinned ? "\uE77A" : "\uE718", () => Hub.Clips.SetPinned(c.Id, !c.Pinned), "IconButton", c.Pinned ? "Soltar" : "Fijar"), Ui.Button("\uE74D", Remove, "IconButton", "Eliminar"));
        row.Margin = new(0, 12, 0, 0);
        if (c.Sensitive) row.Children.Insert(1, Ui.Button("Mostrar", () => { box!.Text = c.Text; }, null));
        var info = $"{c.CreatedAt:d MMM yyyy, HH:mm}" + (c.SourceApp != "" ? $"\nDesde {c.SourceApp}" : "") + $"\nCopiado {(c.CopyCount == 1 ? "1 vez" : c.CopyCount + " veces")}" + (c.HasRich ? "\nConserva el formato original (se pierde al editar)" : "");
        _detail.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new StackPanel { Children = { body, save, row, Ui.Field("Carpeta", folder), Ui.Field("Etiquetas", tags), Ui.Text(info, "Muted", new(0, 16, 0, 0)) } } };
    }
    private static StackPanel Buttons(string title, params (string, Action)[] actions)
    {
        var s = Ui.Stack(Ui.Text(title, "Heading", new(0, 0, 0, 10)));
        foreach (var (t, a) in actions) { var b = Ui.Button(t, a); b.Margin = new(0, 0, 0, 6); s.Children.Add(b); }
        return s;
    }

    private void Remove() { var ids = Selected.Select(c => c.Id).ToArray(); if (ids.Length > 0) Hub.Clips.Delete(ids); }
    private async Task NewFolder() { if (await PromptWindow.AskAsync("Carpeta nueva") is { } n && n.Trim().Length > 0) Hub.Clips.AddFolder(n); }
    private async Task Clear() { if (await ConfirmWindow.AskAsync("¿Vaciar el historial?", "Favoritos, fijados, carpetas y secuencias se conservan. Lo demás se borra para siempre.", "Vaciar")) Hub.Toast($"{Hub.Clips.Clear(true)} elementos borrados"); }

    private void ViewMenu()
    {
        if (_views.SelectedItem is not View v || v.Folder is null && v.Sequence is null) return;
        var m = new ContextMenu();
        if (v.Sequence is { } s)
        {
            m.Items.Add(Ui.Item("Poner en cola de pegado", () => Hub.SetQueue(Hub.Clips.SequenceItems(s))));
            m.Items.Add(Ui.Item("Eliminar secuencia", () => Hub.Clips.DeleteSequence(s)));
        }
        if (v.Folder is { } f)
        {
            m.Items.Add(Ui.Item("Cambiar nombre…", async () => { if (await PromptWindow.AskAsync("Nombre de la carpeta", v.Name) is { } n && n.Trim().Length > 0) Hub.Clips.RenameFolder(f, n); }));
            m.Items.Add(Ui.Item("Eliminar carpeta", async () => { if (await ConfirmWindow.AskAsync($"¿Eliminar «{v.Name}»?", "Los elementos vuelven al historial general.", "Eliminar")) Hub.Clips.DeleteFolder(f); }));
        }
        m.IsOpen = true;
    }
}
