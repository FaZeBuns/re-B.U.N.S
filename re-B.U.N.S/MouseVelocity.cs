namespace ReBuns;

/// <summary>
/// Mouse speed for the look stick, measured over a short rolling window (shared by Windows and macOS).
/// Replaces the old exponential filter + "mouse stopped" cutoff: that one lagged by the whole smoothing time and,
/// on Windows, its stop check ran on a 16 ms clock, so the stick kept coasting 17-31 ms after the mouse stopped -
/// with the anti-deadzone floor that tail added a fixed extra nudge to every small correction.
/// Here every count contributes for exactly one window and then stops: half the delay of the old filter for the
/// same smoothing setting, no coasting, and the turn stays proportional to how far the mouse moved.
/// The window adapts to the mouse's report rate (a 125 Hz mouse reports every 8 ms) so slow mice don't stutter.
/// </summary>
public sealed class MouseVelocity
{
    readonly Queue<(double T, int X, int Y)> _q = new();
    long _sx, _sy;
    double _lastMove = -1, _gap = 4; // ms between mouse reports while moving (smoothed)

    /// <summary>The averaging window last used (ms).</summary>
    public double Window { get; private set; } = 12;

    /// <summary>
    /// A movement shorter than this still holds the stick this long: the game (and a cloud stream polling the pad
    /// once per 60 fps frame = 16.7 ms) could otherwise miss a tiny correction completely.
    /// </summary>
    const double MinPulseMs = 17;
    double _burstStart = -1, _lvx, _lvy;

    public void Reset() { _q.Clear(); _sx = _sy = 0; _burstStart = -1; }

    /// <summary>Adds this tick's mouse counts (<paramref name="nowMs"/> = precise clock) and returns counts per ms.</summary>
    public (double X, double Y) Step(double nowMs, int dx, int dy, double smoothingMs)
    {
        if (dx != 0 || dy != 0)
        {
            if (_lastMove >= 0)
            {
                double g = nowMs - _lastMove;
                if (g < 50) _gap = _gap * 0.85 + g * 0.15; // ignore pauses between movements
            }
            _lastMove = nowMs;
            if (_q.Count == 0 && _burstStart < 0) _burstStart = nowMs;
            _q.Enqueue((nowMs, dx, dy)); _sx += dx; _sy += dy;
        }
        // At least one 60 fps frame: a tiny twitch is then spread over the frame instead of measured over a
        // shorter window and stretched (which turned ~40% further than the mouse moved and felt touchy).
        Window = Math.Clamp(Math.Max(smoothingMs, 2.5 * _gap), MinPulseMs, 60.0);
        while (_q.Count > 0 && _q.Peek().T <= nowMs - Window) { var o = _q.Dequeue(); _sx -= o.X; _sy -= o.Y; }
        if (_q.Count > 0)
        {
            _lvx = _sx / Window; _lvy = _sy / Window;
            return (_lvx, _lvy);
        }
        if (_burstStart >= 0 && nowMs - _burstStart < MinPulseMs) return (_lvx, _lvy); // short nudge: hold it one frame
        _burstStart = -1;
        return (0, 0);
    }
}
