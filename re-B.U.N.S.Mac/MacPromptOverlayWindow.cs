using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ReBuns;

/// <summary>Objective-C runtime calls for the overlay's NSWindow (click-through, above fullscreen apps).</summary>
static class ObjC
{
    const string Lib = "/usr/lib/libobjc.A.dylib";
    [DllImport(Lib)] public static extern IntPtr sel_registerName(string name);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr SendPtr(IntPtr obj, IntPtr sel);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern long SendLong(IntPtr obj, IntPtr sel);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendBool(IntPtr obj, IntPtr sel, [MarshalAs(UnmanagedType.I1)] bool v);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendNInt(IntPtr obj, IntPtr sel, nint v);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendNUInt(IntPtr obj, IntPtr sel, nuint v);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendRectBool(IntPtr obj, IntPtr sel, NSRect r, [MarshalAs(UnmanagedType.I1)] bool v);
    [StructLayout(LayoutKind.Sequential)] public struct NSRect { public double X, Y, W, H; }
    public static IntPtr Sel(string s) => sel_registerName(s);
}

/// <summary>
/// Experimental macOS port of the Windows button-prompt overlay window: a transparent, click-through window over the
/// game display that draws your key on each detected controller prompt, gliding with the same spring motion.
/// </summary>
public sealed class MacPromptOverlayWindow : Window
{
    readonly Func<Profile> _profile;
    readonly Canvas _canvas = new() { IsHitTestVisible = false };
    PromptSnapshot _pending;
    int _posted;
    string _lastSig, _layoutSig;
    IntPtr _nsWindow;
    int _placedDisplay = -1;
    double _k = 0.5; // points per display pixel

    sealed class Motion
    {
        public PadTarget Target;
        public double X, Y, U, W, TX, TY, PX, PY, VX, VY, StampMs, PStampMs, HDip;
        public bool HasPrev;
    }
    readonly List<Motion> _motion = new();
    static double NowMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    double _lastFrameMs;
    bool _animating;
    const double SpringOmega = 0.13, LeadMs = 35, BrakePx = 2, BrakeFactor = 0.3, SnapDip = 160;

