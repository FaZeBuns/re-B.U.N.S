using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Cv = OpenCvSharp;
using Drw = System.Drawing;

namespace ReBuns;

// ============================================================================================
// Button Prompt Overlay (macOS port, experimental). The icon matching below is the Windows detector unchanged
// (generated from re-B.U.N.S/PromptOverlay.cs); capture uses CoreGraphics and never sees our own overlay window.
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

static class MacCv
{
    /// <summary>BGRA bytes (w x h) -> 8-bit grayscale Mat.</summary>
    public static unsafe void BgraToGray(byte[] bgra, int w, int h, Cv.Mat grayOut)
    {
        fixed (byte* p = bgra)
        {
            using var src = Cv.Mat.FromPixelData(h, w, Cv.MatType.CV_8UC4, (IntPtr)p);
            Cv.Cv2.CvtColor(src, grayOut, Cv.ColorConversionCodes.BGRA2GRAY);
        }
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
    public static string DirOverride; // self-test: a temp folder
    public static string Dir => DirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "PromptIcons");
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

    /// <summary>Bump when the icons in re-B.U.N.S/PromptIcons change so existing installs get the new set.</summary>
    public const int BundledVersion = 6; // 2: L3/R3 re-cut with their arrow; 3: right stick down (hotwiring) + rotate (key cloner); 4: right stick up/down (scrolling); 5: PlayStation 5 glyphs (gta6menu_ps_*); 6: PS5 touchpad dropped (a plain white shape: matched bright patches everywhere)
    const int BundledTeachHeight = 2160; // the built-in icons were cut from a 3840x2160 capture

    /// <summary>
    /// Installs the built-in icons (embedded "PromptIcons/*.png", named gta6menu_&lt;PadTarget&gt;.png) into the icon
    /// folder once per BundledVersion. Overwrites only the built-in files; icons the user taught are untouched.
    /// </summary>
    public void InstallBundled()
    {
        var settings = MacAppSettings.Instance;
        if (settings.BundledIconsVersion >= BundledVersion) return;
        var asm = typeof(PromptIconStore).Assembly;
        int installed = 0;
        try
        {
            Directory.CreateDirectory(Dir);
            var bundled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("PromptIcons/", StringComparison.Ordinal) && n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
            {
                string file = res["PromptIcons/".Length..];
                bundled.Add(file);
                string name = Path.GetFileNameWithoutExtension(file);
                int us = name.LastIndexOf('_');
                if (us < 0 || !Enum.TryParse<PadTarget>(name[(us + 1)..], out var target) || target == PadTarget.None) continue;
                using (var src = asm.GetManifestResourceStream(res))
                using (var dst = System.IO.File.Create(Path.Combine(Dir, file)))
                    src!.CopyTo(dst);
                lock (_lock)
                {
                    if (!_icons.Any(i => string.Equals(i.File, file, StringComparison.OrdinalIgnoreCase)))
                        _icons.Add(new PromptIcon { File = file, Target = target, TeachTargetHeight = BundledTeachHeight });
                }
                installed++;
            }
            // Built-in icons dropped from the set (e.g. the PS5 touchpad) are removed from existing installs too.
            lock (_lock)
            {
                foreach (var old in _icons.Where(i => IsBuiltIn(i.File) && !bundled.Contains(i.File)).ToList())
                {
                    _icons.Remove(old);
                    try { System.IO.File.Delete(Path.Combine(Dir, old.File)); } catch { }
                    PromptLog.Write($"Removed retired built-in icon {old.File}");
                }
            }
            lock (_lock) SaveJson();
            settings.BundledIconsVersion = BundledVersion;
            settings.Save();
            PromptLog.Write($"Installed {installed} built-in prompt icons (set v{BundledVersion}).");
        }
        catch (Exception ex) { PromptLog.Write("Installing built-in prompt icons failed", ex); }
        if (installed > 0) Changed?.Invoke();
    }

    public int Count { get { lock (_lock) return _icons.Count(i => IsBuiltIn(i.File)); } }
    /// <summary>Built-in icons only (icons taught by older versions are no longer used).</summary>
    public PromptIcon[] Snapshot() { lock (_lock) return _icons.Where(i => IsBuiltIn(i.File)).ToArray(); }

