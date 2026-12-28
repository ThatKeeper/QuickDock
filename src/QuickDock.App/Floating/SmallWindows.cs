using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickDock.App.Controls;
using QuickDock.Core.Expansion;
using QuickDock.Core.Models;
using QuickDock.Windows;

namespace QuickDock.App.Floating;

/// <summary>Aviso breve que no roba el foco.</summary>
public sealed class ToastWindow : FloatingWindow
{
    private readonly TextBlock _text = Ui.Text("");
    private readonly Button _action = new();
    private readonly DispatcherTimer _timer = new();
    private Action? _run;
    protected override bool HideOnBlur => false;

    public ToastWindow() : base("Aviso de QuickDock", 0, 0)
    {
        ShowActivated = false; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        _text.MaxWidth = 380; _text.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        _action.Margin = new(14, 0, 0, 0); _action.Focusable = false;
        _action.Click += (_, _) => { Hide(); _run?.Invoke(); };
        Body = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(16, 10, 12, 10), Children = { _text, _action } };
        SourceInitialized += (_, _) => WindowChromeHelper.NoActivate(Handle);
        _timer.Tick += (_, _) => { if (IsMouseOver) return; _timer.Stop(); Leave(); };
    }

    public void Show(string text, string? action, Action? run)
    {
        _text.Text = text; _run = run;
        _action.Content = action; _action.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        ClearValue(WidthProperty); SizeToContent = SizeToContent.WidthAndHeight;
        var (mx, my) = ScreenInfo.Mouse();
        var a = ScreenInfo.AreaAt(mx, my);
        new WindowInteropHelper(this).EnsureHandle();
        ScreenInfo.Move(Handle, a.Left + 10, a.Top + 10);
        var arrives = !IsVisible || _leaving; _leaving = false; StopSlide();
        WindowChromeHelper.Cloak(Handle, arrives);
        base.Show(); UpdateLayout();
        (_x, _y, _out) = ((int)((a.Left + a.Right - ActualWidth * a.Scale) / 2), (int)(a.Bottom - (ActualHeight + 28) * a.Scale), (int)((ActualHeight + 40) * a.Scale));
        SlideTo(_x, _y, arrives ? _out : 0, 700, Motion.Lively);
        WindowChromeHelper.Cloak(Handle, false);
        Motion.In(_text, y: arrives ? 0 : 12, delay: arrives ? 60 : 0); // si sustituye a otro, solo cambia el texto
        _timer.Stop(); _timer.Interval = TimeSpan.FromSeconds(action is null ? 1.6 + text.Length * 0.03 : 6); _timer.Start();
    }

    private int _x, _y, _out;
    private bool _leaving;
    /// <summary>Se va por donde vino, acelerando.</summary>
    private void Leave()
    {
        if (!Motion.Full) { Hide(); return; }
        _leaving = true;
        SlideTo(_x, _y + _out, -_out, 260, Falling, () => { if (_leaving) { _leaving = false; Hide(); } });
    }
    private static readonly System.Windows.Media.Animation.IEasingFunction Falling = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
}

public sealed class ConfirmWindow : FloatingWindow
{
    private enum Answer { Cancel, Yes, Other }
    private readonly TaskCompletionSource<Answer> _tcs = new();
    protected override PanelPosition Where => PanelPosition.Center;

    private ConfirmWindow(string title, string text, string yes, string? other = null) : base(title, 400, 0)
    {
        var ok = Ui.Button(yes, () => Finish(Answer.Yes), "Primary"); var no = Ui.Button("Cancelar", () => Finish(Answer.Cancel));
        var row = other is null ? Ui.Row(no, ok) : Ui.Row(no, Ui.Button(other, () => Finish(Answer.Other)), ok); row.HorizontalAlignment = HorizontalAlignment.Right; row.Margin = new(0, 18, 0, 0);
        Body = new StackPanel { Margin = new(20), Children = { Ui.Text(title, "Heading"), Ui.Text(text, "Muted", new(0, 8, 0, 0)), row } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Finish(Answer.Cancel); } };
        Loaded += (_, _) => no.Focus(); // la opción segura es la predeterminada
        Closed += (_, _) => _tcs.TrySetResult(Answer.Cancel);
    }
    private void Finish(Answer v) { _tcs.TrySetResult(v); Close(); }
    public override void Dismiss() => Finish(Answer.Cancel);
    public static async Task<bool> AskAsync(string title, string text, string yes) { var w = new ConfirmWindow(title, text, yes); w.Present(); return await w._tcs.Task == Answer.Yes; }
    /// <summary>Antes de salir de un editor con cambios.</summary>
    /// <returns>true si se puede seguir: se guardó o se descartó.</returns>
    public static async Task<bool> LeaveAsync(Func<bool> save, Action discard)
    {
        var w = new ConfirmWindow("Hay cambios sin guardar", "Puedes guardarlos o descartarlos para seguir. Con Cancelar, vuelves al editor.", "Guardar y seguir", "Descartar"); w.Present();
        switch (await w._tcs.Task) { case Answer.Yes: return save(); case Answer.Other: discard(); return true; default: return false; }
    }
}

