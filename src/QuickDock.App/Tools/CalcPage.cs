using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using QuickDock.App.Controls;
using QuickDock.Core.Launcher;
using QuickDock.Core.Models;
using QuickDock.Core.Tools;

namespace QuickDock.App.Tools;

public sealed class CalcState { public bool Degrees { get; set; } public bool Scientific { get; set; } public int Group { get; set; } public int From { get; set; } public int To { get; set; } = 3; }

public sealed class CalcPage : ToolPage
{
    private readonly CalcState _s = Hub.State.Get<CalcState>("calc"); private readonly TextBox _in = new() { FontSize = 24, Tag = "0", Padding = new(14, 10, 14, 4), HorizontalContentAlignment = HorizontalAlignment.Right, BorderThickness = new(0), Background = System.Windows.Media.Brushes.Transparent }; private readonly TextBlock _out = Ui.Text("", "Title", new(14, 0, 16, 12)); private double _ans; private bool _fresh;
    private readonly Grid _keys = new(); private readonly StackPanel _hist = new(); private readonly TextBox _uv = new() { Text = "1" }, _ur = new() { IsReadOnly = true }; private readonly StackPanel _units = new(); private bool _onlyFav;

    public CalcPage() : base("calc")
    {
        _in.Res(FontFamilyProperty, "Mono"); _out.TextAlignment = TextAlignment.Right; _out.FontSize = 30; AutomationProperties.SetName(_in, "Operación"); AutomationProperties.SetLiveSetting(_out, AutomationLiveSetting.Polite); _in.TextChanged += (_, _) => Live();
        _in.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Equals(); } else if (e.Key == Key.Escape && _in.Text.Length > 0) { e.Handled = true; _in.Clear(); } else if (_fresh && e.Key is Key.Up) { e.Handled = true; if (Hub.History.List("calc", 1).FirstOrDefault() is { } h) Put(h.Input, true); } };
        _in.PreviewTextInput += (_, e) => { if (_fresh && _in.SelectionLength == 0 && _in.CaretIndex == _in.Text.Length) { _fresh = false; if (e.Text.Length > 0 && "+-*/^%×÷!".Contains(e.Text[0])) return; _in.Clear(); } };
        var mode = Ui.Chips(["Básica", "Científica"], _s.Scientific ? 1 : 0, i => { _s.Scientific = i == 1; Save(); Keys(); }); mode.VerticalAlignment = VerticalAlignment.Center;
        var left = new DockPanel { Children = { new StackPanel { Children = { Ui.Card(Ui.Stack(_in, _out), 0) } }.Dock(Dock.Top), _keys.Gap(0, 12) } }; _keys.MaxHeight = 460; _keys.VerticalAlignment = VerticalAlignment.Top;
        var clear = Ui.Button("\uE74D", () => Hub.History.Clear("calc"), "IconButton", "Vaciar el historial. Los favoritos se quedan"); var fav = Ui.Button("\uE734", () => { }, "IconButton", "Ver solo favoritos"); fav.Click += (_, _) => { _onlyFav = !_onlyFav; fav.Content = _onlyFav ? "\uE735" : "\uE734"; Fill(); };
        var right = new StackPanel { Margin = new(28, 0, 12, 0), Children = { Ui.Text("Convertir unidades", "Heading", new(0, 0, 0, 2)), _units, Ui.Rule(18, 10), new DockPanel { Children = { Ui.Row(fav, clear).Dock(Dock.Right), Ui.Text("Historial", "Heading", new(0, 6, 0, 0)) } }, _hist } };
        var g = new Grid { ColumnDefinitions = { new() { Width = new(5, GridUnitType.Star), MaxWidth = 560 }, new() { Width = new(4, GridUnitType.Star) } }, Children = { left, new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.At(1) } };
        Content = new DockPanel { Children = { Head(mode), g } }; _uv.TextChanged += (_, _) => Convert(); Keys(); Units_(); Loaded += (_, _) => { Hub.History.Changed += Changed; Fill(); }; Unloaded += (_, _) => Hub.History.Changed -= Changed;
    }
    public override void Enter(string? sub) { if (double.TryParse(Hub.History.List("calc", 1).FirstOrDefault()?.Output, NumberStyles.Any, CultureInfo.CurrentCulture, out var a)) _ans = a; Dispatcher.BeginInvoke(() => _in.Focus()); }
    private void Changed(string t) { if (t == "calc") Dispatcher.BeginInvoke(Fill); }
    private void Save() => Hub.State.Set("calc", _s);

    private void Put(string s, bool all = false) { if (all) _in.Text = s; else { if (_fresh && !"+-×÷^%!".Contains(s[0])) _in.Clear(); _in.SelectedText = s; _in.CaretIndex += s.Length; _in.SelectionLength = 0; } _fresh = false; if (all) _in.CaretIndex = _in.Text.Length; _in.Focus(); }
    private void Live()
    {
        _out.Res(TextBlock.ForegroundProperty, "Muted"); var t = _in.Text.Trim(); _out.FontSize = 30; if (t.Length == 0) { _out.Text = ""; return; }
        if (Units.Parse(t) is { } u) { _out.Text = $"{Calculator.Format(u.Result)} {u.To.Symbol}"; return; } _out.Text = Calculator.TryEvaluate(t, out var v, _s.Degrees, _ans) ? "= " + Calculator.Format(v) : ""; if (_out.Text.Length == 0) { _out.Text = " "; }
    }
    private void Equals()
    {
        var t = _in.Text.Trim(); if (t.Length == 0) return; string r;
        try { if (Units.Parse(t) is { } u) r = $"{Calculator.Format(u.Result)} {u.To.Symbol}"; else { _ans = Calculator.Evaluate(t, _s.Degrees, _ans); r = Calculator.Format(_ans); } }
        catch (FormatException e) { _out.Text = e.Message; _out.FontSize = 16; _out.Res(TextBlock.ForegroundProperty, "Danger"); return; }
        Hub.History.Add("calc", t, r); if (Units.Parse(t) is null) { _in.Text = r; _in.CaretIndex = r.Length; } _out.Text = "= " + r; _out.Res(TextBlock.ForegroundProperty, "Text"); _fresh = true;
    }

    private void Keys()
    {
        _keys.Children.Clear(); _keys.ColumnDefinitions.Clear(); _keys.RowDefinitions.Clear(); var dot = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        string[][] basic = [["C", "(", ")", "÷"], ["7", "8", "9", "×"], ["4", "5", "6", "-"], ["1", "2", "3", "+"], ["%", "0", dot, "="]];
        string[][] sci = [[_s.Degrees ? "Grados" : "Radianes", "sin", "cos", "tan"], ["x²", "asin", "acos", "atan"], ["xʸ", "√", "∛", "n!"], ["log", "ln", "eˣ", "|x|"], ["π", "e", "ans", "⌫"]];
        var rows = basic.Select((b, i) => _s.Scientific ? sci[i].Concat(b).ToArray() : b).ToArray(); for (var c = 0; c < rows[0].Length; c++) _keys.ColumnDefinitions.Add(new()); if (!_s.Scientific) rows[0] = ["C", "⌫", "( )", "÷"];
        for (var y = 0; y < rows.Length; y++)
        {
            _keys.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star), MinHeight = 46, MaxHeight = 72 });
            for (var x = 0; x < rows[y].Length; x++) { var k = rows[y][x]; var b = Ui.Button(k, () => Key_(k), k == "=" ? "Primary" : char.IsDigit(k[0]) || k == dot ? null : "Quiet", Tip(k)); b.Margin = new(3); b.Padding = new(2); b.FontSize = k.Length > 3 ? 12 : 16; b.Height = 56; b.Focusable = false; b.HorizontalContentAlignment = HorizontalAlignment.Center; _keys.Children.Add(b.At(x, y)); }
        }
    }
    private static string? Tip(string k) => k switch { "C" => "Borrar todo (Esc)", "⌫" => "Borrar lo último", "%" => "Porcentaje: 200 + 10 %", "ans" => "Último resultado", "Grados" or "Radianes" => "Cambiar la unidad de los ángulos", "n!" => "Factorial", "log" => "Logaritmo decimal", "ln" => "Logaritmo natural", _ => null };
    private void Key_(string k)
    {
        switch (k)
        {
            case "C": _in.Clear(); _in.Focus(); break; case "=": Equals(); break; case "Grados": case "Radianes": _s.Degrees = !_s.Degrees; Save(); Keys(); Live(); break;
            case "⌫": _fresh = false; if (_in.SelectionLength > 0) _in.SelectedText = ""; else if (_in.CaretIndex is > 0 and var i) { _in.Text = _in.Text.Remove(i - 1, 1); _in.CaretIndex = i - 1; } _in.Focus(); break;
            case "( )": var before = _in.Text[.._in.CaretIndex]; Put(before.Count(c => c == '(') > before.Count(c => c == ')') && before.Length > 0 && (char.IsLetterOrDigit(before[^1]) || before[^1] is ')' or '%' or '!') ? ")" : "("); break;
            case "x²": Put("^2"); break; case "xʸ": Put("^"); break; case "√": Put("sqrt("); break; case "∛": Put("cbrt("); break; case "n!": Put("!"); break; case "eˣ": Put("exp("); break; case "|x|": Put("abs("); break;
            case "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "log" or "ln": Put(k + "("); break; case "π": Put("pi"); break; default: Put(k); break;
        }
    }

    private void Units_()
    {
        _units.Children.Clear(); var g = Units.Groups[Math.Clamp(_s.Group, 0, Units.Groups.Count - 1)]; _s.From = Math.Clamp(_s.From, 0, g.Items.Length - 1); _s.To = Math.Clamp(_s.To, 0, g.Items.Length - 1); var names = g.Items.Select(u => $"{u.Name} ({u.Symbol})").ToList();
        _units.Children.Add(Ui.Field("Magnitud", Ui.Combo(Units.Groups.Select(x => x.Name), _s.Group, i => { _s.Group = i; _s.From = 0; _s.To = 1; Save(); Units_(); })));
        foreach (var t in new[] { _uv, _ur }) (t.Parent as Panel)?.Children.Remove(t); var swap = Ui.Button("\uE8AB", () => { (_s.From, _s.To) = (_s.To, _s.From); Save(); Units_(); }, "IconButton", "Intercambiar"); swap.VerticalAlignment = VerticalAlignment.Bottom;
        Grid Line(string label, TextBox v, int sel, Action<int> set) => new() { ColumnDefinitions = { new(), new() { Width = new(10) }, new() { Width = new(1.4, GridUnitType.Star) } }, Children = { Ui.Field(label, v), Ui.Field("Unidad", Ui.Combo(names, sel, set)).At(2) } };
        _units.Children.Add(Line("De", _uv, _s.From, i => { _s.From = i; Save(); Convert(); })); _units.Children.Add(Line("A", _ur, _s.To, i => { _s.To = i; Save(); Convert(); }));
        _units.Children.Add(Ui.Row(swap, Ui.Button("Copiar", () => { if (_ur.Text.Length > 0) { Hub.History.Add("calc", $"{_uv.Text} {g.Items[_s.From].Symbol} a {g.Items[_s.To].Symbol}", $"{_ur.Text} {g.Items[_s.To].Symbol}"); Hub.Publish(_ur.Text, $"Copiado: {_ur.Text}"); } })).Gap(0, 10)); Convert();
    }
    private void Convert() { var g = Units.Groups[_s.Group]; _ur.Text = Calculator.TryEvaluate(_uv.Text, out var v) || double.TryParse(_uv.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out v) ? Calculator.Format(Units.Convert(v, g.Items[_s.From], g.Items[_s.To])) : ""; }

    private void Fill()
    {
        _hist.Children.Clear(); var all = Hub.History.List("calc", 60, _onlyFav); if (all.Count == 0) { _hist.Children.Add(Ui.Text(_onlyFav ? "Sin favoritos todavía." : "Tus cálculos aparecerán aquí, también los del lanzador.", "Muted", new(0, 6, 0, 0))); return; }
        foreach (var h in all)
        {
            var star = Ui.Button(h.Favorite ? "\uE735" : "\uE734", () => Hub.History.SetFavorite(h, !h.Favorite), "IconButton", h.Favorite ? "Quitar de favoritos" : "Favorito"); var copy = Ui.Button("\uE8C8", () => Hub.Publish(h.Output, "Copiado: " + h.Output), "IconButton", "Copiar resultado"); var del = Ui.Button("\uE711", () => Hub.History.Delete(h), "IconButton", "Quitar");
            var main = Ui.Button($"Recuperar {h.Input}", () => Put(h.Input, true), "Quiet"); var r = Ui.Text(h.Output); r.Res(TextBlock.FontFamilyProperty, "Mono"); var i = Ui.Text(h.Input, "Muted"); i.TextTrimming = r.TextTrimming = TextTrimming.CharacterEllipsis; i.TextWrapping = r.TextWrapping = TextWrapping.NoWrap; main.Content = Ui.Stack(i, r); main.HorizontalContentAlignment = HorizontalAlignment.Stretch; main.Padding = new(8, 5, 8, 5);
            _hist.Children.Add(new DockPanel { Children = { Ui.Row(copy, star, del).Dock(Dock.Right), main } });
        }
    }
}
