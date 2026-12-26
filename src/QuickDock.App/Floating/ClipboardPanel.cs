using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.App.Floating;

public sealed class ClipboardPanel : FloatingWindow
{
    private static readonly (string Name, Action<ClipFilter> Set)[] Filters =
    [
        ("Todo", _ => { }), ("Favoritos", f => f.FavoritesOnly = true), ("Texto", f => f.Kind = ClipKind.Text), ("Código", f => f.Kind = ClipKind.Code), ("Enlaces", f => f.Kind = ClipKind.Url),
        ("Imágenes", f => f.Kind = ClipKind.Image), ("Archivos", f => f.Kind = ClipKind.Files), ("Correos", f => f.Kind = ClipKind.Email), ("Números", f => f.Kind = ClipKind.Number), ("Con formato", f => f.RichOnly = true),
    ];
    private readonly TextBox _search = new() { Tag = "Buscar en el historial" };
    private readonly ListBox _list = new() { Padding = new(8, 0, 4, 6) };
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _empty = Ui.Text("", "Muted");
    private readonly List<long> _marked = [];
    private int _filter;
    private long? _folder;
    private string? _similar;
    private bool _dirty = true;

    public ClipboardPanel() : base("Portapapeles de QuickDock", 460, 560)
    {
        _search.SetResourceReference(StyleProperty, "Search"); AutomationProperties.SetName(_search, "Buscar en el historial"); AutomationProperties.SetName(_list, "Historial");
        _empty.HorizontalAlignment = HorizontalAlignment.Center; _empty.VerticalAlignment = VerticalAlignment.Center; _empty.TextAlignment = TextAlignment.Center; _empty.MaxWidth = 300;
        var top = new DockPanel { Margin = new(16, 12, 12, 6), Background = System.Windows.Media.Brushes.Transparent };
        var glyph = Ui.Icon("\uE721"); glyph.Margin = new(0, 0, 10, 0); glyph.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        top.Children.Add(glyph); top.Children.Add(_search);
        EnableDrag(top);
        for (var i = 0; i < Filters.Length; i++)
        {
            var n = i;
            var r = new RadioButton { Content = Filters[i].Name, GroupName = "ClipFilter", Focusable = false, IsChecked = i == 0 }.Res(StyleProperty, "Chip");
            r.Checked += (_, _) => { if (_filter == n && _folder is null) return; var d = n > _filter ? 24 : -24; _filter = n; _folder = null; _similar = null; Reload(); if (IsVisible) Motion.Cascade(_list, x: d, y: 0, spread: 0.25); };
            _chips.Children.Add(r);
        }
        var chips = new ScrollViewer { Content = _chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new(10, 0, 10, 2), Focusable = false };
        chips.PreviewMouseWheel += (_, e) => { chips.ScrollToHorizontalOffset(chips.HorizontalOffset - e.Delta); e.Handled = true; };
        var foot = Footer(("Enter", "Pegar"), ("Ctrl+Enter", "Sin formato"), ("Ctrl+Space", "Marcar"), ("Ctrl+K", "Más"));
        var g = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(chips, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        g.Children.Add(top); g.Children.Add(chips); g.Children.Add(foot); g.Children.Add(new Grid { Children = { _list, _empty } });
        Body = g;

        _search.TextChanged += (_, _) => { _similar = null; Reload(); };
        PreviewKeyDown += OnKey;
        _list.PreviewMouseLeftButtonUp += (_, e) => { if (Item(e.OriginalSource) is { } v) { _list.SelectedItem = v; if (Keyboard.Modifiers == ModifierKeys.Control) ToggleMark(); else _ = Paste(false); } };
        _list.PreviewMouseRightButtonUp += (_, e) => { if (Item(e.OriginalSource) is { } v) { _list.SelectedItem = v; ShowActions(); e.Handled = true; } };
        Hub.Clips.Changed += OnChanged; Hub.Favorites.Changed += OnChanged;
    }

    private void OnChanged() => Dispatcher.BeginInvoke(() => { _dirty = true; if (IsVisible) Reload(keep: true); });
    private static ClipVm? Item(object src) => (src as FrameworkElement)?.DataContext as ClipVm;

    public void Open()
    {
        _marked.Clear(); _similar = null; _folder = null;
        var changed = _search.Text != "" || _filter != 0;
        ((RadioButton)_chips.Children[0]).IsChecked = true; _filter = 0; _search.Text = "";
        if (!changed || _dirty) Reload();
        Present();
        _search.Focus();
    }

    private void Reload(bool keep = false)
    {
        var f = new ClipFilter { Search = _search.Text, GroupSimilar = Hub.Settings.GroupSimilar, FolderId = _folder, SimilarTo = _similar };
        if (_folder is null) Filters[_filter].Set(f);
        var clips = Hub.Clips.List(f);
        var suggested = new HashSet<long>();
        if (Hub.Settings.ContextSuggestions && f.Search == "" && _filter == 0 && _folder is null && _similar is null)
        {
            // Lo que sueles pegar en esta app sube, sin pasar por delante de lo último que copiaste
            var ids = Hub.Clips.SuggestFor(Hub.TargetApp);
            var pick = ids.Select(id => clips.FirstOrDefault(c => c.Id == id)).OfType<Clip>().Where(c => clips.IndexOf(c) > 3).ToList();
            foreach (var c in pick) { clips.Remove(c); suggested.Add(c.Id); }
            clips.InsertRange(Math.Min(clips.Count(c => c.Pinned) + 1, clips.Count), pick);
        }
        var vms = clips.Select((c, i) => new ClipVm(c, id => Hub.Clips.Data(id, "thumb")) { Quick = i < 9 ? $"Alt+{i + 1}" : "", Suggested = suggested.Contains(c.Id) }).ToList();
        var was = _list.SelectedIndex;
        _list.ItemsSource = vms;
        Marks();
        // Los fijados van arriba, pero atajo + Enter debe pegar siempre lo último que copiaste
        var index = keep ? was : f.Search == "" && _filter == 0 ? Math.Max(0, clips.FindIndex(c => !c.Pinned)) : 0;
        _list.SelectedIndex = Math.Clamp(index, vms.Count > 0 ? 0 : -1, vms.Count - 1);
        if (_list.SelectedItem is { } s) _list.ScrollIntoView(s);
        _empty.Text = vms.Count > 0 ? "" : _search.Text != "" ? "Nada coincide con la búsqueda." : !Hub.Settings.ClipboardEnabled || Hub.Paused ? "El registro está desactivado.\nActívalo en Configuración." : _filter == 0 ? "Aún no hay nada.\nCopia algo y aparecerá aquí." : "No hay elementos de este tipo.";
        _dirty = false;
    }

    private ClipVm? Current => _list.SelectedItem as ClipVm;
    private IReadOnlyList<long> Chosen => _marked.Count > 0 ? [.. _marked] : Current is { } c ? [c.Clip.Id] : [];

    private void ToggleMark()
    {
        if (Current is not { } c) return;
        if (!_marked.Remove(c.Clip.Id)) _marked.Add(c.Clip.Id);
        Marks();
    }
    private void Marks() { foreach (ClipVm v in _list.Items) v.Mark = _marked.IndexOf(v.Clip.Id) is var i && i >= 0 ? (i + 1).ToString() : ""; }

    private void MoveBy(int d)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + d, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        var m = Keyboard.Modifiers;
        e.Handled = true;
        switch (k, m)
        {
            case (Key.Escape, _): if (_marked.Count > 0) { _marked.Clear(); Marks(); } else if (_similar is not null || _folder is not null) { _similar = null; _folder = null; Reload(); } else Dismiss(); break;
            case (Key.Down, ModifierKeys.None): MoveBy(1); break;
            case (Key.Up, ModifierKeys.None): MoveBy(-1); break;
            case (Key.Down, ModifierKeys.Shift): if (_marked.Count == 0) ToggleMark(); MoveBy(1); if (Current is { } c && !_marked.Contains(c.Clip.Id)) ToggleMark(); break;
            case (Key.PageDown, _): MoveBy(8); break;
            case (Key.PageUp, _): MoveBy(-8); break;
            case (Key.Enter, ModifierKeys.None): _ = Paste(false); break;
            case (Key.Enter, ModifierKeys.Control): _ = Paste(true); break;
            case (Key.Space, ModifierKeys.Control): ToggleMark(); break;
            case (Key.Tab, ModifierKeys.None): Cycle(1); break;
            case (Key.Tab, ModifierKeys.Shift): Cycle(-1); break;
            case (Key.F, ModifierKeys.Control): _search.Focus(); _search.SelectAll(); break;
            case (Key.Delete, ModifierKeys.None) when _search.CaretIndex == _search.Text.Length && _search.SelectionLength == 0: Delete(); break;
            case (Key.C, ModifierKeys.Control) when _search.SelectionLength == 0: Copy(); break;
            case (Key.K, ModifierKeys.Control): ShowActions(); break;
            case (Key.D, ModifierKeys.Control): Favorite(); break;
            case (Key.P, ModifierKeys.Control): Pin(); break;
            case (Key.E, ModifierKeys.Control): _ = Edit(); break;
            case (Key.T, ModifierKeys.Control): Transform(); break;
            case (Key.M, ModifierKeys.Control): Merge(); break;
            case (Key.Q, ModifierKeys.Control): Enqueue(); break;
            case (Key.S, ModifierKeys.Control): _ = SaveSequence(); break;
            case ( >= Key.D1 and <= Key.D9, ModifierKeys.Alt): if (k - Key.D1 < _list.Items.Count) { _marked.Clear(); _list.SelectedIndex = k - Key.D1; _ = Paste(false); } break;
            default: e.Handled = false; break;
        }
    }

