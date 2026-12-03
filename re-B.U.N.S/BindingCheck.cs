namespace ReBuns;

/// <summary>Finds bindings that fight each other: one key doing two things at once, two keys on one action, keys swallowed by a hotkey.</summary>
public static class BindingCheck
{
    public sealed record Issue(string Text, bool Serious, string[] Inputs);

    static string Sc(Binding b) => string.IsNullOrEmpty(b.Scenario) ? "All" : b.Scenario;

    public static List<Issue> Run(Profile p, string onlyInput = null)
    {
        var list = new List<Issue>();
        if (p == null) return list;
        var s = AppSettings.Instance;
        var hot = new (string Key, string Name)[]
        {
            (s.HotkeyOnFoot, "On Foot scenario hotkey"), (s.HotkeyVehicles, "Vehicles scenario hotkey"), (s.HotkeyMelee, "Melee scenario hotkey"),
            (s.HotkeyAiming, "Aiming scenario hotkey"), (s.HotkeyBicycle, "Bicycle scenario hotkey"), (s.HotkeyAircraft, "Aircraft scenario hotkey"),
            (s.HotkeyLock, "Lock / Unlock hotkey"), (s.HotkeyStop, "Stop hotkey"), (s.HotkeyStickHold, "Stick-hold hotkey")
        };
        var binds = p.Bindings.Where(b => b.Target != PadTarget.None && !string.IsNullOrEmpty(b.Input)).ToList();

        // 1) a hotkey is consumed by the app, so a binding on the same key never fires
        foreach (var b in binds)
            foreach (var (key, name) in hot)
                if (!string.IsNullOrEmpty(key) && InputNames.SameKey(b.Input, key))
                    list.Add(new Issue($"{InputNames.Pretty(b.Input)} is the {name}, so its binding to {b.Target} ({Sc(b)}) never fires. Change the hotkey or the binding.", true, new[] { b.Input }));

        foreach (var sc in binds.GroupBy(Sc, StringComparer.OrdinalIgnoreCase))
        {
            // 2) one key (same trigger) doing two things at once
            foreach (var g in sc.Where(b => b.Activator == KeyActivator.Regular).GroupBy(b => b.Input, StringComparer.OrdinalIgnoreCase))
            {
                var targets = g.Select(b => b.Target).Distinct().ToList();
                if (targets.Count > 1)
                    list.Add(new Issue($"[{sc.Key}] {InputNames.Pretty(g.Key)} presses {string.Join(" + ", targets)} at the same time.", true, new[] { g.Key }));
            }
            // 3) two keys on one action (often on purpose, e.g. W and Up)
            foreach (var g in sc.Where(b => b.Activator == KeyActivator.Regular).GroupBy(b => b.Target))
            {
                var keys = g.Select(b => b.Input).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (keys.Count > 1)
                    list.Add(new Issue($"[{sc.Key}] {g.Key} is bound to {string.Join(" and ", keys.Select(InputNames.Pretty))}. Fine if you meant it.", false, keys.ToArray()));
            }
        }

        if (onlyInput != null) list = list.Where(i => i.Inputs.Any(x => InputNames.SameKey(x, onlyInput))).ToList();
        return list;
    }
}
