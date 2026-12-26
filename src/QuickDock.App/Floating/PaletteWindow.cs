using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickDock.App.Controls;
using QuickDock.App.Services;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Storage;
using QuickDock.Core.Text;
using QuickDock.Windows;

namespace QuickDock.App.Floating;

public enum PaletteMode { Launcher, Insert, Tools }

public sealed class PaletteRow(LauncherItem item) : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public LauncherItem Item => item;
    private BitmapSource? _icon;
    private bool _asked;
    public BitmapSource? Icon
    {
        get { if (!_asked && item.IconPath is not null) { _asked = true; _ = LoadIcon(); } return _icon; }
    }
    private async Task LoadIcon() { _icon = await ShellIcons.GetAsync(item.IconPath!); if (_icon is not null) { PropertyChanged?.Invoke(this, new("Icon")); PropertyChanged?.Invoke(this, new("GlyphVisible")); } }
    public Visibility GlyphVisible => _icon is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FavVisible => item.Favorite ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SubVisible => item.Subtitle.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string AccessibleName => $"{item.Title}. {item.Kind}. {item.Subtitle}";
}

/// <summary>Una sola paleta para el lanzador, la inserción de plantillas y las herramientas: mismo gesto, mismo lugar.</summary>
public sealed partial class PaletteWindow : FloatingWindow
{
    private readonly TextBox _search = new();
    private readonly ListBox _list = new() { Padding = new(8, 6, 4, 6) };
    private readonly TextBox _preview = new() { IsReadOnly = true, Focusable = false, BorderThickness = new(0) };
    private readonly Border _side = new() { Width = 300, BorderThickness = new(1, 0, 0, 0) };
    private readonly TextBlock _empty = Ui.Text("", "Muted"), _glyph = Ui.Icon("\uE721", 17);
    private readonly ContentControl _foot = new() { Focusable = false };
    private CancellationTokenSource _cts = new();
    private string _input = "";
    private bool _selection;
    private List<string> _history = [];
    private int _historyAt = -1;
    private bool _arriving;
    public PaletteMode Mode { get; private set; }
    protected override PanelPosition Where => Mode == PaletteMode.Launcher ? PanelPosition.Center : base.Where;