    private void Cycle(int d) { var n = (_filter + d + Filters.Length) % Filters.Length; var r = (RadioButton)_chips.Children[n]; r.IsChecked = true; r.BringIntoView(); }

    private async Task Paste(bool plain)
    {
        var ids = Chosen;
        if (ids.Count == 0) return;
        Hide();
        await Hub.PasteClipsAsync(ids, plain);
    }
    private void Copy()
    {
        var ids = Chosen; if (ids.Count == 0) return;
        if (ids.Count == 1) Hub.CopyClip(ids[0]);
        else { Hub.Clipboard.Set(new() { Text = Hub.Join(ids.Select(Hub.Clips.Get).OfType<Clip>()) }); Hub.Toast($"{ids.Count} elementos copiados juntos"); }
        Dismiss();
    }
    private void Delete() { var ids = Chosen; if (ids.Count == 0) return; _marked.Clear(); Hub.Clips.Delete([.. ids]); }
    private void Favorite() { if (Current is { } c) Hub.Favorites.Toggle(FavoriteKinds.Clip, c.Clip.Id.ToString()); }
    private void Pin() { if (Current is { } c) Hub.Clips.SetPinned(c.Clip.Id, !c.Clip.Pinned); }
    private void Enqueue() { var ids = Chosen; if (ids.Count == 0) return; Hub.SetQueue(ids); Dismiss(); }
    private void Transform()
    {
        if (Current is not { } c || c.Clip.Kind == ClipKind.Image) return;
        var text = _marked.Count > 1 ? Hub.Join(_marked.Select(Hub.Clips.Get).OfType<Clip>()) : Hub.Clips.FullText(c.Clip.Id);
        Hide(); Hub.ShowToolsFor(text);
    }
    private void Merge()
    {
        if (_marked.Count < 2) { Hub.Toast("Marca dos o más elementos con Ctrl+Espacio"); return; }
        var items = _marked.Select(Hub.Clips.Get).OfType<Clip>().ToList();
        if (items.Any(i => i.Sensitive)) { Hub.Toast("Los elementos sensibles no se combinan: dejarían de estar cifrados"); return; }
        _marked.Clear();
        Hub.Clips.Add(new ClipCapture { Text = Hub.Join(items), SourceApp = "QuickDock" });
        _search.Text = ""; Reload();
    }

