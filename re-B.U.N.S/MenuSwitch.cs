namespace ReBuns;

/// <summary>
/// Menus (pause, map, settings, phone, Xbox guide) use the On Foot controls (shared by Windows and macOS).
/// A menu seen in a row for ~0.6 s switches to On Foot and remembers the scenario it came from; once the menu is gone
/// for ~0.6 s that scenario comes back - unless the player picked another scenario meanwhile.
/// The weapon wheel is its own model class and never counts as a menu (switching while its key is held could close it).
/// </summary>
public sealed class MenuSwitch
{
    public const string Foot = "On Foot";
    const int N = 3;                     // checks in a row (the detector runs ~5 a second)
    const double Enter = 0.85, Leave = 0.3;
    int _in, _out;
    string _from;                        // scenario to restore, null = nothing switched

    public bool InMenu { get; private set; }

    public void Reset() { _in = _out = 0; _from = null; InMenu = false; }

    /// <summary>
    /// Model logits -> (vehicle vs on foot, menu). Classes: 0 on foot, 1 vehicle, 2 menu, 3 weapon wheel
    /// (an older 2-class model has no menu).
    /// </summary>
    public static (double Vehicle, double Menu) FromLogits(float[] l)
    {
        double veh = 1.0 / (1.0 + Math.Exp(l[0] - l[1]));
        if (l.Length < 3) return (veh, 0);
        double mx = double.MinValue; foreach (var v in l) mx = Math.Max(mx, v);
        double sum = 0; foreach (var v in l) sum += Math.Exp(v - mx);
        return (veh, Math.Exp(l[2] - mx) / sum);
    }

    /// <summary>One detector check. True = a menu is showing (skip the vehicle decision for this frame).</summary>
    public bool Step(double pMenu, string current, Action<string> setScenario, Action<string> log)
    {
        if (!InMenu)
        {
            _in = pMenu >= Enter ? _in + 1 : 0;
            if (_in < N) return pMenu >= Enter; // a possible menu frame: don't let it vote on vehicle / on foot either
            InMenu = true; _out = 0;
            if (!string.Equals(current, Foot, StringComparison.OrdinalIgnoreCase))
            {
                _from = current;
                setScenario(Foot);
                log?.Invoke($"menu ({pMenu:P0}) -> {Foot} (was {current})");
            }
            else _from = null;
            return true;
        }
        _out = pMenu <= Leave ? _out + 1 : 0;
        if (_out < N) return true;
        InMenu = false; _in = 0;
        if (_from != null && string.Equals(current, Foot, StringComparison.OrdinalIgnoreCase))
        {
            setScenario(_from);
            log?.Invoke($"menu closed -> back to {_from}");
        }
        _from = null;
        return false;
    }
}