    public PaletteWindow() : base("Lanzador de QuickDock", 680, 460)
    {
        _search.SetResourceReference(StyleProperty, "Search"); _search.FontSize = 18;
        _preview.SetResourceReference(StyleProperty, "Area"); _preview.Background = System.Windows.Media.Brushes.Transparent; _preview.BorderThickness = new(0); _preview.Padding = new(14, 10, 10, 10);
        _side.SetResourceReference(Border.BorderBrushProperty, "Line"); _side.Child = _preview;
        _glyph.Margin = new(0, 0, 12, 0); _glyph.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        _empty.HorizontalAlignment = HorizontalAlignment.Center; _empty.VerticalAlignment = VerticalAlignment.Center; _empty.TextAlignment = TextAlignment.Center;
        _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="34"/><ColumnDefinition/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
            <TextBlock Style="{DynamicResource Icon}" FontSize="16" Text="{Binding Item.Glyph}" Foreground="{DynamicResource Muted}" Visibility="{Binding GlyphVisible}"/>
            <Image Source="{Binding Icon}" Width="22" Height="22" HorizontalAlignment="Left"/>
            <StackPanel Grid.Column="1" VerticalAlignment="Center"><TextBlock Text="{Binding Item.Title}" FontSize="13.5" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Item.Subtitle}" Style="{DynamicResource MutedText}" FontSize="11.5" TextTrimming="CharacterEllipsis" Visibility="{Binding SubVisible}"/></StackPanel>
            <StackPanel Grid.Column="2" Orientation="Horizontal" Margin="10,0,2,0"><TextBlock Text="&#xE735;" Style="{DynamicResource Icon}" FontSize="12" Foreground="{DynamicResource Accent}" Visibility="{Binding FavVisible}" Margin="0,0,8,0"/><TextBlock Text="{Binding Item.Kind}" Style="{DynamicResource MutedText}" FontSize="11.5" VerticalAlignment="Center"/></StackPanel></Grid></DataTemplate>
            """);
        var top = new DockPanel { Margin = new(18, 14, 14, 12), Background = System.Windows.Media.Brushes.Transparent, Children = { _glyph, _search } };
        EnableDrag(top);
        var rule = Ui.Rule();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(rule, Dock.Top); DockPanel.SetDock(_foot, Dock.Bottom); DockPanel.SetDock(_side, Dock.Right);
        Body = new DockPanel { Children = { top, rule, _foot, _side, new Grid { Children = { _list, _empty } } } };
        _search.TextChanged += (_, _) => _ = Refresh();
        _list.SelectionChanged += (_, _) => ShowPreview();
        _list.PreviewMouseLeftButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is PaletteRow r) { _list.SelectedItem = r; Execute(false); } };
        PreviewKeyDown += OnKey;
        Hub.Apps.Updated += () => Dispatcher.BeginInvoke(() => { if (IsVisible && Mode == PaletteMode.Launcher) _ = Refresh(); });
    }

    public void Open(PaletteMode mode, string? input, bool selection)
    {
        Mode = mode; _input = input ?? ""; _selection = selection; _historyAt = -1;
        _history = mode == PaletteMode.Launcher ? Hub.LauncherData.History() : [];
        _side.Visibility = mode == PaletteMode.Launcher ? Visibility.Collapsed : Visibility.Visible;
        (_search.Tag, _glyph.Text) = mode switch
        {
            PaletteMode.Insert => ("Insertar plantilla o snippet", "\uE8F1"),
            PaletteMode.Tools => (selection ? "Transformar la selección" : "Transformar el texto copiado", "\uE8AC"),
            _ => ("Busca apps, archivos, comandos o calcula", "\uE721"),
        };
        AutomationProperties.SetName(_search, (string)_search.Tag);
        _foot.Content = mode switch
        {
            PaletteMode.Insert => Footer(("Enter", "Insertar"), ("Ctrl+Enter", "Copiar"), ("Ctrl+D", "Favorito"), ("Ctrl+N", "Nuevo")),
            PaletteMode.Tools => Footer(("Enter", selection ? "Sustituir" : "Pegar"), ("Ctrl+Enter", "Copiar"), ("Ctrl+D", "Favorito")),
            _ => Footer(("Enter", "Abrir"), ("Ctrl+Enter", "Alternativa"), ("Ctrl+D", "Favorito"), ("Up", "Historial")),
        };
        _arriving = true;
        if (_search.Text != "") _search.Text = ""; else _ = Refresh();
        Present();
        _search.Focus();
    }

    private async Task Refresh()
    {
        _cts.Cancel(); var cts = _cts = new CancellationTokenSource();
        var q = _search.Text; var mode = Mode;
        List<LauncherItem> items;
        try { items = await Task.Run(() => mode switch { PaletteMode.Insert => Snippets(q), PaletteMode.Tools => Tools(q), _ => Hub.Launcher.Search(q, 40, cts.Token) }, cts.Token); }
        catch (OperationCanceledException) { return; }
        if (cts.IsCancellationRequested) return;
        _list.ItemsSource = items.ConvertAll(i => new PaletteRow(i));
        _list.SelectedIndex = items.Count > 0 ? 0 : -1;
        _empty.Text = items.Count > 0 ? "" : mode == PaletteMode.Launcher && q.Trim() == "" ? "Escribe para buscar.\nLo que uses a menudo aparecerá aquí." : "Sin resultados.";
        ShowPreview();
        if (_arriving && IsVisible) { _arriving = false; Motion.Cascade(_list, y: 20, spread: 0.45); } // los resultados llegan después que la ventana
    }

    private List<LauncherItem> Snippets(string q)
    {
        var fav = Hub.Favorites.All().Where(f => f.Kind == FavoriteKinds.Snippet).Select(f => f.Ref).ToHashSet();
        return [.. Hub.Snippets.All().Select(s =>
        {
            var score = q.Trim() == "" ? 1 : Q.Best(q, s.Name, s.Trigger, s.Category, s.Content.Length > 400 ? s.Content[..400] : s.Content);
            var i = SnippetProvider.Item(Hub, s, score == 0 ? 0 : score + (s.LastUsed is { } l ? LauncherEngine.Frecency(s.UseCount, l, DateTime.Now) : 0) + (fav.Contains(s.Id.ToString()) ? 30 : 0));
            i.Favorite = fav.Contains(s.Id.ToString());
            return i;
        }).Where(i => i.Score > 0).OrderByDescending(i => i.Score)];
    }

    private List<LauncherItem> Tools(string q)
    {
        var fav = Hub.Favorites.All().Where(f => f.Kind == FavoriteKinds.Tool).Select(f => f.Ref).ToHashSet();
        return [.. TextTools.All.Where(t => !t.DeveloperOnly || Hub.Settings.DeveloperMode).Select((t, n) => new LauncherItem
        {
            Key = "tool:" + t.Id, Title = t.Name, Subtitle = t.Description, Kind = t.Group, Glyph = "\uE8AC", Favorite = fav.Contains(t.Id),
            Score = q.Trim() == "" ? 100 - n * 0.1 + (fav.Contains(t.Id) ? 50 : 0) : Q.Best(q, t.Name, t.Keywords, t.Group),
            Preview = () => { try { return t.Run(_input.Length > 20000 ? _input[..20000] : _input); } catch (FormatException e) { return "⚠ " + e.Message; } },
            Run = () => Apply(t, false), RunAlt = () => Apply(t, true),
        }).Where(i => i.Score > 0).OrderByDescending(i => i.Score)];
    }

    private void Apply(ITextTool t, bool copy)
    {
        try
        {
            var r = t.Run(_input);
            Hub.Stats.Record(Metrics.Tool, t.Name);
            if (copy || t.IsInfo) { Hub.Clipboard.Set(new() { Text = r }); Hub.Toast("Resultado copiado"); }
            else _ = Hub.PasteTextAsync(r);
        }
        catch (FormatException e) { Hub.Toast(e.Message); }
    }

    private void ShowPreview()
    {
        if (Mode == PaletteMode.Launcher) return;
        var s = (_list.SelectedItem as PaletteRow)?.Item.Preview?.Invoke() ?? "";
        _preview.Text = s.Length > 5000 ? s[..5000] + "…" : s;
        _preview.ScrollToHome();
    }

    private void Execute(bool alt)
    {
        if (_list.SelectedItem is not PaletteRow { Item: var i }) return;
        if (i.Complete is not null) { _search.Text = i.Complete; _search.CaretIndex = _search.Text.Length; return; }
        if (Mode == PaletteMode.Launcher)
        {
            Hub.LauncherData.RecordUse(i.Key); Hub.LauncherData.AddHistory(_search.Text);
            Hub.Stats.Record(Metrics.Command, i.Kind);
        }
        Hide(); // el destino recupera el foco dentro de cada acción
        (alt && i.RunAlt is not null ? i.RunAlt : i.Run)?.Invoke();
    }

    private void OnKey(object s, KeyEventArgs e)
    {
        var m = Keyboard.Modifiers;
        e.Handled = true;
        switch (e.Key == Key.System ? e.SystemKey : e.Key, m)
        {
            case (Key.Escape, _): Dismiss(); break;
            case (Key.Enter, ModifierKeys.None): Execute(false); break;
            case (Key.Enter, ModifierKeys.Control): Execute(true); break;
            case (Key.Down, _): if (_historyAt >= 0) History(-1); else MoveBy(1); break;
            case (Key.Up, _): if (_list.SelectedIndex <= 0 && (_search.Text == "" || _historyAt >= 0)) History(1); else MoveBy(-1); break;
            case (Key.PageDown, _): MoveBy(7); break;
            case (Key.PageUp, _): MoveBy(-7); break;
            case (Key.Tab, _): if (_list.SelectedItem is PaletteRow { Item.Complete: { } c }) { _search.Text = c; _search.CaretIndex = c.Length; } else MoveBy(m == ModifierKeys.Shift ? -1 : 1); break;
            case (Key.N, ModifierKeys.Control) when Mode == PaletteMode.Insert: Hide(); Hub.NewSnippet(""); break;
            case (Key.D, ModifierKeys.Control):
                if (_list.SelectedItem is PaletteRow { Item: var i } && i.Key.Split(':', 2) is [var kind, var id] && kind is not ("url" or "web" or "engine")) { Hub.Favorites.Toggle(kind, id); _ = Refresh(); }
                break;
            default: _historyAt = -1; e.Handled = false; break;
        }
    }
    private void History(int d)
    {
        if (_history.Count == 0) return;
        _historyAt = Math.Clamp(_historyAt + d, -1, _history.Count - 1);
        _search.Text = _historyAt < 0 ? "" : _history[_historyAt];
        _search.CaretIndex = _search.Text.Length;
    }
    private void MoveBy(int d)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + d, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }
}