    /// <summary>Abre un diálogo encima sin que este panel se cierre.</summary>
    private async Task<string?> Ask(string title, string value = "", string hint = "", bool multiline = false)
    {
        KeepOpen = true;
        try { return await PromptWindow.AskAsync(title, value, hint, multiline); }
        finally { KeepOpen = false; Activate(); _search.Focus(); }
    }
    private async Task Edit()
    {
        if (Current is not { Clip: { Kind: not (ClipKind.Image or ClipKind.Files) } c }) return;
        var old = Hub.Clips.FullText(c.Id);
        if (await Ask("Editar texto", old, c.HasRich ? "Al editar se pierde el formato original." : "", true) is { Length: > 0 } t && t.ReplaceLineEndings("\n") != old.ReplaceLineEndings("\n")) Hub.Clips.UpdateText(c.Id, t);
    }
    private async Task Tags() { if (Current is { } c && await Ask("Etiquetas", string.Join(", ", c.Clip.Tags), "Separadas por comas") is { } t) Hub.Clips.SetTags(c.Clip.Id, t.Split(',')); }
    private async Task SaveSequence()
    {
        var ids = Chosen; if (ids.Count == 0) return;
        if (await Ask("Guardar secuencia", $"Secuencia {DateTime.Now:d MMM HH:mm}", $"{ids.Count} elementos, en el orden en que los marcaste") is { Length: > 0 } n) { Hub.Clips.SaveSequence(n, ids); _marked.Clear(); Marks(); Hub.Toast("Secuencia guardada"); }
    }
    private async Task NewFolder(long id) { if (await Ask("Carpeta nueva") is { } n && n.Trim().Length > 0) Hub.Clips.SetFolder(id, Hub.Clips.AddFolder(n)); }

