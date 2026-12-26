using QuickDock.App.Floating;
using QuickDock.Core.Tools;
using QuickDock.Windows;

namespace QuickDock.App.Services;

/// <summary>Cuentagotas global: lupa junto al cursor, clic para capturar y Esc para salir.</summary>
public sealed class Eyedropper(Hub hub) : IDisposable
{
    private ScreenPicker? _picker; private MagnifierWindow? _lens; private Action<Rgba>? _then; private int _count;
    public event Action<Rgba>? Picked;

    /// <param name="then">Recibe el color en lugar de copiarlo.</param>
    public void Pick(Action<Rgba>? then = null)
    {
        if (_picker is { Active: true }) { _picker.Cancel(); return; }
        _then = then; _count = 0;
        if (_picker is null)
        {
            _picker = new(); _picker.Moved += s => (_lens ??= new()).Follow(s); _picker.Ended += () => _lens?.Hide();
            _picker.Picked += (s, more) =>
            {
                var c = s.Color; hub.History.Add("color", c.Hex, c.Hex); _count++; Picked?.Invoke(c);
                if (_then is not null) _then(c); else hub.Publish(c.Hex, more ? $"{c.Hex} · {_count} capturados" : $"Copiado: {c.Hex}");
            };
        }
        if (!_picker.Start()) hub.Toast("Windows no dejó activar el cuentagotas. Inténtalo de nuevo.");
    }
    public void Dispose() { _picker?.Dispose(); _lens?.Close(); }
}
