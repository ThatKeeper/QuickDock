using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace QuickDock.Windows;

public static class SecureField
{
    /// <summary>¿El foco está en un campo de contraseña? Se consulta solo cuando un disparador coincide.</summary>
    public static bool IsFocused()
    {
        var t = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        var g = new Native.GUITHREADINFO { cbSize = Marshal.SizeOf<Native.GUITHREADINFO>() };
        if (Native.GetGUIThreadInfo(t, ref g) && g.hwndFocus != 0)
        {
            var cls = new StringBuilder(64);
            Native.GetClassNameW(g.hwndFocus, cls, cls.Capacity);
            if (cls.ToString().Contains("edit", StringComparison.OrdinalIgnoreCase) && !cls.ToString().Contains("rich", StringComparison.OrdinalIgnoreCase))
                return (Native.GetWindowLongPtr(g.hwndFocus, -16) & 0x20) != 0;
        }
        // Navegadores y marcos modernos: UI Automation, con límite de tiempo por si la app no responde
        var q = Task.Run(() =>
        {
            try { return AutomationElement.FocusedElement?.Current.IsPassword ?? false; }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException) { return false; }
        });
        return q.Wait(400) && q.Result;
    }
}