    private void ShowActions()
    {
        if (Current is not { Clip: var c } vm) return;
        var text = c.Kind is not (ClipKind.Image or ClipKind.Files);
        var m = new ContextMenu { PlacementTarget = (UIElement?)_list.ItemContainerGenerator.ContainerFromItem(vm) ?? _list, Placement = System.Windows.Controls.Primitives.PlacementMode.Center };
        void Add(string t, Action a, string k = "", bool on = true) { var i = Ui.Item(t, a, k); i.IsEnabled = on; m.Items.Add(i); }
        Add("Pegar", () => _ = Paste(false), "Enter"); Add("Pegar sin formato", () => _ = Paste(true), "Ctrl+Enter"); Add("Copiar", Copy, "Ctrl+C");
        Add("Transformar antes de pegar…", Transform, "Ctrl+T", c.Kind != ClipKind.Image);
        if (c.Kind == ClipKind.Url) Add("Abrir enlace", () => { var u = c.Text.Trim(); Dismiss(); Services.Safe.Open(Hub, u.Contains("://") ? u : "https://" + u); });
        if (c.Kind == ClipKind.Files) Add("Mostrar en la carpeta", () => { Dismiss(); QuickDock.Windows.Shell.Reveal(c.Text.Split('\n')[0]); });
        m.Items.Add(new Separator());
        Add(c.Favorite ? "Quitar de favoritos" : "Añadir a favoritos", Favorite, "Ctrl+D"); Add(c.Pinned ? "Soltar" : "Fijar arriba", Pin, "Ctrl+P");
        Add("Editar texto…", () => _ = Edit(), "Ctrl+E", text); Add("Etiquetas…", () => _ = Tags());
        var move = new MenuItem { Header = "Mover a carpeta" };
        foreach (var f in Hub.Clips.Folders()) move.Items.Add(Ui.Item(f.Name + (c.FolderId == f.Id ? "  ✓" : ""), () => Hub.Clips.SetFolder(c.Id, c.FolderId == f.Id ? null : f.Id)));
        move.Items.Add(Ui.Item("Carpeta nueva…", () => _ = NewFolder(c.Id)));
        m.Items.Add(move);
        if (text && !c.Sensitive) Add("Crear snippet…", () => { var t = Hub.Clips.FullText(c.Id); Dismiss(); Hub.NewSnippet(t); });
        if (c.SimilarCount > 1) Add($"Ver los {c.SimilarCount} similares", () => { _similar = c.SimilarKey; Reload(); });
        m.Items.Add(new Separator());
        Add("Combinar marcados", Merge, "Ctrl+M", _marked.Count > 1); Add("Poner en cola de pegado", Enqueue, "Ctrl+Q"); Add("Guardar como secuencia…", () => _ = SaveSequence(), "Ctrl+S");
        var open = new MenuItem { Header = "Ver carpeta" };
        foreach (var f in Hub.Clips.Folders()) open.Items.Add(Ui.Item(f.Name, () => { _folder = f.Id; Reload(); }));
        foreach (var q in Hub.Clips.Sequences().Take(8)) open.Items.Add(Ui.Item($"Secuencia: {q.Name}", () => { _marked.Clear(); _marked.AddRange(Hub.Clips.SequenceItems(q.Id)); _ = Paste(false); }));
        if (open.Items.Count > 0) m.Items.Add(open);
        m.Items.Add(new Separator());
        Add(_marked.Count > 1 ? $"Eliminar {_marked.Count} elementos" : "Eliminar", Delete, "Supr");
        m.IsOpen = true;
    }
}