    /// <summary>
    /// Only the icons for the selected controller: the game shows one glyph family at a time, and matching both let a
    /// PS5 icon win on an Xbox prompt (e.g. Y labelled with another button's key). The right-stick motion icons are shared.
    /// </summary>
    public PromptIcon[] Snapshot(ControllerType type)
    {
        bool ps = type == ControllerType.PlayStation;
        return Snapshot().Where(i => IsPs(i.File) == ps || i.File.StartsWith("gta6menu_RStick", StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    static bool IsPs(string file) => file.StartsWith("gta6menu_ps_", StringComparison.OrdinalIgnoreCase);
    static bool IsBuiltIn(string file) => file.StartsWith("gta6menu_", StringComparison.OrdinalIgnoreCase);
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

}

// ------------------------------------------------------------------------------------------
// Detector
// ------------------------------------------------------------------------------------------
public enum OverlayState { Off, NotLocked, NoIcons, NoTarget, Scanning, Error }

/// <summary>A shown label. Cx/Cy: sub-pixel icon centre (target-relative px); Stamp: capture time (Stopwatch ticks).</summary>
public readonly record struct PromptHit(PadTarget Target, Drw.Rectangle Rect, double Cx, double Cy, long Stamp);

/// <summary>What the overlay should show: hits are relative to <see cref="TargetRect"/> (physical pixels).</summary>
public sealed record PromptSnapshot(Drw.Rectangle TargetRect, PromptHit[] Hits, string Scenario);

public sealed class PromptDetector : IDisposable
{
    const double BrightThreshold = 187; // gray level (0-255) a prompt glyph must exceed to be a candidate
    const double KeepMargin = 0.08; // score margin that keeps an already-shown label alive
    const int BudgetMs = 200, HoldMs = 450,  MaxHitsPerTemplate = 3, MaxCandidates = 150;
    const double ScanScale = 0.5;
    const int TrackIntervalMs = 16; // fast tracking of shown labels between full scans (~60/s)
    const int MaxTracked = 6, JumpFactor = 4; // a button's label may jump up to 4 icon-sizes between full scans

    sealed class Tpl
    {
        public PromptIcon Icon;
        public Cv.Mat Full;      // grayscale, as taught
        public Cv.Mat Mask;      // 255 = icon pixel, 0 = transparent (from the PNG's alpha); null = whole crop
        public Cv.Mat Scaled;    // scaled for the current target height (and the 0.5 scan scale)
        public Cv.Mat ScaledMask;
        public Cv.Mat Result = new();
        // Bright-blob signature, measured on the template at scan scale (0.5) exactly like a frame is processed:
        // bounding box of its largest bright blob. Lets one template match an icon of ANY on-screen size.
        public Cv.Rect Blob;
        public readonly Dictionary<int, STpl> ByScale = new(); // key = round(scale * ScaleSteps), at scan scale
        public readonly Dictionary<int, STpl> FullByScale = new(); // same keys, full resolution
    }

    /// <summary>A template resized for matching, with its mask (null = no transparency). Owned by its Tpl.</summary>
    sealed class STpl
    {
        public Cv.Mat Img, Mask;
        public bool FullRes; // true: sized for the full-resolution frame; false: for the 0.5 scan scale
        public bool Alive => Img != null && !Img.IsDisposed;
    }

    sealed class Track
    {
        public PadTarget Target;
        public Drw.Rectangle Rect;      // whole-pixel box (size + search window)
        public double Cx, Cy;           // sub-pixel icon centre
        public long Last;               // TickCount64 when last confirmed (hold timer)
        public long Stamp;              // Stopwatch ticks of the capture that produced Cx/Cy
        public long Followed;           // TickCount64 of the last successful follow step
        public long FailSince;          // TickCount64 the follower started missing it (0 = found last time / confirmed by a scan)
        public Tpl Tpl;
        public STpl S;                  // template at the size currently matched
        public STpl[] Sizes;            // S and one size step either side (full-res), for growing/shrinking prompts
    }

    static void Place(Track tr, Drw.Rectangle r, long stamp)
    {
        tr.Rect = r; tr.Cx = r.X + r.Width / 2.0; tr.Cy = r.Y + r.Height / 2.0; tr.Stamp = stamp;
    }

    readonly object _sync = new(); // guards _tracks, templates/buffers disposal, _target and publishing (scan + follow threads)
    Thread _followThread;

    readonly MacEngine _engine;
    readonly PromptIconStore _store;
    readonly Action<PromptSnapshot> _publish;
    readonly Thread _thread;
    readonly ManualResetEventSlim _stopEvt = new(false);
    volatile bool _stop, _reload = true;
    ControllerType _tplType; // icon family the loaded templates are for

    // Capture buffers (reused between scans)
    readonly Cv.Mat _gray = new(), _small = new(), _bin = new(), _res = new();
    readonly Cv.Mat _kernel = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Rect, new Cv.Size(5, 5));
    readonly Cv.Mat _kernel3 = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Rect, new Cv.Size(3, 3));
    readonly Cv.Mat _binOpen = new();
    readonly List<Cv.Rect> _boxes = new();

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
    public int IconCount => _store.Count;

    public PromptDetector(MacEngine engine, PromptIconStore store, Action<PromptSnapshot> publish)
    {
        _engine = engine; _store = store; _publish = publish;
        _store.Changed += () => _reload = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "re-B.U.N.S prompt detector", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
        // Following shown labels runs on its own thread so full scans (30-80 ms) never pause it.
        _followThread = new Thread(FollowLoop) { IsBackground = true, Name = "re-B.U.N.S prompt follower", Priority = ThreadPriority.Normal };
        _followThread.Start();
    }

    public string StatusText()
    {
        switch (State)
        {
            case OverlayState.Off: return "Off";
            case OverlayState.NotLocked: return "Waiting — pad not locked";
            case OverlayState.NoIcons: return "No prompt icons";
            case OverlayState.NoTarget: return MacScreen.HasPermission() ? "Waiting — display not found" : "Waiting — needs Screen Recording permission";
            case OverlayState.Error: return $"Error: {_error} (see crash.log)";
            default:
                return string.Create(CultureInfo.InvariantCulture,
                    $"Scanning {_targetDesc}: {ScansPerSec:0.#} scans/s, {AvgScanMs:0.#} ms per scan (capture {CaptureMs:0.#} ms · match {MatchMs:0.#} ms), {IconCount} icons");
        }
    }

    volatile int _display;

    /// <summary>The chosen display, in its own pixels (0,0,w,h). False without Screen Recording permission.</summary>
    public bool TryResolveTarget(out Drw.Rectangle rect, out string desc)
    {
        _display = MacAppSettings.Instance.DetectorDisplay;
        desc = $"display {_display + 1}";
        rect = Drw.Rectangle.Empty;
        if (!MacScreen.HasPermission() || !MacScreen.DisplayPixels(_display, out var px, out _)) return false;
        rect = px;
        return rect.Width >= 64 && rect.Height >= 64;
    }


    // ---- Window capture (an app window target): only that window's own pixels, never other windows on top ----




    OverlayState Evaluate()
    {
        if (!MacAppSettings.Instance.OverlayEnabled) return OverlayState.Off;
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
                    TryResolveTarget(out var tgt, out var desc);
                    lock (_sync) { _target = tgt; _targetDesc = desc; }
                    _nextResolve = now + 1000; // re-resolve ~1/s, not per frame
                }
                if (_target.Width < 64 || _target.Height < 64)
                {
                    State = OverlayState.NoTarget;
                    Idle();
                    _stopEvt.Wait(250);
                    continue;
                }

                if (_reload) { _reload = false; lock (_sync) LoadTemplates(); }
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
                long nextFull = t0 + (long)((BudgetMs) * Stopwatch.Frequency / 1000.0);
                long rest = (nextFull - sw.ElapsedTicks) * 1000 / Stopwatch.Frequency;
                if (rest > 0) _stopEvt.Wait((int)rest);
            }
            catch (Exception ex)
            {
                _failures++;
                _error = ex.Message;
                if (_failures <= 3 || _failures % 50 == 0) PromptLog.Write($"Scan failed ({_failures}x)", ex);
                if (_failures >= 3) State = OverlayState.Error;
                if (_failures % 3 == 0) lock (_sync) DisposeBuffers();
                _stopEvt.Wait((int)Math.Min(2000, 250 * _failures));
            }
        }
    }


    /// <summary>Hide the overlay (once) and forget tracks while the detector is not scanning.</summary>
    void Idle(bool keepCapture = false)
    {
        lock (_sync) IdleLocked(keepCapture);
    }

    void IdleLocked(bool keepCapture = false)
    {
        _tracks.Clear();
        _winScans = 0; _winStart = Environment.TickCount64; ScansPerSec = 0; AvgScanMs = 0; CaptureMs = 0; MatchMs = 0;
        if (_published)
        {
            _published = false; _lastSig = 0;
            _publish(new PromptSnapshot(Drw.Rectangle.Empty, Array.Empty<PromptHit>(), ""));
        }
        if (!keepCapture) _frameBuf = Array.Empty<byte>(); // free capture memory while idle
    }

    void DisposeBuffers()
    {
        _frameBuf = Array.Empty<byte>();
        DisposeTemplates(scaledOnly: true);
        _tplHeight = -1;
    }

    void DisposeTemplates(bool scaledOnly)
    {
        foreach (var t in _tpls)
        {
            t.Scaled?.Dispose(); t.Scaled = null;
            t.ScaledMask?.Dispose(); t.ScaledMask = null;
            foreach (var st in t.ByScale.Values.Concat(t.FullByScale.Values)) { st?.Img?.Dispose(); st?.Mask?.Dispose(); }
            t.ByScale.Clear(); t.FullByScale.Clear();
            if (!scaledOnly) { t.Full?.Dispose(); t.Mask?.Dispose(); t.Result?.Dispose(); }
        }
        if (!scaledOnly) _tpls = new();
    }

    void LoadTemplates()
    {
        _tracks.Clear(); // tracks reference templates that are about to be disposed
        DisposeTemplates(scaledOnly: false);
        var list = new List<Tpl>();
        _tplType = _engine.ControllerType;
        foreach (var icon in _store.Snapshot(_tplType))
        {
            try
            {
                var bytes = File.ReadAllBytes(PromptIconStore.PathOf(icon));
                using var raw = Cv.Cv2.ImDecode(bytes, Cv.ImreadModes.Unchanged);
                if (raw.Empty() || raw.Width < 4 || raw.Height < 4) continue;
                var m = new Cv.Mat();
                Cv.Mat mask = null;
                if (raw.Channels() == 4)
                {
                    // Transparent background (e.g. icons cut out of the game's controls screen): match icon pixels only.
                    Cv.Cv2.CvtColor(raw, m, Cv.ColorConversionCodes.BGRA2GRAY);
                    using var alpha = raw.ExtractChannel(3);
                    mask = new Cv.Mat();
                    Cv.Cv2.Threshold(alpha, mask, 127, 255, Cv.ThresholdTypes.Binary);
                    if (Cv.Cv2.CountNonZero(mask) == mask.Width * mask.Height) { mask.Dispose(); mask = null; } // fully opaque
                }
                else if (raw.Channels() == 3) Cv.Cv2.CvtColor(raw, m, Cv.ColorConversionCodes.BGR2GRAY);
                else raw.CopyTo(m);
                Cv.Scalar sdm;
                if (mask != null) Cv.Cv2.MeanStdDev(m, out _, out sdm, mask); else Cv.Cv2.MeanStdDev(m, out _, out sdm);
                if (sdm.Val0 < 1.0) { m.Dispose(); mask?.Dispose(); continue; } // flat template cannot be matched with normalized correlation
                list.Add(new Tpl { Icon = icon, Full = m, Mask = mask });
            }
            catch (Exception ex) { PromptLog.Write($"Failed to load icon {icon.File}", ex); }
        }
        _tpls = list;
        _tplHeight = -1;
        _blobThr = -1;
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
            t.ScaledMask?.Dispose(); t.ScaledMask = t.Mask == null ? null : ResizeMask(t.Mask, w, h);
        }
        _tplHeight = targetH;
    }

    readonly record struct Hit(Tpl Tpl, Drw.Rectangle Rect, double Score, STpl S, int Q = -1);
    readonly List<Hit> _hits = new(), _kept = new();
    readonly List<(Cv.Rect Box, double Dist, bool RawOnly)> _cands = new();
    bool _loggedCandCap;

    static bool Fits(Cv.Mat tpl, int bw, int bh) =>
        bw >= 0.5 * tpl.Width && bw <= 1.6 * tpl.Width && bh >= 0.5 * tpl.Height && bh <= 1.6 * tpl.Height;

    byte[] _frameBuf = Array.Empty<byte>();

    /// <summary>Full frame of the target display into _gray (everything below our overlay window). False = no frame.</summary>
    bool CaptureFrame(Drw.Rectangle r)
    {
        int need = r.Width * r.Height * 4;
        if (_frameBuf.Length != need) _frameBuf = new byte[need];
        if (!MacScreen.CaptureArea(_display, r, _frameBuf)) return false;
        MacCv.BgraToGray(_frameBuf, r.Width, r.Height, _gray);
        return true;
    }

    /// <summary>Self-test: run one full scan on a given grayscale frame and return what was found.</summary>
    public PadTarget[] ScanFrameForTest(Cv.Mat gray)
    {
        lock (_sync)
        {
            if (_reload) { _reload = false; LoadTemplates(); }
            gray.CopyTo(_gray);
            BuildScaledTemplates(gray.Height);
            Cv.Cv2.Resize(_gray, _small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
            _hits.Clear();
            MatchBright(Math.Max(0.3, MacAppSettings.Instance.OverlayMatchScore - KeepMargin), BrightThreshold);
            Dedupe();
            return _kept.Select(k => k.Tpl.Icon.Target).ToArray();
        }
    }

    



    void ScanOnce(long now)
    {
        var r = _target;
        int w = r.Width, h = r.Height;
        long c0 = Stopwatch.GetTimestamp();
        if (_tplHeight != h) lock (_sync) BuildScaledTemplates(h);
        if (!CaptureFrame(r)) return;
        Cv.Cv2.Resize(_gray, _small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
        long c1 = Stopwatch.GetTimestamp();

        var set = MacAppSettings.Instance;
        double thr = Math.Clamp(set.OverlayMatchScore, 0.3, 0.99);
        // Hysteresis: match at a slightly lower score so a label that's already showing survives stream
        // blur/compression; only hits >= thr may start a NEW label (see the track merge below).
        double thrKeep = Math.Max(0.3, thr - KeepMargin);
        _hits.Clear();
        MatchBright(thrKeep, BrightThreshold);
        Dedupe();
        long c2 = Stopwatch.GetTimestamp();
        double capMs = (c1 - c0) * 1000.0 / Stopwatch.Frequency, matMs = (c2 - c1) * 1000.0 / Stopwatch.Frequency;
        CaptureMs = CaptureMs == 0 ? capMs : CaptureMs * 0.9 + capMs * 0.1;
        MatchMs = MatchMs == 0 ? matMs : MatchMs * 0.9 + matMs * 0.1;

        lock (_sync)
        {
            MergeHits(now, thr, c0);
            PublishIfChanged(r);
        }
    }

    static int Dist2(Drw.Rectangle a, Drw.Rectangle b)
    {
        int dx = (a.X + a.Width / 2) - (b.X + b.Width / 2), dy = (a.Y + a.Height / 2) - (b.Y + b.Height / 2);
        return dx * dx + dy * dy;
    }

    readonly HashSet<Track> _claimed = new();

    /// <summary>Template + one size step either side (scan thread only: FullAt's cache isn't thread-safe).</summary>
    void SetSizes(Track tr, Hit hit)
    {
        tr.Tpl = hit.Tpl; tr.S = hit.S;
        if (hit.Q < 0 || !hit.S.FullRes) { tr.Sizes = new[] { hit.S }; return; }
        var list = new List<STpl>(3);
        foreach (int q in new[] { hit.Q - 1, hit.Q, hit.Q + 1 })
        {
            var st = q == hit.Q ? hit.S : FullAt(hit.Tpl, q);
            if (st != null) list.Add(st);
        }
        tr.Sizes = list.ToArray();
    }

    /// <summary>
    /// Full-scan hits → labels. Pass 1 matches hits to the label already sitting on them; pass 2 lets a hit
    /// that jumped (fast camera move) take over the nearest unclaimed label of the same button instead of
    /// spawning a second "ghost" label while the old one waits out HoldMs.
    /// </summary>
    void MergeHits(long now, double thr, long stamp)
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
            _claimed.Add(best); best.Last = now; best.FailSince = 0;
            // The follower measures sub-pixel at ~60/s; a full-scan hit (whole pixels, older frame) only takes over
            // when following has stalled.
            if (now - best.Followed > 120) { Place(best, hit.Rect, stamp); SetSizes(best, hit); }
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
            if (best != null) { _claimed.Add(best); Place(best, hit.Rect, stamp); SetSizes(best, hit); best.Last = now; best.FailSince = 0; continue; }
            if (hit.Score < thr) continue; // weak hit: may keep an existing label alive, never start one
            var tr = new Track { Target = hit.Tpl.Icon.Target, Last = now };
            Place(tr, hit.Rect, stamp); SetSizes(tr, hit);
            _tracks.Add(tr); _claimed.Add(tr);
        }
        // One label per spot: a different button's label still sitting where this scan found a button is stale
        // (e.g. a frame misread as one button, then followed) - the newest scan verdict wins.
        foreach (var hit in _kept)
            _tracks.RemoveAll(t => t.Target != hit.Tpl.Icon.Target && !_claimed.Contains(t) && Overlaps(t.Rect, hit.Rect));
        Prune(now);
    }

    /// <summary>Centres closer than half the smaller box: the same on-screen icon.</summary>
    static bool Overlaps(Drw.Rectangle a, Drw.Rectangle b)
    {
        double dx = (a.X + a.Width / 2.0) - (b.X + b.Width / 2.0), dy = (a.Y + a.Height / 2.0) - (b.Y + b.Height / 2.0);
        double lim = Math.Min(Math.Max(a.Width, a.Height), Math.Max(b.Width, b.Height)) * 0.6;
        return dx * dx + dy * dy <= lim * lim;
    }

    // ---- Fast tracking: between full scans, re-find each shown icon in a small window around it ----
    // All follow-capture state below is owned by the follow thread only (never touched by the scan thread).
    readonly Cv.Mat _trkGray = new(), _trkSmall = new(), _trkRes = new();

    readonly List<(Track Tr, Drw.Rectangle Roi)> _trkRois = new();

    byte[] _trkBuf = Array.Empty<byte>();

    /// <summary>Follow thread: re-finds shown labels in small areas around them ~60x a second between full scans.</summary>
    void FollowLoop()
    {
        var sw = Stopwatch.StartNew();
        while (!_stop)
        {
            long t0 = sw.ElapsedTicks;
            bool active = false;
            try { active = FollowStep(); }
            catch (Exception ex) { PromptLog.Write("Follow step failed", ex); }
            double spent = (sw.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
            int ms = (int)Math.Ceiling((active ? TrackIntervalMs : 30) - spent);
            if (ms > 0) _stopEvt.Wait(ms);
        }
    }


    /// <summary>
    /// One follow step: plan the search windows (lock held briefly), grab the area around all labels WITHOUT the lock,
    /// then re-find each label's icon (lock held). Returns false when nothing is shown.
    /// </summary>
    bool FollowStep()
    {
        Drw.Rectangle r, union = Drw.Rectangle.Empty;
        double thrKeep;
        lock (_sync)
        {
            if (State != OverlayState.Scanning || _tracks.Count == 0 || _target.IsEmpty) return false;
            r = _target;
            thrKeep = Math.Max(0.3, Math.Clamp(MacAppSettings.Instance.OverlayMatchScore, 0.3, 0.99) - KeepMargin);
            var bounds = new Drw.Rectangle(0, 0, r.Width, r.Height);
            // Search window per label: its box grown by one icon size on every side.
            _trkRois.Clear();
            foreach (var tr in _tracks)
            {
                if (_trkRois.Count >= MaxTracked) break;
                if (tr.S == null || !tr.S.Alive) continue;
                int pad = Math.Max(tr.Rect.Width, tr.Rect.Height);
                var roi = Drw.Rectangle.Intersect(Drw.Rectangle.Inflate(tr.Rect, pad, pad), bounds);
                if (roi.Width < 8 || roi.Height < 8) continue;
                _trkRois.Add((tr, roi));
                union = union.IsEmpty ? roi : Drw.Rectangle.Union(union, roi);
            }
        }
        if (_trkRois.Count == 0) return true;

        int need = union.Width * union.Height * 4;
        if (_trkBuf.Length != need) _trkBuf = new byte[need];
        if (!MacScreen.CaptureArea(_display, union, _trkBuf)) return true;
        long stamp = Stopwatch.GetTimestamp();
        MacCv.BgraToGray(_trkBuf, union.Width, union.Height, _trkGray);
        lock (_sync) FollowAll(r, union, thrKeep, stamp);
        return true;
    }

    /// <summary>Follows every planned label inside one grabbed area (_trkGray = <paramref name="union"/>). Lock held.</summary>
    void FollowAll(Drw.Rectangle r, Drw.Rectangle union, double thrKeep, long stamp)
    {
        if (_target != r || State != OverlayState.Scanning) return; // target changed while capturing: re-plan next step
        long now = Environment.TickCount64;
        foreach (var (tr, roi) in _trkRois)
        {
            if (!_tracks.Contains(tr)) continue; // dropped by a full scan meanwhile
            using var sub = new Cv.Mat(_trkGray, new Cv.Rect(roi.X - union.X, roi.Y - union.Y, roi.Width, roi.Height));
            FollowIcon(tr, roi, sub, thrKeep, now, stamp);
        }
        Prune(now);
        PublishIfChanged(r);
    }



    /// <summary>
    /// Re-find one label's icon in its search window: tries its size and one step either side (prompts on world
    /// objects grow/shrink as you move), refines the peak to sub-pixel, and keeps D-pad labels on real D-pads.
    /// </summary>
    void FollowIcon(Track tr, Drw.Rectangle roi, Cv.Mat grayRoi, double thrKeep, long now, long stamp)
    {
        double bestScore = -1; STpl bestSt = null; double bx = 0, by = 0;
        var sizes = tr.Sizes ?? new[] { tr.S };
        foreach (var st in sizes)
        {
            if (st == null || !st.Alive) continue;
            double k = st.FullRes ? 1.0 : ScanScale;
            var img = grayRoi;
            if (!st.FullRes)
            {
                Cv.Cv2.Resize(grayRoi, _trkSmall, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
                img = _trkSmall;
            }
            if (img.Width < st.Img.Width || img.Height < st.Img.Height) continue;
            double score = BestMatch(img, st, _trkRes, out Cv.Point loc);
            if (score <= bestScore) continue;
            if (st.FullRes && tr.Tpl != null && IsDpad(tr.Tpl) && LevelDiff(img, loc.X, loc.Y, st, 0) > DpadLevelGate) continue;
            var (sx, sy) = SubPixel(_trkRes, loc);
            bestScore = score; bestSt = st;
            // icon centre in target-relative px
            bx = roi.X + (loc.X + sx + st.Img.Width / 2.0) / k;
            by = roi.Y + (loc.Y + sy + st.Img.Height / 2.0) / k;
        }
        if (tr.Tpl != null && IsRDisc(tr.Tpl)) thrKeep = Math.Max(thrKeep, RDiscKeep);
        if (bestSt == null || bestScore < thrKeep) { if (tr.FailSince == 0) tr.FailSince = now; return; } // not found: see Prune
        double kk = bestSt.FullRes ? 1.0 : ScanScale;
        int w = (int)Math.Round(bestSt.Img.Width / kk), h = (int)Math.Round(bestSt.Img.Height / kk);
        tr.S = bestSt;
        tr.Cx = bx; tr.Cy = by; tr.Stamp = stamp;
        tr.Rect = new Drw.Rectangle((int)Math.Round(bx - w / 2.0), (int)Math.Round(by - h / 2.0), w, h);
        tr.Last = now; tr.Followed = now; tr.FailSince = 0;
    }

    /// <summary>
    /// Drops labels whose button is gone: not confirmed for HoldMs, or missed by the follower on every frame for
    /// LostMs with no full scan seeing it there meanwhile. (Label traces: when a prompt jumps to another object the
    /// old label used to sit on the empty spot for the whole HoldMs while the follower scored 0.24-0.47 there - a
    /// real button scores 0.83-0.93.)
    /// </summary>
    void Prune(long now) =>
        _tracks.RemoveAll(t => now - t.Last > HoldMs || (t.FailSince != 0 && now - t.FailSince > LostMs));
    const int LostMs = 150;

    /// <summary>Sub-pixel offset of a correlation peak (parabola through the neighbours), each in [-0.5, 0.5].</summary>
    static (double dx, double dy) SubPixel(Cv.Mat res, Cv.Point p)
    {
        static double Fit(double l, double c, double r)
        {
            double den = l - 2 * c + r;
            return den < -1e-6 ? Math.Clamp((l - r) / (2 * den), -0.5, 0.5) : 0;
        }
        double dx = 0, dy = 0;
        if (p.X > 0 && p.X < res.Width - 1)
            dx = Fit(res.At<float>(p.Y, p.X - 1), res.At<float>(p.Y, p.X), res.At<float>(p.Y, p.X + 1));
        if (p.Y > 0 && p.Y < res.Height - 1)
            dy = Fit(res.At<float>(p.Y - 1, p.X), res.At<float>(p.Y, p.X), res.At<float>(p.Y + 1, p.X));
        return (dx, dy);
    }

    void PublishIfChanged(Drw.Rectangle r)
    {
        // Publish only when the visible set changed.
        var scen = _engine.CurrentScenario ?? "";
        var hc = new HashCode();
        hc.Add(r);
        hc.Add(scen, StringComparer.OrdinalIgnoreCase);
        foreach (var t in _tracks.OrderBy(x => x.Target).ThenBy(x => x.Rect.X).ThenBy(x => x.Rect.Y))
        {
            hc.Add(t.Target); hc.Add(t.Rect.Width); hc.Add(t.Rect.Height);
            hc.Add((int)Math.Round(t.Cx * 4)); hc.Add((int)Math.Round(t.Cy * 4)); // quarter-pixel moves publish
        }
        int sig = hc.ToHashCode();
        if (_tracks.Count == 0)
        {
            if (_published) { _published = false; _lastSig = 0; _publish(new PromptSnapshot(r, Array.Empty<PromptHit>(), scen)); }
            return;
        }
        if (_published && sig == _lastSig) return;
        _published = true; _lastSig = sig;
        _publish(new PromptSnapshot(r, _tracks.Select(t => new PromptHit(t.Target, t.Rect, t.Cx, t.Cy, t.Stamp)).ToArray(), scen));
    }

    /// <summary>Fast path: icons are bright glyphs, so only match templates around bright blobs of roughly icon size.</summary>
    readonly List<(Tpl T, int Q, double S)> _rough = new();
    readonly Dictionary<PadTarget, (double S, Drw.Rectangle R, Tpl T, int Q)> _per = new();

    /// <summary>
    /// Fast path. 1) bright blobs at scan scale; 2) per blob, every template whose bright-blob shape fits gets a
    /// rough masked match at scan scale (one size); 3) the 2 best get a full-resolution masked match at 3 sizes;
    /// 4) the best button wins if it scores &gt;= thr and beats the best *different* button by WinMargin.
    /// Tested offline on the game's controls screen at 70% / 130% and pasted over noise: 13-14 of 16 icons found,
    /// none misidentified.
    /// </summary>
    void MatchBright(double thr, double bright)
    {
        if (bright != _blobThr) ComputeBlobs(bright);
        Cv.Cv2.Threshold(_small, _bin, bright, 255, Cv.ThresholdTypes.Binary);
        // Third candidate source (taken before any dilation): solid bright shapes of the raw mask. An icon on a bright
        // surface (e.g. the ATM's Y next to the screen glow) is separated from it only by its thin dark outline,
        // which the joining dilation bridges. Only mostly-filled shapes (icon discs, not text strokes), and never
        // used for D-pads (whose bright part is a small arm that already has strict checks).
        Cv.Cv2.FindContours(_bin, out Cv.Point[][] contoursRaw, out Cv.HierarchyIndex[] _, Cv.RetrievalModes.External, Cv.ContourApproximationModes.ApproxSimple);
        // Second candidate source: the same mask with 1-2 px lines removed. Menus attach thin white connector
        // lines to icons (e.g. the shop list's A), which merge into one tall blob that fails the shape check.
        // Removing lines everywhere would break icons with thin white parts (LB/RB/View...), so use both.
        Cv.Cv2.MorphologyEx(_bin, _binOpen, Cv.MorphTypes.Open, _kernel3);
        Cv.Cv2.Dilate(_binOpen, _binOpen, _kernel);
        Cv.Cv2.Dilate(_bin, _bin, _kernel); // join glyph strokes / letter-split shapes into one blob
        Cv.Cv2.FindContours(_bin, out Cv.Point[][] contours, out Cv.HierarchyIndex[] _, Cv.RetrievalModes.External, Cv.ContourApproximationModes.ApproxSimple);
        Cv.Cv2.FindContours(_binOpen, out Cv.Point[][] contoursOpen, out Cv.HierarchyIndex[] _, Cv.RetrievalModes.External, Cv.ContourApproximationModes.ApproxSimple);
        _boxes.Clear();
        foreach (var c in contours) _boxes.Add(Cv.Cv2.BoundingRect(c));
        int plain = _boxes.Count;
        foreach (var c in contoursOpen)
        {
            var bo = Cv.Cv2.BoundingRect(c);
            bool dup = false;
            for (int i = 0; i < plain && !dup; i++)
            {
                var b0 = _boxes[i];
                dup = Math.Abs(b0.X - bo.X) <= 1 && Math.Abs(b0.Y - bo.Y) <= 1 && Math.Abs(b0.Width - bo.Width) <= 1 && Math.Abs(b0.Height - bo.Height) <= 1;
            }
            if (!dup) _boxes.Add(bo);
        }
        int nonRaw = _boxes.Count;
        foreach (var c in contoursRaw)
        {
            var b = Cv.Cv2.BoundingRect(c);
            if (b.Width < 4 || b.Height < 4 || Cv.Cv2.ContourArea(c) < RawFillMin * b.Width * b.Height) continue;
            var br = new Cv.Rect(b.X - 2, b.Y - 2, b.Width + 4, b.Height + 4); // look like a 5x5-dilated box
            bool dup = false;
            for (int i = 0; i < _boxes.Count && !dup; i++)
            {
                var b0 = _boxes[i];
                dup = Math.Abs(b0.X - br.X) <= 1 && Math.Abs(b0.Y - br.Y) <= 1 && Math.Abs(b0.Width - br.Width) <= 1 && Math.Abs(b0.Height - br.Height) <= 1;
            }
            if (!dup) _boxes.Add(br);
        }

        _cands.Clear();
        for (int bi = 0; bi < _boxes.Count; bi++)
        {
            var box = _boxes[bi];
            bool rawOnly = bi >= nonRaw;
            if (box.Width < 5 || box.Height < 5) continue;
            double best = double.MaxValue;
            foreach (var t in _tpls)
                if ((!rawOnly || !IsDpad(t)) && BlobScale(t, box, out double sc)) best = Math.Min(best, Math.Abs(Math.Log(sc)));
            if (best < double.MaxValue) _cands.Add((box, best, rawOnly));
        }
        if (_cands.Count > MaxCandidates)
        {
            if (!_loggedCandCap) { _loggedCandCap = true; PromptLog.Write($"{_cands.Count} bright candidates; keeping the {MaxCandidates} most icon-like (raise the brightness threshold if this repeats)."); }
            _cands.Sort((x, y) => x.Dist.CompareTo(y.Dist));
            _cands.RemoveRange(MaxCandidates, _cands.Count - MaxCandidates);
        }

        foreach (var (box, _, rawOnly) in _cands)
        {
            // Stage 1: rough ranking at scan scale.
            _rough.Clear();
            foreach (var t in _tpls)
            {
                if (rawOnly && IsDpad(t)) continue;
                if (!BlobScale(t, box, out double sc)) continue;
                int q = (int)Math.Round(sc * ScaleSteps);
                var st = ScaledAt(t, q);
                if (st == null) continue;
                double sq = (double)q / ScaleSteps;
                int ex = box.X - (int)Math.Round(t.Blob.X * sq), ey = box.Y - (int)Math.Round(t.Blob.Y * sq);
                // D-pad icons are one small white arm on a plain grey cross: almost any small bright square in the
                // game has that shape and correlates well. Their absolute grey/white levels must match too.
                if (IsDpad(t) && LevelDiff(_small, ex, ey, st, 1) > DpadLevelGateRough) continue;
                var roiR = Clamp(new Cv.Rect(ex - 2, ey - 2, st.Img.Width + 4, st.Img.Height + 4), _small);
                if (roiR.Width < st.Img.Width || roiR.Height < st.Img.Height) continue;
                using var roi = new Cv.Mat(_small, roiR);
                _rough.Add((t, q, BestMatch(roi, st, _res, out _)));
            }
            if (_rough.Count == 0) continue;
            _rough.Sort((x, y) => y.S.CompareTo(x.S));

            // Stage 2: full resolution, 3 sizes, best 2 templates (+ the 3rd when its rough score is a near-tie with
            // the 2nd: look-alike R / letter discs can otherwise push the right button out of the top 2).
            _per.Clear();
            int nFine = Math.Min(_rough.Count, _rough.Count > 2 && _rough[2].S >= _rough[1].S - 0.03 ? 3 : 2);
            for (int i = 0; i < nFine; i++)
            {
                var (t, q0, _) = _rough[i];
                for (int q = q0 - 1; q <= q0 + 1; q++)
                {
                    var st = FullAt(t, q);
                    if (st == null) continue;
                    double sq = (double)q / ScaleSteps;
                    int ex = (int)Math.Round((box.X - t.Blob.X * sq) / ScanScale), ey = (int)Math.Round((box.Y - t.Blob.Y * sq) / ScanScale);
                    int px = Math.Max(3, (int)Math.Round(st.Img.Width * 0.3)), py = Math.Max(3, (int)Math.Round(st.Img.Height * 0.3));
                    var roiR = Clamp(new Cv.Rect(ex - px, ey - py, st.Img.Width + 2 * px, st.Img.Height + 2 * py), _gray);
                    if (roiR.Width < st.Img.Width || roiR.Height < st.Img.Height) continue;
                    using var roi = new Cv.Mat(_gray, roiR);
                    double v = BestMatch(roi, st, _res, out Cv.Point l);
                    if (IsDpad(t) && LevelDiff(_gray, roiR.X + l.X, roiR.Y + l.Y, st, 0) > DpadLevelGate) v = 0;
                    var target = t.Icon.Target;
                    if (!_per.TryGetValue(target, out var cur) || v > cur.S)
                        _per[target] = (v, new Drw.Rectangle(roiR.X + l.X, roiR.Y + l.Y, st.Img.Width, st.Img.Height), t, q);
                }
            }
            if (_per.Count == 0) continue;
            var top = _per.OrderByDescending(kv => kv.Value.S).First();
            double second = _per.Where(kv => kv.Key != top.Key).Select(kv => kv.Value.S).DefaultIfEmpty(0).Max();
            double need = IsDpad(top.Value.T) ? Math.Max(thr, DpadMinScore) : IsRDisc(top.Value.T) ? Math.Max(thr, RDiscMinScore) : thr;
            if (!(top.Value.S >= need) || top.Value.S - second < WinMargin) continue;
            if (IsRDisc(top.Value.T))
            {
                // must clearly beat every letter disc (B scores 0.72-0.75 against the plain R disc)
                double other = _per.Where(kv => !IsRDiscTarget(kv.Key)).Select(kv => kv.Value.S).DefaultIfEmpty(0).Max();
                if (top.Value.S - other < RDiscMargin) continue;
            }
            // Tracking follows the icon at full resolution with the exact template size that won.
            var trackTpl = FullAt(top.Value.T, top.Value.Q);
            if (trackTpl == null) continue;
            _hits.Add(new Hit(top.Value.T, top.Value.R, top.Value.S, trackTpl, top.Value.Q));
        }
    }

    const double WinMargin = 0.05; // the winning button must beat the best different button by this much
    const double RawFillMin = 0.58; // raw-mask candidates must fill this much of their box (discs yes, text strokes no; R discs with arrows ~0.6)
    // D-pad icons carry little detail (one white arm on a plain grey cross), so they get extra checks.
    // Tuned on a live 1080p capture of the stream (real D-pads differ from the template by 11-22 levels after
    // compression) and a prompt-free cluttered scene (stays at 0 false D-pads).
    const double DpadLevelGateRough = 45, DpadLevelGate = 30, DpadMinScore = 0.80;

    static bool IsDpad(Tpl t) => t.Icon.Target is PadTarget.DUp or PadTarget.DDown or PadTarget.DLeft or PadTarget.DRight;

    // "R" disc prompts (hotwire: right stick down, key cloner: rotate) are a letter in a white disc, like B / A / X / Y.
    // Measured: the plain R disc scores 0.67-0.75 on real B / A / X icons, the real icons score 0.9+.
    const double RDiscMinScore = 0.82, RDiscMargin = 0.10, RDiscKeep = 0.88; // keep: B under heavy compression still reaches 0.83, real R discs 0.95+
    static bool IsRDiscTarget(PadTarget t) => t is PadTarget.RStickDown or PadTarget.RStickRotate or PadTarget.RStickUpDown;
    static bool IsRDisc(Tpl t) => IsRDiscTarget(t.Icon.Target);

    /// <summary>
    /// Mean |frame - template| over the icon's pixels (mask) with the template's top-left at (x, y); with
    /// <paramref name="slack"/> &gt; 0 the best of the (2*slack+1)^2 nearby positions. Large when absolute
    /// brightness levels disagree even though the light/dark pattern correlates.
    /// </summary>
    static double LevelDiff(Cv.Mat img, int x, int y, STpl st, int slack)
    {
        double best = double.MaxValue;
        using var dif = new Cv.Mat();
        for (int oy = -slack; oy <= slack; oy++)
            for (int ox = -slack; ox <= slack; ox++)
            {
                var r = new Cv.Rect(x + ox, y + oy, st.Img.Width, st.Img.Height);
                if (r.X < 0 || r.Y < 0 || r.X + r.Width > img.Width || r.Y + r.Height > img.Height) continue;
                using var patch = new Cv.Mat(img, r);
                Cv.Cv2.Absdiff(patch, st.Img, dif);
                double m = st.Mask != null ? Cv.Cv2.Mean(dif, st.Mask).Val0 : Cv.Cv2.Mean(dif).Val0;
                if (m < best) best = m;
            }
        return best;
    }

    static Cv.Rect Clamp(Cv.Rect r, Cv.Mat m)
    {
        int x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y);
        int x1 = Math.Min(m.Width, r.X + r.Width), y1 = Math.Min(m.Height, r.Y + r.Height);
        return new Cv.Rect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>Template (and mask) at full resolution x q/ScaleSteps, cached. Null when too small.</summary>
    STpl FullAt(Tpl t, int q)
    {
        if (t.FullByScale.TryGetValue(q, out var st)) return st;
        double sc = (double)q / ScaleSteps;
        int w = (int)Math.Round(t.Full.Width * sc), h = (int)Math.Round(t.Full.Height * sc);
        if (w < 8 || h < 8) { t.FullByScale[q] = null; return null; }
        var m = new Cv.Mat();
        Cv.Cv2.Resize(t.Full, m, new Cv.Size(w, h), 0, 0, sc < 1 ? Cv.InterpolationFlags.Area : Cv.InterpolationFlags.Linear);
        st = new STpl { Img = m, Mask = t.Mask == null ? null : ResizeMask(t.Mask, w, h), FullRes = true };
        t.FullByScale[q] = st;
        return st;
    }

    const int ScaleSteps = 20;          // sizes are quantized to 5% steps (one cached template per step)
    const double MinScale = 0.3, MaxScale = 3.0, MaxAspectDiff = 1.2; // 1.2 tested best: fewer wrong candidates, faster
    double _blobThr = -1;

    /// <summary>Normalized match (masked when the icon has transparency). Returns the best score and its location.</summary>
    static double BestMatch(Cv.Mat img, STpl st, Cv.Mat res, out Cv.Point loc)
    {
        if (st.Mask != null) MaskedMatch(img, st.Img, st.Mask, res);
        else Cv.Cv2.MatchTemplate(img, st.Img, res, Cv.TemplateMatchModes.CCoeffNormed);
        if (st.Mask != null) SanitizeScores(res);
        Cv.Cv2.MinMaxLoc(res, out _, out double max, out _, out loc);
        return max;
    }

    /// <summary>Masked correlation can produce NaN/inf on perfectly flat patches; treat those as "no match".</summary>
    internal static void MaskedMatchPublic(Cv.Mat img, Cv.Mat tpl, Cv.Mat mask, Cv.Mat res) => MaskedMatch(img, tpl, mask, res);
    internal static void SanitizePublic(Cv.Mat res) => SanitizeScores(res);

    static void SanitizeScores(Cv.Mat res)
    {
        Cv.Cv2.PatchNaNs(res, 0);
        Cv.Cv2.Threshold(res, res, 1.0, 0, Cv.ThresholdTypes.TozeroInv); // > 1 (inf) -> 0
    }

    /// <summary>
    /// Masked CCoeffNormed match. Works around an OpenCV 4.10 bug: when the result is exactly 1 column x 4 rows
    /// (search area as wide as the template and 3 px taller) OpenCV mistakes a 4-value column for a Scalar and throws
    /// "input arrays ... have different types" (offline: 2143 of 136080 calls, every one of them this shape; it was
    /// the rare "Scan failed" in crash.log). That shape is matched as two overlapping 1x3 halves instead.
    /// </summary>
    static void MaskedMatch(Cv.Mat img, Cv.Mat tpl, Cv.Mat mask, Cv.Mat res)
    {
        if (img.Width - tpl.Width + 1 == 1 && img.Height - tpl.Height + 1 == 4)
        {
            using var top = new Cv.Mat(img, new Cv.Rect(0, 0, img.Width, img.Height - 1));
            using var bottom = new Cv.Mat(img, new Cv.Rect(0, 1, img.Width, img.Height - 1));
            using var rTop = new Cv.Mat();
            using var rBottom = new Cv.Mat();
            Cv.Cv2.MatchTemplate(top, tpl, rTop, Cv.TemplateMatchModes.CCoeffNormed, mask);       // positions 0..2
            Cv.Cv2.MatchTemplate(bottom, tpl, rBottom, Cv.TemplateMatchModes.CCoeffNormed, mask); // positions 1..3
            res.Create(4, 1, Cv.MatType.CV_32FC1);
            for (int y = 0; y < 3; y++) res.Set(y, 0, rTop.At<float>(y, 0));
            res.Set(3, 0, rBottom.At<float>(2, 0));
            return;
        }
        Cv.Cv2.MatchTemplate(img, tpl, res, Cv.TemplateMatchModes.CCoeffNormed, mask);
    }

    static Cv.Mat ResizeMask(Cv.Mat mask, int w, int h)
    {
        var m = new Cv.Mat();
        Cv.Cv2.Resize(mask, m, new Cv.Size(w, h), 0, 0, Cv.InterpolationFlags.Nearest);
        return m;
    }

    /// <summary>Scale at which template <paramref name="t"/>'s bright blob would look like <paramref name="box"/>; false if the shapes disagree.</summary>
    static bool BlobScale(Tpl t, Cv.Rect box, out double scale)
    {
        scale = 0;
        if (t.Blob.Width < 5 || t.Blob.Height < 5) return false;
        // Both boxes were dilated by the same 5x5 kernel (+4 px); compare the undilated sizes.
        double sx = (box.Width - 4.0) / (t.Blob.Width - 4.0), sy = (box.Height - 4.0) / (t.Blob.Height - 4.0);
        if (sx <= 0 || sy <= 0) return false;
        if (IsDpad(t))
        {
            // A D-pad's bright part is one small arm (~7x9 px at 1080p, half res): one pixel of stream blur on a
            // side swings its aspect ratio a lot. Only reject if the shapes disagree beyond +-1 px per side.
            double sxLo = (box.Width - 5.0) / (t.Blob.Width - 4.0), sxHi = (box.Width - 3.0) / (t.Blob.Width - 4.0);
            double syLo = (box.Height - 5.0) / (t.Blob.Height - 4.0), syHi = (box.Height - 3.0) / (t.Blob.Height - 4.0);
            double gap = sxLo > syHi ? sxLo / Math.Max(1e-6, syHi) : syLo > sxHi ? syLo / Math.Max(1e-6, sxHi) : 1.0;
            if (gap > MaxAspectDiff) return false;
        }
        else if (Math.Max(sx, sy) / Math.Min(sx, sy) > MaxAspectDiff) return false;
        scale = Math.Sqrt(sx * sy);
        return scale >= MinScale && scale <= MaxScale;
    }

    /// <summary>Template (and mask) resized to scan scale x q/ScaleSteps, cached. Null when too small to match reliably.</summary>
    STpl ScaledAt(Tpl t, int q)
    {
        if (t.ByScale.TryGetValue(q, out var st)) return st;
        double sc = ScanScale * q / ScaleSteps;
        int w = (int)Math.Round(t.Full.Width * sc), h = (int)Math.Round(t.Full.Height * sc);
        if (w < 6 || h < 6) { t.ByScale[q] = null; return null; }
        var m = new Cv.Mat();
        Cv.Cv2.Resize(t.Full, m, new Cv.Size(w, h), 0, 0, sc < 1 ? Cv.InterpolationFlags.Area : Cv.InterpolationFlags.Linear);
        st = new STpl { Img = m, Mask = t.Mask == null ? null : ResizeMask(t.Mask, w, h) };
        t.ByScale[q] = st;
        return st;
    }

    /// <summary>Measures each template's largest bright blob at scan scale, processed exactly like a frame.</summary>
    void ComputeBlobs(double bright)
    {
        _blobThr = bright;
        foreach (var t in _tpls)
        {
            t.Blob = default;
            const int pad = 6; // full-res pixels; keeps the 5x5 dilation from being clipped at the template edge
            using var fullP = new Cv.Mat();
            Cv.Cv2.CopyMakeBorder(t.Full, fullP, pad, pad, pad, pad, Cv.BorderTypes.Constant, Cv.Scalar.All(0));
            using var small = new Cv.Mat();
            using var bin = new Cv.Mat();
            Cv.Cv2.Resize(fullP, small, new Cv.Size(), ScanScale, ScanScale, Cv.InterpolationFlags.Area);
            Cv.Cv2.Threshold(small, bin, bright, 255, Cv.ThresholdTypes.Binary);
            if (t.Mask != null)
            {
                using var maskP = new Cv.Mat();
                Cv.Cv2.CopyMakeBorder(t.Mask, maskP, pad, pad, pad, pad, Cv.BorderTypes.Constant, Cv.Scalar.All(0));
                using var ms = ResizeMask(maskP, small.Width, small.Height);
                Cv.Cv2.BitwiseAnd(bin, ms, bin); // transparent pixels never count as bright
            }
            Cv.Cv2.Dilate(bin, bin, _kernel);
            Cv.Cv2.FindContours(bin, out Cv.Point[][] cs, out Cv.HierarchyIndex[] _, Cv.RetrievalModes.External, Cv.ContourApproximationModes.ApproxSimple);
            double bestArea = 0;
            foreach (var c in cs)
            {
                var r = Cv.Cv2.BoundingRect(c);
                if (r.Width * r.Height > bestArea) { bestArea = r.Width * r.Height; t.Blob = r; }
            }
            t.Blob.X -= (int)(pad * ScanScale); t.Blob.Y -= (int)(pad * ScanScale); // back to unpadded template coords
            if (bestArea == 0) PromptLog.Write($"Icon {t.Icon.File} has no part brighter than {bright:0}; it can only be found in thorough mode.");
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
        try { _followThread?.Join(1000); } catch { }
        DisposeBuffers();
        DisposeTemplates(scaledOnly: false);
        _gray.Dispose(); _small.Dispose(); _bin.Dispose(); _res.Dispose(); _kernel.Dispose(); _kernel3.Dispose(); _binOpen.Dispose();
    }
}

