using System.Windows;
using System.Windows.Controls;
using QuickDock.App.Controls;
using QuickDock.App.Services;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App.Pages;

/// <summary>Disparador, atajo y reglas. Lo comparten snippets y automatizaciones.</summary>
public sealed class TriggerEditor : StackPanel
{
    private readonly TextBox _trigger = new() { Tag = "ejemplo:" };
    private readonly HotkeyBox _hotkey = new();
    private readonly TextBlock _warn = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) };
    private readonly CheckBox _now = new() { Content = "Al escribirlo" }, _space = new() { Content = "Al pulsar Espacio" }, _enter = new() { Content = "Al pulsar Enter" }, _tab = new() { Content = "Al pulsar Tab" },
        _case = new() { Content = "Distinguir mayúsculas" }, _word = new() { Content = "Solo como palabra completa" }, _keep = new() { Content = "Conservar el espacio que lo activa" };
    private readonly TextBox _delay = new(), _only = new() { Tag = "Code, WINWORD" }, _except = new() { Tag = "WindowsTerminal" };
    private readonly ComboBox _method = new() { ItemsSource = new[] { "Automático", "Escribir tecla a tecla", "Pegar" } };
    private readonly Func<object, bool> _self;
    private bool _loading;
    public event Action? Changed;

    /// <param name="self">Identifica el elemento que se edita, para no compararlo consigo mismo.</param>
    /// <param name="hotkey">Las plantillas solo tienen disparador.</param>
    public TriggerEditor(Func<object, bool> self, bool hotkey = true)
    {
        _self = self;
        _trigger.SetResourceReference(TextBox.FontFamilyProperty, "Mono");
        var top = new Grid { ColumnDefinitions = { new(), new() { Width = new(16) }, new() } };
        var a = Ui.Field("Disparador", _trigger); var b = Ui.Field("Atajo alternativo", _hotkey); Grid.SetColumn(b, 2); top.Children.Add(a); if (hotkey) top.Children.Add(b); else Grid.SetColumnSpan(a, 3);
        Children.Add(top); Children.Add(_warn);
        var when = new WrapPanel(); foreach (var c in new[] { _now, _space, _enter, _tab }) { c.Margin = new(0, 0, 20, 8); when.Children.Add(c); }
        var rules = new WrapPanel(); foreach (var c in new[] { _word, _case, _keep }) { c.Margin = new(0, 0, 20, 8); rules.Children.Add(c); }
        var g = new Grid { ColumnDefinitions = { new(), new() { Width = new(16) }, new() }, RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        void Put(UIElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); g.Children.Add(e); }
        Put(Ui.Field("Solo en estas apps", _only), 0, 0); Put(Ui.Field("Nunca en estas apps", _except), 0, 2); Put(Ui.Field("Forma de insertar", _method), 1, 0); Put(Ui.Field("Retraso (ms)", _delay), 1, 2);
        var body = new StackPanel { Visibility = Visibility.Collapsed, Children = { Ui.Text("Cuándo se activa", "FieldLabel"), when, Ui.Text("Precisión", "FieldLabel"), rules, g } };
        Button toggle = null!;
        toggle = Ui.Button("Reglas de activación", () => { var open = body.Visibility != Visibility.Visible; body.Visibility = open ? Visibility.Visible : Visibility.Collapsed; toggle.Content = open ? "Ocultar reglas" : "Reglas de activación"; if (open) Motion.Cascade(body, y: -16, spread: 0.5); }, "Quiet");
        toggle.HorizontalAlignment = HorizontalAlignment.Left; toggle.Margin = new(0, 10, 0, 0); toggle.Padding = new(0, 4, 8, 4); toggle.SetResourceReference(Control.ForegroundProperty, "Accent");
        Children.Add(toggle); Children.Add(body);
        foreach (var t in new[] { _trigger, _delay, _only, _except }) t.TextChanged += (_, _) => Touch();
        foreach (var c in new[] { _now, _space, _enter, _tab, _case, _word, _keep }) { c.Checked += (_, _) => Touch(); c.Unchecked += (_, _) => Touch(); }
        _method.SelectionChanged += (_, _) => Touch();
        _hotkey.Changed += _ => Touch();
        _hotkey.GotKeyboardFocus += (_, _) => Hub.Current.SuspendHotkeys(); _hotkey.LostKeyboardFocus += (_, _) => Hub.Current.ResumeHotkeys();
    }

    public string Trigger => _trigger.Text;
    public string Hotkey => _hotkey.Text;
    public TriggerOptions Options => new()
    {
        Activation = (_now.IsChecked == true ? Activation.Immediate : 0) | (_space.IsChecked == true ? Activation.Space : 0) | (_enter.IsChecked == true ? Activation.Enter : 0) | (_tab.IsChecked == true ? Activation.Tab : 0),
        CaseSensitive = _case.IsChecked == true, WholeWord = _word.IsChecked == true, KeepDelimiter = _keep.IsChecked == true, DelayMs = int.TryParse(_delay.Text, out var d) ? Math.Clamp(d, 0, 2000) : 0,
        Method = (InsertMethod)Math.Max(0, _method.SelectedIndex), OnlyApps = List(_only.Text), ExceptApps = List(_except.Text),
    };
    public static List<string> List(string s) => [.. s.Split([',', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    public void Load(string trigger, string hotkey, TriggerOptions o)
    {
        _loading = true;
        _trigger.Text = trigger; _hotkey.Text = hotkey;
        _now.IsChecked = o.Activation.HasFlag(Activation.Immediate); _space.IsChecked = o.Activation.HasFlag(Activation.Space); _enter.IsChecked = o.Activation.HasFlag(Activation.Enter); _tab.IsChecked = o.Activation.HasFlag(Activation.Tab);
        _case.IsChecked = o.CaseSensitive; _word.IsChecked = o.WholeWord; _keep.IsChecked = o.KeepDelimiter; _delay.Text = o.DelayMs.ToString(); _method.SelectedIndex = (int)o.Method;
        _only.Text = string.Join(", ", o.OnlyApps); _except.Text = string.Join(", ", o.ExceptApps);
        _loading = false;
        Validate();
    }
    private void Touch() { if (_loading) return; Validate(); Changed?.Invoke(); }
    public void FocusTrigger() => _trigger.Focus();

    public bool Validate()
    {
        var msgs = new List<(string, bool)>();
        if (Trigger.Length > 0)
        {
            if (Options.Activation == Activation.None) msgs.Add(("Elige al menos una forma de activarlo.", true));
            msgs.AddRange(ConflictDetector.Check(new TriggerRule(Trigger, Options, this), Rules.All(Hub.Current, _self)).Select(c => (c.Message, c.Blocking)));
        }
        if (Hotkey.Length > 0 && KeyCombo.TryParse(Hotkey, out var k))
        {
            if (!k.IsValidGlobal) msgs.Add(("El atajo necesita Ctrl, Alt o Win.", true));
            bool Same(string h) => KeyCombo.TryParse(h, out var o) && o == k;
            if (Hub.Current.Settings.Hotkeys.Values.Any(Same) || Hub.Current.Snippets.All().Any(s => !_self(s) && Same(s.Hotkey)) || Hub.Current.Automations.All().Any(s => !_self(s) && Same(s.Hotkey))) msgs.Add(("Ese atajo ya se usa en QuickDock.", true));
        }
        _warn.Text = string.Join("\n", msgs.Select(m => m.Item1));
        _warn.Visibility = msgs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var bad = msgs.Any(m => m.Item2);
        _warn.SetResourceReference(TextBlock.ForegroundProperty, bad ? "Danger" : "Muted");
        return !bad;
    }
}