/// <summary>Pide un texto corto: nombre de carpeta, etiquetas, nombre de secuencia.</summary>
public sealed class PromptWindow : FloatingWindow
{
    private readonly TaskCompletionSource<string?> _tcs = new();
    private readonly TextBox _box = new();
    protected override PanelPosition Where => PanelPosition.Center;
    private PromptWindow(string title, string value, string hint, bool multiline) : base(title, multiline ? 520 : 400, 0)
    {
        _box.Text = value; _box.Margin = new(0, 10, 0, 0); AutomationProperties.SetName(_box, title);
        if (multiline) { _box.SetResourceReference(StyleProperty, "Area"); _box.Height = 240; }
        Body = Ui.Stack(new StackPanel { Margin = new(20, 18, 20, 16), Children = { Ui.Text(title, "Heading"), Ui.Text(hint, "Muted", new(0, 4, 0, 0)), _box } },
            Footer((multiline ? "Ctrl+Enter" : "Enter", "Guardar"), ("Esc", "Cancelar")));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Finish(null); }
            else if (e.Key == Key.Enter && (!multiline || Keyboard.Modifiers == ModifierKeys.Control)) { e.Handled = true; Finish(_box.Text); }
        };
        Loaded += (_, _) => { _box.Focus(); if (multiline) _box.CaretIndex = _box.Text.Length; else _box.SelectAll(); };
        Closed += (_, _) => _tcs.TrySetResult(null);
    }
    protected override bool HideOnBlur => false;
    private void Finish(string? v) { _tcs.TrySetResult(v); Close(); }
    public override void Dismiss() => Finish(null);
    public static Task<string?> AskAsync(string title, string value = "", string hint = "", bool multiline = false) { var w = new PromptWindow(title, value, hint, multiline); w.Present(); return w._tcs.Task; }
}

