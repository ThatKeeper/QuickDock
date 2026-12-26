using QuickDock.Core.Expansion;

namespace QuickDock.App.Services;

public static class Rules
{
    /// <summary>Todos los disparadores activos, de snippets y automatizaciones, para detectar conflictos.</summary>
    public static List<TriggerRule> All(Hub hub, Func<object, bool>? except = null) =>
        [.. hub.Snippets.All().Where(s => s.Enabled && s.Trigger.Length > 0 && except?.Invoke(s) != true).Select(s => new TriggerRule(s.Trigger, s.Options, s)),
         .. hub.Automations.All().Where(a => a.Enabled && a.Trigger.Length > 0 && except?.Invoke(a) != true).Select(a => new TriggerRule(a.Trigger, a.Options, a))];
}