    static readonly IBrush BadgeBg = new SolidColorBrush(Color.FromArgb(0xE0, 0x1E, 0x0E, 0x26));
    static readonly IBrush BadgeBorder = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3));
    static readonly IBrush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57));

    public MacPromptOverlayWindow(Func<Profile> profile)
    {
        _profile = profile;
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        IsHitTestVisible = false;
        Focusable = false;
        Width = 10; Height = 10;
        Content = _canvas;
        Opened += (_, _) => SetupNative();
        Closed += (_, _) => { StopAnimating(); MacScreen.ExcludeWindowId = 0; };
    }

    void SetupNative()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var h = TryGetPlatformHandle();
            if (h == null || h.Handle == IntPtr.Zero) { PromptLog.Write("Overlay: no native window handle"); return; }
            _nsWindow = string.Equals(h.HandleDescriptor, "NSWindow", StringComparison.OrdinalIgnoreCase)
                ? h.Handle : ObjC.SendPtr(h.Handle, ObjC.Sel("window"));
            if (_nsWindow == IntPtr.Zero) { PromptLog.Write($"Overlay: no NSWindow ({h.HandleDescriptor})"); return; }
            ObjC.SendBool(_nsWindow, ObjC.Sel("setIgnoresMouseEvents:"), true);   // clicks go through to the game
            ObjC.SendBool(_nsWindow, ObjC.Sel("setHasShadow:"), false);
            ObjC.SendNInt(_nsWindow, ObjC.Sel("setLevel:"), 1000);                 // screen-saver level: above fullscreen apps
            // can join all spaces | stationary | ignores cycle | fullscreen auxiliary
            ObjC.SendNUInt(_nsWindow, ObjC.Sel("setCollectionBehavior:"), (nuint)(1 | 16 | 64 | 256));
            MacScreen.ExcludeWindowId = (uint)ObjC.SendLong(_nsWindow, ObjC.Sel("windowNumber")); // detectors capture below it
            PromptLog.Write($"Overlay window ready (window #{MacScreen.ExcludeWindowId})");
        }
        catch (Exception ex) { PromptLog.Write("Overlay native setup failed", ex); }
    }

    /// <summary>Covers display <paramref name="index"/> exactly (Cocoa frame, bottom-left origin).</summary>
    void PlaceOn(int index)
    {
        if (!MacScreen.DisplayPoints(index, out double x, out double y, out double w, out double h, out double scale)) return;
        _k = 1.0 / Math.Max(0.1, scale);
        _placedDisplay = index;
        if (_nsWindow != IntPtr.Zero && MacScreen.DisplayPoints(0, out _, out _, out _, out double mainH, out _))
        {
            var r = new ObjC.NSRect { X = x, Y = mainH - (y + h), W = w, H = h };
            ObjC.SendRectBool(_nsWindow, ObjC.Sel("setFrame:display:"), r, true);
        }
        else { Position = new PixelPoint((int)x, (int)y); Width = w; Height = h; }
        _canvas.Width = w; _canvas.Height = h;
    }

    /// <summary>Thread-safe; coalesces so at most one dispatcher call is pending.</summary>
    public void Post(PromptSnapshot s)
    {
        Interlocked.Exchange(ref _pending, s);
        if (Interlocked.Exchange(ref _posted, 1) == 0)
            Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
    }

    void Apply()
    {
        Volatile.Write(ref _posted, 0);
        var s = Interlocked.Exchange(ref _pending, null);
        if (s == null) return;
        try { Render(s); }
        catch (Exception ex) { PromptLog.Write("Overlay render failed", ex); }
    }

    (string Text, bool Unmapped) LabelFor(PadTarget t, string scenario)
    {
        var all = _profile()?.Bindings?.Where(b => b.Target == t && !string.IsNullOrEmpty(b.Input)).ToList() ?? new List<Binding>();
        static bool IsAll(Binding b) => string.IsNullOrEmpty(b.Scenario) || b.Scenario.Equals("All", StringComparison.OrdinalIgnoreCase);
        var set = all.Where(b => !IsAll(b) && b.Scenario.Equals(scenario, StringComparison.OrdinalIgnoreCase)).ToList();
        if (set.Count == 0) set = all.Where(IsAll).ToList();
        if (set.Any(b => b.Activator == KeyActivator.Regular)) set = set.Where(b => b.Activator == KeyActivator.Regular).ToList();
        if (set.Count > 0)
            return (string.Join(" / ", set.Select(b => InputNames.Pretty(b.Input)).Distinct(StringComparer.OrdinalIgnoreCase).Take(2)), false);
        // A stick direction with no key bound is done with the mouse.
        string dir = t switch
        {
            PadTarget.RStickUp or PadTarget.LStickUp => "↑", PadTarget.RStickDown or PadTarget.LStickDown => "↓",
            PadTarget.RStickLeft or PadTarget.LStickLeft => "←", PadTarget.RStickRight or PadTarget.LStickRight => "→",
            PadTarget.RStickRotate => "⟳", PadTarget.RStickUpDown => "↕", _ => null
        };
        var stick = _profile()?.Mouse?.Stick ?? MouseStick.None;
        bool right = t is PadTarget.RStickUp or PadTarget.RStickDown or PadTarget.RStickLeft or PadTarget.RStickRight or PadTarget.RStickRotate or PadTarget.RStickUpDown;
        if (dir != null && stick != MouseStick.None && (stick == MouseStick.Right) == right) return ("Mouse " + dir, false);
        return ("?", true);
    }

    static Control Badge(string text, bool unmapped, double h)
    {
        var tb = new TextBlock
        {
            Text = text, FontWeight = FontWeight.ExtraBold, FontSize = Math.Max(10, h * 0.5),
            Foreground = unmapped ? Amber : Brushes.White, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };
        var b = new Border
        {
            Background = BadgeBg, BorderBrush = BadgeBorder, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(h * 0.25), Padding = new Thickness(h * 0.25, 0), Height = h, MinWidth = h,
            Child = tb, IsHitTestVisible = false
        };
        b.Measure(Size.Infinity);
        b.Width = Math.Max(h, b.DesiredSize.Width);
        return b;
    }

    void Render(PromptSnapshot s)
    {
        if (s.Hits.Length == 0 || s.TargetRect.IsEmpty)
        {
            if (_canvas.Children.Count > 0) _canvas.Children.Clear();
            _motion.Clear(); StopAnimating();
            _lastSig = null; _layoutSig = null;
            return;
        }
        int disp = MacAppSettings.Instance.DetectorDisplay;
        if (disp != _placedDisplay) PlaceOn(disp);
        double k = _k;

        var labels = s.Hits.Select(h => LabelFor(h.Target, s.Scenario)).ToArray();
        string sig = s.TargetRect + "|" + string.Join(";", s.Hits.Select((h, i) => $"{h.Target}:{h.Rect.Width}x{h.Rect.Height}@{Math.Round(h.Cx * 4)},{Math.Round(h.Cy * 4)}:{labels[i].Text}"));
        if (sig == _lastSig) return;
        _lastSig = sig;

        int n = s.Hits.Length;
        var match = new Motion[n];
        var used = new HashSet<Motion>();
        for (int i = 0; i < n; i++)
        {
            double cx = s.Hits[i].Cx * k, cy = s.Hits[i].Cy * k, bestD = SnapDip * SnapDip;
            foreach (var m in _motion)
            {
                if (m.Target != s.Hits[i].Target || used.Contains(m)) continue;
                double d = (m.TX - cx) * (m.TX - cx) + (m.TY - cy) * (m.TY - cy);
                if (d < bestD) { bestD = d; match[i] = m; }
            }
            if (match[i] != null) used.Add(match[i]);
        }
        var hDips = new double[n];
        for (int i = 0; i < n; i++)
        {
            double raw = Math.Max(18, s.Hits[i].Rect.Height * 1.05) * k;
            var m = match[i];
            hDips[i] = m != null && Math.Abs(raw - m.HDip) <= m.HDip * 0.10 ? m.HDip : Math.Round(raw * 2) / 2;
        }

        string layoutSig = k + "|" + string.Join(";", s.Hits.Select((h, i) => $"{h.Target}:{hDips[i]}:{labels[i].Text}"));
        bool sameOrder = _canvas.Children.Count == n && _motion.Count == n;
        for (int i = 0; sameOrder && i < n; i++) sameOrder = ReferenceEquals(match[i], _motion[i]);
        if (layoutSig == _layoutSig && sameOrder)
        {
            for (int i = 0; i < n; i++) Measure(_motion[i], s.Hits[i], k);
            StartAnimating();
            return;
        }
        _layoutSig = layoutSig;

        _canvas.Children.Clear();
        var motions = new List<Motion>(n);
        for (int i = 0; i < n; i++)
        {
            var badge = Badge(labels[i].Text, labels[i].Unmapped, hDips[i]);
            var m = match[i];
            if (m == null)
            {
                double cx = s.Hits[i].Cx * k, cy = s.Hits[i].Cy * k;
                m = new Motion { Target = s.Hits[i].Target, X = cx, Y = cy, TX = cx, TY = cy, StampMs = s.Hits[i].Stamp * 1000.0 / Stopwatch.Frequency };
            }
            else Measure(m, s.Hits[i], k);
            m.HDip = hDips[i];
            Canvas.SetLeft(badge, m.X - badge.Width / 2);
            Canvas.SetTop(badge, m.Y - badge.Height / 2);
            _canvas.Children.Add(badge);
            motions.Add(m);
        }
        _motion.Clear(); _motion.AddRange(motions);
        StartAnimating();
    }

    static void Measure(Motion m, PromptHit hit, double k)
    {
        double tx = hit.Cx * k, ty = hit.Cy * k;
        double stampMs = hit.Stamp * 1000.0 / Stopwatch.Frequency;
        if (stampMs <= m.StampMs) return;
        double dt = stampMs - m.StampMs;
        if (Math.Abs(tx - m.X) > SnapDip || Math.Abs(ty - m.Y) > SnapDip || dt >= 250)
        {
            if (Math.Abs(tx - m.X) > SnapDip || Math.Abs(ty - m.Y) > SnapDip) { m.X = tx; m.Y = ty; m.U = m.W = 0; }
            m.VX = m.VY = 0; m.HasPrev = false;
        }
        else
        {
            double rx = tx - (m.TX + m.VX * dt), ry = ty - (m.TY + m.VY * dt);
            if (rx * m.VX < 0 && Math.Abs(rx) > BrakePx) m.VX *= BrakeFactor;
            if (ry * m.VY < 0 && Math.Abs(ry) > BrakePx) m.VY *= BrakeFactor;
            bool two = m.HasPrev && stampMs - m.PStampMs < 500;
            double span = Math.Max(1, two ? stampMs - m.PStampMs : dt);
            double ix = (tx - (two ? m.PX : m.TX)) / span, iy = (ty - (two ? m.PY : m.TY)) / span;
            m.VX = m.VX * 0.5 + ix * 0.5;
            m.VY = m.VY * 0.5 + iy * 0.5;
            m.PX = m.TX; m.PY = m.TY; m.PStampMs = m.StampMs; m.HasPrev = true;
        }
        m.TX = tx; m.TY = ty; m.StampMs = stampMs;
    }

    static void Spring(ref double x, ref double v, double p, double pv, double dt)
    {
        double ex = x - p, ev = v - pv, e = Math.Exp(-SpringOmega * dt), c = ev + SpringOmega * ex;
        x = p + (ex + c * dt) * e;
        v = pv + (ev - c * SpringOmega * dt) * e;
    }

    void StartAnimating()
    {
        if (_animating) return;
        _animating = true;
        _lastFrameMs = NowMs();
        RequestAnimationFrame(OnFrame);
    }

    void StopAnimating() => _animating = false;

    void OnFrame(TimeSpan _)
    {
        if (!_animating) return;
        double now = NowMs();
        double dt = Math.Clamp(now - _lastFrameMs, 0, 100);
        _lastFrameMs = now;
        bool moving = false;
        for (int i = 0; i < _motion.Count && i < _canvas.Children.Count; i++)
        {
            var m = _motion[i];
            double age = now - m.StampMs;
            bool lead = age >= 0 && age < LeadMs;
            double la = Math.Clamp(age, 0, LeadMs);
            double px = m.TX + m.VX * la, py = m.TY + m.VY * la;
            Spring(ref m.X, ref m.U, px, lead ? m.VX : 0, dt);
            Spring(ref m.Y, ref m.W, py, lead ? m.VY : 0, dt);
            var b = (Control)_canvas.Children[i];
            Canvas.SetLeft(b, m.X - b.Width / 2); Canvas.SetTop(b, m.Y - b.Height / 2);
            if (Math.Abs(px - m.X) > 0.2 || Math.Abs(py - m.Y) > 0.2 || Math.Abs(m.U) + Math.Abs(m.W) > 0.002 || age < 150) moving = true;
        }
        if (moving) RequestAnimationFrame(OnFrame); else _animating = false;
    }
}