/// <summary>Formulario de una plantilla. No se cierra al perder el foco: se perdería lo escrito.</summary>
public sealed class FormWindow : FloatingWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> _tcs = new();
    private readonly List<(FieldSpec Spec, FrameworkElement Input, TextBlock Error)> _rows = [];
    protected override bool HideOnBlur => false;

    public FormWindow(string title, IReadOnlyList<FieldSpec> fields) : base(title, 420, 0)
    {
        var panel = new StackPanel { Margin = new(20, 16, 20, 18) };
        panel.Children.Add(Ui.Text(title, "Heading"));
        foreach (var f in fields)
        {
            FrameworkElement input = f.Choices.Count > 0 ? new ComboBox { ItemsSource = f.Choices, SelectedItem = f.Default }
                : new TextBox { Text = f.Default, AcceptsReturn = f.Name == "firma", TextWrapping = TextWrapping.Wrap, MaxHeight = 120 };
            var error = Ui.Text("Este campo es obligatorio", null, new(0, 4, 0, 0)).Res(TextBlock.ForegroundProperty, "Danger");
            error.FontSize = 12; error.Visibility = Visibility.Collapsed;
            panel.Children.Add(Ui.Field(f.Label + (f.Required ? "" : " (opcional)"), input, f.IsProfile ? "Se guardará en tus datos personales" : null));
            panel.Children.Add(error);
            _rows.Add((f, input, error));
        }
        Body = Ui.Stack(new ScrollViewer { Content = panel, MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
            Footer(("Enter", "Insertar"), ("Shift+Enter", "Otra línea"), ("Tab", "Siguiente"), ("Esc", "Cancelar")));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Finish(null); }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Shift && Keyboard.FocusedElement is TextBox t)
            {
                e.Handled = true; var i = t.SelectionStart; t.SelectedText = "\n"; t.SelectionLength = 0; t.CaretIndex = i + 1;
            }
            else if (e.Key == Key.Enter && Keyboard.FocusedElement is not (ComboBoxItem or ComboBox { IsDropDownOpen: true })) { e.Handled = true; Submit(); }
        };
        Loaded += (_, _) => { _rows[0].Input.Focus(); if (_rows[0].Input is TextBox t) t.SelectAll(); };
        Closed += (_, _) => _tcs.TrySetResult(null);
    }

    private void Submit()
    {
        var values = _rows.ToDictionary(r => r.Spec.Name, r => r.Input is TextBox t ? t.Text : (string)((ComboBox)r.Input).SelectedItem, StringComparer.OrdinalIgnoreCase);
        FrameworkElement? bad = null;
        foreach (var r in _rows)
        {
            var missing = r.Spec.Required && string.IsNullOrWhiteSpace(values[r.Spec.Name]);
            r.Error.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
            if (missing) bad ??= r.Input;
        }
        if (bad is not null) { bad.Focus(); return; }
        Finish(values);
    }
    private void Finish(IReadOnlyDictionary<string, string>? v) { _tcs.TrySetResult(v); Close(); }
    public override void Dismiss() => Finish(null);
    public Task<IReadOnlyDictionary<string, string>?> AskAsync() { Present(); return _tcs.Task; }
}

public sealed class QuickSnippetWindow : FloatingWindow
{
    private readonly TextBox _name = new(), _trigger = new(), _content = new();
    private readonly TextBlock _warn = Ui.Text("", null, new(0, 8, 0, 0));
    protected override bool HideOnBlur => false;

    public QuickSnippetWindow(string content) : base("Nuevo snippet", 460, 0)
    {
        _content.SetResourceReference(StyleProperty, "Area"); _content.Height = 130; _content.Text = content;
        _trigger.SetResourceReference(FontFamilyProperty, "Mono"); _trigger.Tag = "firma2:"; _name.Tag = "Qué es, para encontrarlo luego";
        _warn.FontSize = 12;
        _trigger.TextChanged += (_, _) => Check();
        Body = Ui.Stack(new StackPanel { Margin = new(20, 16, 20, 18), Children = { Ui.Text("Nuevo snippet", "Heading"), Ui.Field("Disparador", _trigger), _warn, Ui.Field("Nombre", _name), Ui.Field("Contenido", _content, "Admite {date}, {clipboard}, {cursor} y campos como {nombre}.") } },
            Footer(("Ctrl+Enter", "Guardar"), ("Esc", "Cancelar")));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.Enter && (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.FocusedElement != _content)) { e.Handled = true; Save(); }
        };
        Loaded += (_, _) => _trigger.Focus();
    }
    public void Open() => Present();
    public override void Dismiss() => Close();

    private bool Check()
    {
        var c = _trigger.Text.Length == 0 ? [] : ConflictDetector.Check(new TriggerRule(_trigger.Text, new(), this), Services.Rules.All(Hub));
        _warn.Text = string.Join("\n", c.Select(x => x.Message));
        _warn.SetResourceReference(TextBlock.ForegroundProperty, c.Any(x => x.Blocking) ? "Danger" : "Muted");
        _warn.Visibility = c.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return !c.Any(x => x.Blocking);
    }
    private void Save()
    {
        if (!Check()) { _trigger.Focus(); return; }
        if (_content.Text.Length == 0) { _content.Focus(); return; }
        var name = _name.Text.Trim().Length > 0 ? _name.Text.Trim() : _trigger.Text.Length > 0 ? _trigger.Text : _content.Text.Split('\n')[0] is var l && l.Length > 40 ? l[..40] : l;
        Hub.Snippets.Save(new Snippet { Name = name, Trigger = _trigger.Text, Content = _content.Text.ReplaceLineEndings("\n") });
        Close();
        Hub.Toast(_trigger.Text.Length > 0 ? $"Guardado. Escribe {_trigger.Text} para usarlo" : "Snippet guardado");
    }
}
