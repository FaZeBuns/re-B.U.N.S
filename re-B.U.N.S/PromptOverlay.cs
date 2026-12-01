using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Cv = OpenCvSharp;
using Drw = System.Drawing;

namespace ReBuns;

// ============================================================================================
// Button Prompt Overlay: detects the game's on-screen controller prompts (A / RB / LT ...) by
// template matching and draws the user's mapped keyboard / mouse key on top of them.
// ============================================================================================

static class PromptLog
{
    static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "crash.log");

    public static void Write(string what, Exception ex = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.Now}: [PromptOverlay] {what}{(ex != null ? "\n" + ex : "")}\n");
        }
        catch { }
    }
}

static class OvNative
{
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc fn, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11; // Windows 10 2004+: window is left out of screen captures
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.RECT r, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref uint size);

    /// <summary>Places a window at a physical-pixel rectangle, topmost, without activating it.</summary>
    public static void SetTopmostPx(IntPtr hwnd, Drw.Rectangle r) =>
        SetWindowPos(hwnd, HWND_TOPMOST, r.X, r.Y, r.Width, r.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
}

/// <summary>Top-level window enumeration helpers (physical-pixel rects via DWM extended frame bounds).</summary>
static class WinInfo
{
    const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;

    static string ExeOf(uint pid, Dictionary<uint, string> cache)
    {
        if (cache.TryGetValue(pid, out var cached)) return cached;
        string name = "";
        IntPtr h = OvNative.OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(520);
                uint n = (uint)sb.Capacity;
                if (OvNative.QueryFullProcessImageName(h, 0, sb, ref n)) name = Path.GetFileName(sb.ToString());
            }
            finally { OvNative.CloseHandle(h); }
        }
        cache[pid] = name;
        return name;
    }

    static bool Cloaked(IntPtr h) => OvNative.DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int v, 4) == 0 && v != 0;

    static Drw.Rectangle RectOf(IntPtr h)
    {
        Native.RECT r;
        if (OvNative.DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<Native.RECT>()) != 0 &&
            !OvNative.GetWindowRect(h, out r))
            return Drw.Rectangle.Empty;
        return Drw.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    static bool SameExe(string actual, string wanted)
    {
        wanted = wanted.Trim();
        return string.Equals(actual, wanted, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(actual, wanted + ".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Largest visible, non-minimized top-level window of the process (physical pixels).</summary>
    public static Drw.Rectangle FindLargest(string exe)
    {
        var cache = new Dictionary<uint, string>();
        var best = Drw.Rectangle.Empty;
        long bestArea = 0;
        OvNative.EnumProc cb = (h, _) =>
        {
            if (!OvNative.IsWindowVisible(h) || OvNative.IsIconic(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (!SameExe(ExeOf(pid, cache), exe) || Cloaked(h)) return true;
            var r = RectOf(h);
            long area = (long)r.Width * r.Height;
            if (r.Width >= 64 && r.Height >= 64 && area > bestArea) { bestArea = area; best = r; }
            return true;
        };
        OvNative.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return best;
    }

    /// <summary>Distinct processes that currently own a visible titled top-level window (first title wins).</summary>
    public static List<(string Exe, string Title)> ListTitled()
    {
        var cache = new Dictionary<uint, string>();
        var list = new List<(string Exe, string Title)>();
        uint self = (uint)Environment.ProcessId;
        OvNative.EnumProc cb = (h, _) =>
        {
            if (!OvNative.IsWindowVisible(h)) return true;
            int len = OvNative.GetWindowTextLength(h);
            if (len <= 0) return true;
            if ((OvNative.GetWindowLongPtr(h, OvNative.GWL_EXSTYLE).ToInt64() & OvNative.WS_EX_TOOLWINDOW) != 0) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == self || Cloaked(h)) return true;
            string exe = ExeOf(pid, cache);
            if (exe.Length == 0 || list.Any(x => string.Equals(x.Exe, exe, StringComparison.OrdinalIgnoreCase))) return true;
            var sb = new StringBuilder(len + 1);
            OvNative.GetWindowText(h, sb, sb.Capacity);
            list.Add((exe, sb.ToString()));
            return true;
        };
        OvNative.EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return list;
    }
}

// ------------------------------------------------------------------------------------------
// Taught icon storage: %AppData%\re-B.U.N.S\PromptIcons\icons.json + PNG crops
// ------------------------------------------------------------------------------------------
public sealed class PromptIcon
{
    public string File { get; set; } = "";
    public PadTarget Target { get; set; }
    public int TeachTargetHeight { get; set; }
}

public sealed class PromptIconStore
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "PromptIcons");
    static string JsonPath => Path.Combine(Dir, "icons.json");

    readonly object _lock = new();
    readonly List<PromptIcon> _icons = new();
    public event Action Changed;

    public PromptIconStore()
    {
        try
        {
            if (System.IO.File.Exists(JsonPath))
                _icons = JsonSerializer.Deserialize<List<PromptIcon>>(System.IO.File.ReadAllText(JsonPath)) ?? new();
        }
        catch (Exception ex) { PromptLog.Write("Failed to read icons.json", ex); }
    }

    public int Count { get { lock (_lock) return _icons.Count; } }
    public PromptIcon[] Snapshot() { lock (_lock) return _icons.ToArray(); }
    public static string PathOf(PromptIcon i) => Path.Combine(Dir, i.File);

    void SaveJson()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            System.IO.File.WriteAllText(JsonPath, JsonSerializer.Serialize(_icons, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { PromptLog.Write("Failed to write icons.json", ex); }
    }

    public void Add(Drw.Bitmap crop, PadTarget target, int teachTargetHeight)
    {
        Directory.CreateDirectory(Dir);
        string file = $"icon_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{target}.png";
        crop.Save(Path.Combine(Dir, file), Drw.Imaging.ImageFormat.Png);
        lock (_lock)
        {
            _icons.Add(new PromptIcon { File = file, Target = target, TeachTargetHeight = teachTargetHeight });
            SaveJson();
        }
        Changed?.Invoke();
    }

    public void Remove(PromptIcon icon)
    {
        lock (_lock)
        {
            _icons.RemoveAll(i => i.File == icon.File);
            SaveJson();
        }
        try { System.IO.File.Delete(PathOf(icon)); } catch { }
        Changed?.Invoke();
    }
}

// ------------------------------------------------------------------------------------------
// Detector
// ------------------------------------------------------------------------------------------
public enum OverlayState { Off, NotLocked, NoIcons, NoTarget, Scanning, Error }

public readonly record struct PromptHit(PadTarget Target, Drw.Rectangle Rect);

/// <summary>What the overlay should show: hits are relative to <see cref="TargetRect"/> (physical pixels).</summary>
public sealed record PromptSnapshot(Drw.Rectangle TargetRect, PromptHit[] Hits, string Scenario);

public sealed class PromptDetector : IDisposable
{
    const double KeepMargin = 0.08; // score margin that keeps an already-shown label alive
    const int BudgetMs = 125, ThoroughBudgetMs = 334, HoldMs = 450,  MaxHitsPerTemplate = 3, MaxCandidates = 150;
    const double ScanScale = 0.5;
    const int TrackIntervalMs = 33; // fast tracking of shown labels between full scans (~30/s)
    const int MaxTracked = 6, JumpFactor = 4; // a button's label may jump up to 4 icon-sizes between full scans

    sealed class Tpl
    {
        public PromptIcon Icon;
        public Cv.Mat Full;      // grayscale, as taught
        public Cv.Mat Scaled;    // scaled for the current target height (and the 0.5 scan scale)
        public Cv.Mat Result = new();
    }

    sealed class Track { public PadTarget Target; public Drw.Rectangle Rect; public long Last; public Tpl Tpl; }

    readonly Engine _engine;
    readonly PromptIconStore _store;
    readonly Action<PromptSnapshot> _publish;
    readonly Thread _thread;
    readonly ManualResetEventSlim _stopEvt = new(false);
    volatile bool _stop, _reload = true;

    // Capture buffers (reused between scans)
    Drw.Bitmap _bmp;
    Drw.Graphics _gfx;
    readonly Cv.Mat _gray = new(), _small = new(), _bin = new(), _res = new();
    readonly Cv.Mat _kernel = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Rect, new Cv.Size(3, 3));

    List<Tpl> _tpls = new();
    int _tplHeight = -1;
    readonly List<Track> _tracks = new();
    int _lastSig;
    bool _published;

    Drw.Rectangle _target;
    string _targetDesc = "";
    long _nextResolve;

    int _failures;
    string _error;
    long _winStart;
    int _winScans;

    public OverlayState State { get; private set; } = OverlayState.Off;
    public double AvgScanMs { get; private set; }
    public double ScansPerSec { get; private set; }
    public double CaptureMs { get; private set; }
    public double MatchMs { get; private set; }
    public bool ThoroughActive { get; private set; }
    public int IconCount => _store.Count;

    public PromptDetector(Engine engine, PromptIconStore store, Action<PromptSnapshot> publish)
    {
        _engine = engine; _store = store; _publish = publish;
        _store.Changed += () => _reload = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "re-B.U.N.S prompt detector", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public string StatusText()
    {
        switch (State)
        {
            case OverlayState.Off: return "Off";
            case OverlayState.NotLocked: return "Waiting — pad not locked";
            case OverlayState.NoIcons: return "No icons taught yet";
            case OverlayState.NoTarget: return $"Waiting — {AppSettings.Instance.OverlayTargetProcess} window not found";
            case OverlayState.Error: return $"Error: {_error} (see crash.log)";
            default:
                return string.Create(CultureInfo.InvariantCulture,
                    $"Scanning {_targetDesc} ({(ThoroughActive ? "thorough mode" : "bright-blob mode")}): {ScansPerSec:0.#} scans/s, {AvgScanMs:0.#} ms per scan (capture {CaptureMs:0.#} ms · match {MatchMs:0.#} ms), {IconCount} icons");
        }
    }

    /// <summary>Resolves the capture target now. Falls back to the monitor under the cursor if the pad never locked.</summary>
    public bool TryResolveTarget(out Drw.Rectangle rect, out string desc)
    {
        string proc = AppSettings.Instance.OverlayTargetProcess;
        if (string.IsNullOrWhiteSpace(proc))
        {
            rect = _engine.LockedMonitorBounds;
            if (rect.Width <= 0 || rect.Height <= 0)
                rect = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
            desc = "locked screen";
        }
        else
        {
            rect = WinInfo.FindLargest(proc);
            desc = proc;
        }
        return rect.Width >= 64 && rect.Height >= 64;
    }

    /// <summary>Single full-resolution screen grab (GDI), used by the teach flow. Caller disposes.</summary>
    public static Drw.Bitmap CaptureOnce(Drw.Rectangle r)
    {
        var bmp = new Drw.Bitmap(r.Width, r.Height, Drw.Imaging.PixelFormat.Format32bppRgb);
        using var g = Drw.Graphics.FromImage(bmp);
        g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, Drw.CopyPixelOperation.SourceCopy);
        return bmp;
    }

    OverlayState Evaluate()
    {
        if (!AppSettings.Instance.OverlayEnabled) return OverlayState.Off;
        if (!_engine.Running || !_engine.Locked) return OverlayState.NotLocked;
        if (_store.Count == 0) return OverlayState.NoIcons;
        return OverlayState.Scanning;
    }

    void Run()
    {
        var sw = Stopwatch.StartNew();
        while (!_stop)
        {
            try
            {
                var st = Evaluate();
                if (st != OverlayState.Scanning)
                {
                    State = st;
                    Idle();
                    _stopEvt.Wait(200);
                    continue;
                }

                long t0 = sw.ElapsedTicks;
                long now = Environment.TickCount64;
                if (now >= _nextResolve || _target.IsEmpty)
                {
                    TryResolveTarget(out _target, out _targetDesc);
                    _nextResolve = now + 1000; // re-resolve ~1/s, not per frame
                }
                if (_target.Width < 64 || _target.Height < 64)
                {
                    State = OverlayState.NoTarget;
                    Idle();
                    _stopEvt.Wait(250);
                    continue;
                }

                if (_reload) { _reload = false; LoadTemplates(); }
                ScanOnce(now);
                _failures = 0;
                _error = null;
                State = OverlayState.Scanning;

                double ms = (sw.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
                AvgScanMs = AvgScanMs == 0 ? ms : AvgScanMs * 0.9 + ms * 0.1;
                _winScans++;
                long el = Environment.TickCount64 - _winStart;
                if (el >= 1000)
                {
                    ScansPerSec = _winScans * 1000.0 / el;
                    _winScans = 0; _winStart = Environment.TickCount64;
                }
                long nextFull = t0 + (long)((AppSettings.Instance.OverlayThoroughMode ? ThoroughBudgetMs : BudgetMs) * Stopwatch.Frequency / 1000.0);
                while (!_stop && _tracks.Count > 0)
                {
                    long left = (nextFull - sw.ElapsedTicks) * 1000 / Stopwatch.Frequency;
                    if (left <= TrackIntervalMs / 2) break;
                    long tt = sw.ElapsedTicks;
                    TrackOnce(Environment.TickCount64);
                    long spent = (sw.ElapsedTicks - tt) * 1000 / Stopwatch.Frequency;
                    _stopEvt.Wait((int)Math.Max(1, Math.Min(TrackIntervalMs - spent, left - spent)));
                }
                long rest = (nextFull - sw.ElapsedTicks) * 1000 / Stopwatch.Frequency;
                if (rest > 0) _stopEvt.Wait((int)rest);
            }
            catch (Exception ex)
            {
                _failures++;
                _error = ex.Message;
                if (_failures <= 3 || _failures % 50 == 0) PromptLog.Write($"Scan failed ({_failures}x)", ex);
                if (_failures >= 3) State = OverlayState.Error;
                if (_failures % 3 == 0) DisposeBuffers(); // rebuild capture buffers after repeated failures
                _stopEvt.Wait((int)Math.Min(2000, 250 * _failures));
            }
        }
    }

    /// <summary>Hide the overlay (once) and forget tracks while the detector is not scanning.</summary>
    void Idle()
    {
        _tracks.Clear();
        _winScans = 0; _winStart = Environment.TickCount64; ScansPerSec = 0; AvgScanMs = 0; CaptureMs = 0; MatchMs = 0;
        if (_published)
        {
            _published = false; _lastSig = 0;
            _publish(new PromptSnapshot(Drw.Rectangle.Empty, Array.Empty<PromptHit>(), ""));
        }
        if (_bmp != null) DisposeBuffers(); // free capture memory while idle
    }

    void DisposeBuffers()
    {
        _gfx?.Dispose(); _gfx = null;
        _bmp?.Dispose(); _bmp = null;
        _trkGfx?.Dispose(); _trkGfx = null;
        _trkBmp?.Dispose(); _trkBmp = null;
        DisposeTemplates(scaledOnly: true);
        _tplHeight = -1;
    }

    void DisposeTemplates(bool scaledOnly)
    {
        foreach (var t in _tpls)
        {
            t.Scaled?.Dispose(); t.Scaled = null;
            if (!scaledOnly) { t.Full?.Dispose(); t.Result?.Dispose(); }
        }
        if (!scaledOnly) _tpls = new();
    }

    void LoadTemplates()
    {
        _tracks.Clear(); // tracks reference templates that are about to be disposed
        DisposeTemplates(scaledOnly: false);
        var list = new List<Tpl>();
        foreach (var icon in _store.Snapshot())
        {
            try
            {
                var bytes = File.ReadAllBytes(PromptIconStore.PathOf(icon));
                var m = Cv.Cv2.ImDecode(bytes, Cv.ImreadModes.Grayscale);
                if (m.Empty() || m.Width < 4 || m.Height < 4) { m.Dispose(); continue; }
                Cv.Cv2.MeanStdDev(m, out _, out var sd);
                if (sd.Val0 < 1.0) { m.Dispose(); continue; } // flat template cannot be matched with normalized correlation
                list.Add(new Tpl { Icon = icon, Full = m });
            }
            catch (Exception ex) { PromptLog.Write($"Failed to load icon {icon.File}", ex); }
        }
        _tpls = list;
        _tplHeight = -1;
    }

    void BuildScaledTemplates(int targetH)
    {
        foreach (var t in _tpls)
        {
            t.Scaled?.Dispose(); t.Scaled = null; // tracks re-check Scaled before use
            double sc = ScanScale * (t.Icon.TeachTargetHeight > 0 ? (double)targetH / t.Icon.TeachTargetHeight : 1.0);
            int w = (int)Math.Round(t.Full.Width * sc), h = (int)Math.Round(t.Full.Height * sc);
            if (w < 6 || h < 6) continue;
            var m = new Cv.Mat();
            Cv.Cv2.Resize(t.Full, m, new Cv.Size(w, h), 0, 0, sc < 1 ? Cv.InterpolationFlags.Area : Cv.InterpolationFlags.Linear);
            t.Scaled = m;
        }
        _tplHeight = targetH;
    }

    readonly record struct Hit(Tpl Tpl, Drw.Rectangle Rect, double Score);
    readonly List<Hit> _hits = new(), _kept = new();
    readonly List<(Cv.Rect Box, double Dist)> _cands = new();
    bool _loggedCandCap;

    static bool Fits(Cv.Mat tpl, int bw, int bh) =>
        bw >= 0.5 * tpl.Width && bw <= 1.6 * tpl.Width && bh >= 0.5 * tpl.Height && bh <= 1.6 * tpl.Height;

    void ScanOnce(long now)
    {
        var r = _target;
        int w = r.Width, h = r.Height;
        long c0 = Stopwatch.GetTimestamp();
        if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
        {
            _gfx?.Dispose(); _bmp?.Dispose();
            _bmp = new Drw.Bitmap(w, h, Drw.Imaging.PixelFormat.Format32bppRgb);
            _gfx = Drw.Graphics.FromImage(_bmp);
        }
        if (_tplHeight != h) BuildScaledTemplates(h);

        // Screen-DC copy (no CAPTUREBLT: our own layered overlay is not captured; hardware video is).
        _gfx.CopyFromScreen(r.X, r.Y, 0, 0, new Drw.Size(w, h), Drw.CopyPixelOperation.SourceCopy);
        var data = _bmp.LockBits(new Drw.Rectangle(0, 0, w, h), Drw.Imaging.ImageLockMode.ReadOnly, Drw.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            using var src = Cv.Mat.FromPixelData(h, w, Cv.MatType.CV_8UC4, data.Scan0, data.Stride);
            Cv.Cv2.CvtColor(src, _gray, Cv.ColorConversionCodes.BGRA2GRAY);
        }
        finally { _bmp.UnlockBits(data); }
        Cv.Cv2.Resize(_gray, _small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
        long c1 = Stopwatch.GetTimestamp();

        var set = AppSettings.Instance;
        double thr = Math.Clamp(set.OverlayThreshold, 0.3, 0.99);
        bool thorough = set.OverlayThoroughMode;
        ThoroughActive = thorough;
        // Hysteresis: match at a slightly lower score so a label that's already showing survives stream
        // blur/compression; only hits >= thr may start a NEW label (see the track merge below).
        double thrKeep = Math.Max(0.3, thr - KeepMargin);
        _hits.Clear();
        if (thorough) MatchFull(thrKeep); else MatchBright(thrKeep, Math.Clamp(set.OverlayBrightThreshold, 50, 254));
        Dedupe();
        long c2 = Stopwatch.GetTimestamp();
        double capMs = (c1 - c0) * 1000.0 / Stopwatch.Frequency, matMs = (c2 - c1) * 1000.0 / Stopwatch.Frequency;
        CaptureMs = CaptureMs == 0 ? capMs : CaptureMs * 0.9 + capMs * 0.1;
        MatchMs = MatchMs == 0 ? matMs : MatchMs * 0.9 + matMs * 0.1;

        MergeHits(now, thr);
        PublishIfChanged(r);
    }

    static int Dist2(Drw.Rectangle a, Drw.Rectangle b)
    {
        int dx = (a.X + a.Width / 2) - (b.X + b.Width / 2), dy = (a.Y + a.Height / 2) - (b.Y + b.Height / 2);
        return dx * dx + dy * dy;
    }

    static void MoveTo(Track tr, Drw.Rectangle rect)
    {
        // Ignore sub-2px jitter so the overlay is not re-laid-out needlessly.
        if (Math.Abs(tr.Rect.X - rect.X) > 2 || Math.Abs(tr.Rect.Y - rect.Y) > 2 ||
            Math.Abs(tr.Rect.Width - rect.Width) > 3 || Math.Abs(tr.Rect.Height - rect.Height) > 3)
            tr.Rect = rect;
    }

    readonly HashSet<Track> _claimed = new();

    /// <summary>
    /// Full-scan hits → labels. Pass 1 matches hits to the label already sitting on them; pass 2 lets a hit
    /// that jumped (fast camera move) take over the nearest unclaimed label of the same button instead of
    /// spawning a second "ghost" label while the old one waits out HoldMs.
    /// </summary>
    void MergeHits(long now, double thr)
    {
        _claimed.Clear();
        var pending = new List<Hit>();
        foreach (var hit in _kept) // _kept is sorted best score first
        {
            Track best = null; int bestD = int.MaxValue;
            int lim = Math.Max(hit.Rect.Width, hit.Rect.Height) / 2;
            foreach (var c in _tracks)
            {
                if (c.Target != hit.Tpl.Icon.Target || _claimed.Contains(c)) continue;
                int d = Dist2(c.Rect, hit.Rect);
                if (d <= lim * lim * 2 && d < bestD) { best = c; bestD = d; }
            }
            if (best == null) { pending.Add(hit); continue; }
            _claimed.Add(best); MoveTo(best, hit.Rect); best.Tpl = hit.Tpl; best.Last = now;
        }
        foreach (var hit in pending)
        {
            Track best = null; int bestD = int.MaxValue;
            int jump = Math.Max(hit.Rect.Width, hit.Rect.Height) * JumpFactor;
            foreach (var c in _tracks)
            {
                if (c.Target != hit.Tpl.Icon.Target || _claimed.Contains(c)) continue;
                int d = Dist2(c.Rect, hit.Rect);
                if (d <= jump * jump && d < bestD) { best = c; bestD = d; }
            }
            if (best != null) { _claimed.Add(best); best.Rect = hit.Rect; best.Tpl = hit.Tpl; best.Last = now; continue; }
            if (hit.Score < thr) continue; // weak hit: may keep an existing label alive, never start one
            var tr = new Track { Target = hit.Tpl.Icon.Target, Rect = hit.Rect, Tpl = hit.Tpl, Last = now };
            _tracks.Add(tr); _claimed.Add(tr);
        }
        _tracks.RemoveAll(t => now - t.Last > HoldMs);
    }

    // ---- Fast tracking: between full scans, re-find each shown icon in a small window around it ----
    Drw.Bitmap _trkBmp;
    Drw.Graphics _trkGfx;
    readonly Cv.Mat _trkGray = new(), _trkSmall = new(), _trkRes = new();

    const int MaxUnionArea = 640 * 640; // grab one area covering all labels when they're this close together
    readonly List<(Track Tr, Drw.Rectangle Roi)> _trkRois = new();

    /// <summary>
    /// ~30x/s: capture only a small area around the shown labels and follow their icons (~0.6 ms CPU per icon).
    /// A GDI screen grab waits ~5-8 ms for the compositor no matter its size, so nearby labels share ONE grab.
    /// </summary>
    void TrackOnce(long now)
    {
        var r = _target;
        if (_tracks.Count == 0 || r.IsEmpty) return;
        double thrKeep = Math.Max(0.3, Math.Clamp(AppSettings.Instance.OverlayThreshold, 0.3, 0.99) - KeepMargin);
        var bounds = new Drw.Rectangle(0, 0, r.Width, r.Height);

        // Search window per label: its rect grown by one icon size on every side (follows ~30 icon-widths/s).
        _trkRois.Clear();
        var union = Drw.Rectangle.Empty;
        foreach (var tr in _tracks)
        {
            if (_trkRois.Count >= MaxTracked) break;
            var tpl = tr.Tpl?.Scaled;
            if (tpl == null || tpl.IsDisposed) continue;
            int pad = Math.Max(tr.Rect.Width, tr.Rect.Height);
            var roi = Drw.Rectangle.Intersect(Drw.Rectangle.Inflate(tr.Rect, pad, pad), bounds);
            if (roi.Width * ScanScale < tpl.Width + 1 || roi.Height * ScanScale < tpl.Height + 1) continue;
            _trkRois.Add((tr, roi));
            union = union.IsEmpty ? roi : Drw.Rectangle.Union(union, roi);
        }
        if (_trkRois.Count == 0) return;

        if ((long)union.Width * union.Height <= MaxUnionArea)
        {
            GrabGray(r, union);
            foreach (var (tr, roi) in _trkRois)
            {
                using var sub = new Cv.Mat(_trkGray, new Cv.Rect(roi.X - union.X, roi.Y - union.Y, roi.Width, roi.Height));
                FollowIcon(tr, roi, sub, thrKeep, now);
            }
        }
        else
        {
            foreach (var (tr, roi) in _trkRois) { GrabGray(r, roi); FollowIcon(tr, roi, _trkGray, thrKeep, now); }
        }
        _tracks.RemoveAll(t => now - t.Last > HoldMs);
        PublishIfChanged(r);
    }

    /// <summary>Screen-copies <paramref name="area"/> (target-relative) into _trkGray (grayscale, full resolution).</summary>
    void GrabGray(Drw.Rectangle target, Drw.Rectangle area)
    {
        if (_trkBmp == null || _trkBmp.Width < area.Width || _trkBmp.Height < area.Height)
        {
            _trkGfx?.Dispose(); _trkBmp?.Dispose();
            _trkBmp = new Drw.Bitmap(Math.Max(area.Width, 128), Math.Max(area.Height, 128), Drw.Imaging.PixelFormat.Format32bppRgb);
            _trkGfx = Drw.Graphics.FromImage(_trkBmp);
        }
        _trkGfx.CopyFromScreen(target.X + area.X, target.Y + area.Y, 0, 0, area.Size, Drw.CopyPixelOperation.SourceCopy);
        var data = _trkBmp.LockBits(new Drw.Rectangle(0, 0, area.Width, area.Height), Drw.Imaging.ImageLockMode.ReadOnly, Drw.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            using var src = Cv.Mat.FromPixelData(area.Height, area.Width, Cv.MatType.CV_8UC4, data.Scan0, data.Stride);
            Cv.Cv2.CvtColor(src, _trkGray, Cv.ColorConversionCodes.BGRA2GRAY);
        }
        finally { _trkBmp.UnlockBits(data); }
    }

    void FollowIcon(Track tr, Drw.Rectangle roi, Cv.Mat grayRoi, double thrKeep, long now)
    {
        var tpl = tr.Tpl.Scaled;
        Cv.Cv2.Resize(grayRoi, _trkSmall, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
        if (_trkSmall.Width < tpl.Width || _trkSmall.Height < tpl.Height) return;
        Cv.Cv2.MatchTemplate(_trkSmall, tpl, _trkRes, Cv.TemplateMatchModes.CCoeffNormed);
        Cv.Cv2.MinMaxLoc(_trkRes, out _, out double score, out _, out Cv.Point loc);
        if (score < thrKeep) return; // not found here: the label holds for HoldMs, the next full scan decides
        MoveTo(tr, new Drw.Rectangle(roi.X + (int)(loc.X / ScanScale), roi.Y + (int)(loc.Y / ScanScale), tr.Rect.Width, tr.Rect.Height));
        tr.Last = now;
    }

    void PublishIfChanged(Drw.Rectangle r)
    {
        // Publish only when the visible set changed.
        var scen = _engine.CurrentScenario ?? "";
        var hc = new HashCode();
        hc.Add(r);
        hc.Add(scen, StringComparer.OrdinalIgnoreCase);
        foreach (var t in _tracks.OrderBy(x => x.Target).ThenBy(x => x.Rect.X).ThenBy(x => x.Rect.Y)) { hc.Add(t.Target); hc.Add(t.Rect); }
        int sig = hc.ToHashCode();
        if (_tracks.Count == 0)
        {
            if (_published) { _published = false; _lastSig = 0; _publish(new PromptSnapshot(r, Array.Empty<PromptHit>(), scen)); }
            return;
        }
        if (_published && sig == _lastSig) return;
        _published = true; _lastSig = sig;
        _publish(new PromptSnapshot(r, _tracks.Select(t => new PromptHit(t.Target, t.Rect)).ToArray(), scen));
    }

    /// <summary>Fast path: icons are bright glyphs, so only match templates around bright blobs of roughly icon size.</summary>
    void MatchBright(double thr, double bright)
    {
        Cv.Cv2.Threshold(_small, _bin, bright, 255, Cv.ThresholdTypes.Binary);
        Cv.Cv2.Dilate(_bin, _bin, _kernel); // join glyph strokes into one blob
        Cv.Cv2.FindContours(_bin, out Cv.Point[][] contours, out Cv.HierarchyIndex[] _, Cv.RetrievalModes.External, Cv.ContourApproximationModes.ApproxSimple);

        _cands.Clear();
        foreach (var c in contours)
        {
            var b = Cv.Cv2.BoundingRect(c);
            double best = double.MaxValue;
            foreach (var t in _tpls)
            {
                var tp = t.Scaled;
                if (tp == null || !Fits(tp, b.Width, b.Height)) continue;
                double d = Math.Abs(Math.Log((double)b.Width / tp.Width)) + Math.Abs(Math.Log((double)b.Height / tp.Height));
                if (d < best) best = d;
            }
            if (best < double.MaxValue) _cands.Add((b, best));
        }
        if (_cands.Count > MaxCandidates)
        {
            if (!_loggedCandCap) { _loggedCandCap = true; PromptLog.Write($"{_cands.Count} bright candidates; keeping the {MaxCandidates} closest to icon size (lower the brightness threshold sensitivity or use a darker scene if this repeats)."); }
            _cands.Sort((a, b) => a.Dist.CompareTo(b.Dist));
            _cands.RemoveRange(MaxCandidates, _cands.Count - MaxCandidates);
        }

        foreach (var (box, _) in _cands)
        {
            foreach (var t in _tpls)
            {
                var tp = t.Scaled;
                if (tp == null || !Fits(tp, box.Width, box.Height)) continue;
                int px = (int)Math.Round(tp.Width * 0.35), py = (int)Math.Round(tp.Height * 0.35);
                int x0 = Math.Max(0, box.X - px), y0 = Math.Max(0, box.Y - py);
                int x1 = Math.Min(_small.Width, box.X + box.Width + px), y1 = Math.Min(_small.Height, box.Y + box.Height + py);
                if (tp.Width > x1 - x0 || tp.Height > y1 - y0) continue;
                using var roi = new Cv.Mat(_small, new Cv.Rect(x0, y0, x1 - x0, y1 - y0));
                Cv.Cv2.MatchTemplate(roi, tp, _res, Cv.TemplateMatchModes.CCoeffNormed);
                Cv.Cv2.MinMaxLoc(_res, out double minV, out double maxV, out Cv.Point minL, out Cv.Point maxL);
                if (!(maxV >= thr)) continue;
                _hits.Add(new Hit(t, new Drw.Rectangle((int)((x0 + maxL.X) / ScanScale), (int)((y0 + maxL.Y) / ScanScale),
                    (int)(tp.Width / ScanScale), (int)(tp.Height / ScanScale)), maxV));
            }
        }
    }

    /// <summary>Thorough path: full-frame matching per template (slow; for icons that are not bright).</summary>
    void MatchFull(double thr)
    {
        foreach (var t in _tpls)
        {
            var tpl = t.Scaled;
            if (tpl == null || tpl.Width >= _small.Width || tpl.Height >= _small.Height) continue;
            Cv.Cv2.MatchTemplate(_small, tpl, t.Result, Cv.TemplateMatchModes.CCoeffNormed);
            for (int k = 0; k < MaxHitsPerTemplate; k++)
            {
                Cv.Cv2.MinMaxLoc(t.Result, out double minV, out double maxV, out Cv.Point minL, out Cv.Point maxL);
                if (!(maxV >= thr)) break;
                _hits.Add(new Hit(t,
                    new Drw.Rectangle((int)(maxL.X / ScanScale), (int)(maxL.Y / ScanScale), (int)(tpl.Width / ScanScale), (int)(tpl.Height / ScanScale)),
                    maxV));
                // Non-max suppression: blank out the area around this hit and look for another one.
                int bx = Math.Max(0, maxL.X - tpl.Width / 2), by = Math.Max(0, maxL.Y - tpl.Height / 2);
                int bw = Math.Min(t.Result.Width - bx, tpl.Width * 2), bh = Math.Min(t.Result.Height - by, tpl.Height * 2);
                if (bw <= 0 || bh <= 0) break;
                Cv.Cv2.Rectangle(t.Result, new Cv.Rect(bx, by, bw, bh), new Cv.Scalar(0), -1);
            }
        }
    }

    /// <summary>Best score wins: drops hits overlapping a better one (same template: any overlap; otherwise IoU &gt; 0.3).</summary>
    void Dedupe()
    {
        _kept.Clear();
        _hits.Sort((a, b) => b.Score.CompareTo(a.Score));
        foreach (var h in _hits)
        {
            bool drop = false;
            foreach (var k in _kept)
            {
                var inter = Drw.Rectangle.Intersect(k.Rect, h.Rect);
                if (inter.IsEmpty) continue;
                double ia = (double)inter.Width * inter.Height;
                double iou = ia / ((double)k.Rect.Width * k.Rect.Height + (double)h.Rect.Width * h.Rect.Height - ia);
                if (ReferenceEquals(k.Tpl, h.Tpl) || iou > 0.3) { drop = true; break; }
            }
            if (!drop) _kept.Add(h);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _stopEvt.Set();
        try { _thread.Join(1500); } catch { }
        DisposeBuffers();
        DisposeTemplates(scaledOnly: false);
        _gray.Dispose(); _small.Dispose(); _bin.Dispose(); _res.Dispose(); _kernel.Dispose();
    }
}

// ------------------------------------------------------------------------------------------
// Click-through overlay window
// ------------------------------------------------------------------------------------------
public sealed class PromptOverlayWindow : Window
{
    readonly Engine _engine;
    readonly Func<Profile> _profile;
    readonly Canvas _canvas = new() { IsHitTestVisible = false };
    PromptSnapshot _pending;
    int _posted;
    string _lastSig, _layoutSig;
    Drw.Rectangle _placedRect;

    static readonly Brush BadgeBg = Frozen(new SolidColorBrush(Color.FromArgb(0xE0, 0x1E, 0x0E, 0x26)));
    static readonly Brush BadgeBorder = Frozen(new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)));
    static readonly Brush Amber = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57)));
    static Brush Frozen(Brush b) { b.Freeze(); return b; }

    public PromptOverlayWindow(Engine engine, Func<Profile> profile)
    {
        _engine = engine; _profile = profile;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000; Width = 10; Height = 10;
        Content = _canvas;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            long ex = OvNative.GetWindowLongPtr(h, OvNative.GWL_EXSTYLE).ToInt64();
            ex |= OvNative.WS_EX_TRANSPARENT | OvNative.WS_EX_LAYERED | OvNative.WS_EX_TOOLWINDOW | OvNative.WS_EX_NOACTIVATE;
            OvNative.SetWindowLongPtr(h, OvNative.GWL_EXSTYLE, new IntPtr(ex));
            // Keep our own badges out of the detector's screen captures. Otherwise a badge covers the icon,
            // the next scan misses it, the badge is removed, the icon reappears... = flicker loop.
            if (!OvNative.SetWindowDisplayAffinity(h, OvNative.WDA_EXCLUDEFROMCAPTURE))
                PromptLog.Write("SetWindowDisplayAffinity(EXCLUDEFROMCAPTURE) failed; overlay may be captured by the detector", null);
        };
    }

    /// <summary>Thread-safe; coalesces so at most one dispatcher call is pending.</summary>
    public void Post(PromptSnapshot s)
    {
        Interlocked.Exchange(ref _pending, s);
        if (Interlocked.Exchange(ref _posted, 1) == 0)
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(Apply));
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
        if (set.Count == 0) return ("?", true);
        return (string.Join(" / ", set.Select(b => b.Input).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).Select(InputNames.Pretty)), false);
    }

    void Render(PromptSnapshot s)
    {
        // Never Hide()/Show() between prompts: re-showing a transparent window flashes. Just clear the labels.
        if (s.Hits.Length == 0 || s.TargetRect.IsEmpty)
        {
            if (_canvas.Children.Count > 0) _canvas.Children.Clear();
            _lastSig = null; _layoutSig = null;
            return;
        }

        var labels = s.Hits.Select(h => LabelFor(h.Target, s.Scenario)).ToArray();
        string sig = s.TargetRect + "|" + string.Join(";", s.Hits.Select((h, i) => $"{h.Rect}:{labels[i].Text}"));
        if (IsVisible && sig == _lastSig) return;
        _lastSig = sig;

        if (!IsVisible) Show();
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        // Physical pixels: WPF Left/Top/Width/Height are DIPs and wrong across mixed-DPI monitors.
        // Only move the window when the target actually moved.
        if (s.TargetRect != _placedRect)
        {
            uint dpiBefore = OvNative.GetDpiForWindow(hwnd);
            OvNative.SetTopmostPx(hwnd, s.TargetRect);
            if (OvNative.GetDpiForWindow(hwnd) != dpiBefore) OvNative.SetTopmostPx(hwnd, s.TargetRect); // WM_DPICHANGED may have resized it
            _placedRect = s.TargetRect;
        }

        double dpi = OvNative.GetDpiForWindow(hwnd);
        if (dpi < 24) dpi = VisualTreeHelper.GetDpi(this).PixelsPerInchX;
        double k = 96.0 / dpi, ppd = dpi / 96.0;

        // Same labels as last time and only positions changed (fast tracking, ~30x/s): just move the
        // existing badges instead of rebuilding them.
        string layoutSig = dpi + "|" + string.Join(";", s.Hits.Select((h, i) => $"{h.Target}:{h.Rect.Width}x{h.Rect.Height}:{labels[i].Text}"));
        if (layoutSig == _layoutSig && _canvas.Children.Count == s.Hits.Length)
        {
            for (int i = 0; i < s.Hits.Length; i++)
            {
                var r = s.Hits[i].Rect;
                var b = (FrameworkElement)_canvas.Children[i];
                Canvas.SetLeft(b, (r.X + r.Width / 2.0) * k - b.Width / 2);
                Canvas.SetTop(b, (r.Y + r.Height / 2.0) * k - b.Height / 2);
            }
            return;
        }
        _layoutSig = layoutSig;

        _canvas.Children.Clear();
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        for (int i = 0; i < s.Hits.Length; i++)
        {
            var r = s.Hits[i].Rect;
            var (text, unmapped) = labels[i];
            double hDip = Math.Max(22, r.Height) * k;
            double font = Math.Max(11, hDip * 0.52);
            Brush brush = unmapped ? Amber : Brushes.White;
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, font, brush, ppd);
            double wDip = Math.Max(Math.Max(r.Width * k, hDip), ft.Width + hDip * 0.5);
            double cx = (r.X + r.Width / 2.0) * k, cy = (r.Y + r.Height / 2.0) * k;
            var badge = new Border
            {
                Width = wDip, Height = hDip,
                CornerRadius = new CornerRadius(Math.Max(5, hDip * 0.28)),
                Background = BadgeBg, BorderBrush = BadgeBorder, BorderThickness = new Thickness(1.5),
                Child = new TextBlock
                {
                    Text = text, Foreground = brush, FontFamily = face.FontFamily, FontWeight = FontWeights.Bold, FontSize = font,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            Canvas.SetLeft(badge, cx - wDip / 2);
            Canvas.SetTop(badge, cy - hDip / 2);
            _canvas.Children.Add(badge);
        }
    }
}
