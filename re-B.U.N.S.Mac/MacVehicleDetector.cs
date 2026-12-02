using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace ReBuns;

/// <summary>CoreGraphics screen capture straight into small BGRA buffers (needs the Screen Recording permission).</summary>
public static class MacScreen
{
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [StructLayout(LayoutKind.Sequential)] struct CGRect { public double X, Y, W, H; }

    [DllImport(CG)] static extern uint CGMainDisplayID();
    [DllImport(CG)] static extern int CGGetActiveDisplayList(uint max, [Out] uint[] displays, out uint count);
    [DllImport(CG)] static extern IntPtr CGDisplayCreateImage(uint display);
    [DllImport(CG)] static extern nuint CGDisplayPixelsWide(uint display);
    [DllImport(CG)] static extern nuint CGDisplayPixelsHigh(uint display);
    [DllImport(CG)] static extern nuint CGImageGetWidth(IntPtr image);
    [DllImport(CG)] static extern nuint CGImageGetHeight(IntPtr image);
    [DllImport(CG)] static extern void CGImageRelease(IntPtr image);
    [DllImport(CG)] static extern IntPtr CGColorSpaceCreateDeviceRGB();
    [DllImport(CG)] static extern void CGColorSpaceRelease(IntPtr cs);
    [DllImport(CG)] static extern IntPtr CGBitmapContextCreate(IntPtr data, nuint w, nuint h, nuint bitsPerComponent, nuint bytesPerRow, IntPtr cs, uint bitmapInfo);
    [DllImport(CG)] static extern void CGContextRelease(IntPtr ctx);
    [DllImport(CG)] static extern void CGContextSetInterpolationQuality(IntPtr ctx, int quality);
    [DllImport(CG)] static extern void CGContextDrawImage(IntPtr ctx, CGRect rect, IntPtr image);
    [DllImport(CG)] static extern bool CGPreflightScreenCaptureAccess();
    [DllImport(CG)] static extern bool CGRequestScreenCaptureAccess();

    const uint BgraInfo = 2 /* kCGImageAlphaPremultipliedFirst */ | (2 << 12) /* kCGBitmapByteOrder32Little */;

    public static bool HasPermission()
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try { return CGPreflightScreenCaptureAccess(); } catch { return false; }
    }

    /// <summary>Shows the macOS Screen Recording prompt (once; afterwards the user has to enable it in System Settings).</summary>
    public static bool RequestPermission()
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try { return CGRequestScreenCaptureAccess(); } catch { return false; }
    }

    public static void OpenPermissionSettings()
    {
        try { Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") { UseShellExecute = true }); } catch { }
    }

    /// <summary>"Display 1 (main) 2560x1440" etc.</summary>
    public static List<string> DisplayNames()
    {
        var list = new List<string>();
        if (!OperatingSystem.IsMacOS()) return list;
        try
        {
            var ids = Displays(); uint main = CGMainDisplayID();
            for (int i = 0; i < ids.Length; i++)
                list.Add($"Display {i + 1}{(ids[i] == main ? " (main)" : "")}  {CGDisplayPixelsWide(ids[i])}x{CGDisplayPixelsHigh(ids[i])}");
        }
        catch { }
        return list;
    }

    static uint[] Displays()
    {
        var ids = new uint[16];
        if (CGGetActiveDisplayList(16, ids, out uint n) != 0 || n == 0) return new[] { CGMainDisplayID() };
        // put the main display first so index 0 = main
        var arr = ids.Take((int)n).ToList(); uint main = CGMainDisplayID();
        if (arr.Remove(main)) arr.Insert(0, main);
        return arr.ToArray();
    }

    [DllImport(CG)] static extern CGRect CGDisplayBounds(uint display);
    [DllImport(CG)] static extern IntPtr CGDisplayCopyDisplayMode(uint display);
    [DllImport(CG)] static extern nuint CGDisplayModeGetPixelWidth(IntPtr mode);
    [DllImport(CG)] static extern nuint CGDisplayModeGetPixelHeight(IntPtr mode);
    [DllImport(CG)] static extern void CGDisplayModeRelease(IntPtr mode);
    [DllImport(CG)] static extern IntPtr CGWindowListCreateImage(CGRect bounds, uint listOption, uint windowId, uint imageOption);
    [DllImport(CG)] static extern IntPtr CGImageCreateWithImageInRect(IntPtr image, CGRect rect);

    /// <summary>
    /// Window number of our overlay window: captures take everything on screen BELOW it, so the detectors never see
    /// our own labels (on Windows this is SetWindowDisplayAffinity). 0 = no overlay window.
    /// </summary>
    public static volatile uint ExcludeWindowId;

    /// <summary>Display <paramref name="index"/>: CoreGraphics id, global bounds in points and pixels per point.</summary>
    static bool Geometry(int index, out uint id, out CGRect pts, out double scale)
    {
        var ids = Displays();
        id = ids[Math.Clamp(index, 0, ids.Length - 1)];
        pts = CGDisplayBounds(id);
        scale = 1;
        if (pts.W < 1 || pts.H < 1) return false;
        IntPtr mode = CGDisplayCopyDisplayMode(id);
        if (mode != IntPtr.Zero)
        {
            double pw = CGDisplayModeGetPixelWidth(mode);
            CGDisplayModeRelease(mode);
            if (pw > 0) scale = pw / pts.W;
        }
        return true;
    }

    /// <summary>Size of display <paramref name="index"/> in pixels as (0, 0, w, h), and its pixels per point.</summary>
    public static bool DisplayPixels(int index, out System.Drawing.Rectangle px, out double scale)
    {
        px = System.Drawing.Rectangle.Empty; scale = 1;
        if (!OperatingSystem.IsMacOS()) return false;
        try
        {
            if (!Geometry(index, out _, out var pts, out scale)) return false;
            px = new System.Drawing.Rectangle(0, 0, (int)Math.Round(pts.W * scale), (int)Math.Round(pts.H * scale));
            return true;
        }
        catch { return false; }
    }

    /// <summary>Global position (points, top-left origin) of display <paramref name="index"/> and its pixels per point.</summary>
    public static bool DisplayPoints(int index, out double x, out double y, out double w, out double h, out double scale)
    {
        x = y = w = h = 0; scale = 1;
        if (!OperatingSystem.IsMacOS()) return false;
        try
        {
            if (!Geometry(index, out _, out var pts, out scale)) return false;
            x = pts.X; y = pts.Y; w = pts.W; h = pts.H;
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Image of area <paramref name="px"/> (display pixels, null = whole display) of display <paramref name="index"/>, without our
    /// overlay window. Caller releases. Falls back to a plain display grab where window-list capture is unavailable.
    /// </summary>
    static IntPtr Grab(int index, System.Drawing.Rectangle? px)
    {
        if (!Geometry(index, out uint id, out var pts, out double scale)) return IntPtr.Zero;
        var area = px ?? new System.Drawing.Rectangle(0, 0, (int)Math.Round(pts.W * scale), (int)Math.Round(pts.H * scale));
        var g = new CGRect { X = pts.X + area.X / scale, Y = pts.Y + area.Y / scale, W = area.Width / scale, H = area.Height / scale };
        uint ex = ExcludeWindowId;
        IntPtr img = IntPtr.Zero;
        try { img = CGWindowListCreateImage(g, ex != 0 ? 4u /* OnScreenBelowWindow */ : 1u /* OnScreenOnly */, ex, 0); } catch { }
        if (img != IntPtr.Zero) return img;
        IntPtr full = CGDisplayCreateImage(id);
        if (full == IntPtr.Zero || px == null) return full;
        img = CGImageCreateWithImageInRect(full, new CGRect { X = area.X, Y = area.Y, W = area.Width, H = area.Height });
        CGImageRelease(full);
        return img;
    }

    static unsafe bool Draw(IntPtr img, IntPtr cs, byte[] buf, int w, int h)
    {
        fixed (byte* p = buf)
        {
            IntPtr ctx = CGBitmapContextCreate((IntPtr)p, (nuint)w, (nuint)h, 8, (nuint)(w * 4), cs, BgraInfo);
            if (ctx == IntPtr.Zero) return false;
            CGContextSetInterpolationQuality(ctx, 3 /* kCGInterpolationHigh */);
            CGContextDrawImage(ctx, new CGRect { X = 0, Y = 0, W = w, H = h }, img);
            CGContextRelease(ctx);
        }
        return true;
    }

    /// <summary>
    /// Captures display <paramref name="index"/> and draws it, scaled, into each target BGRA buffer (w x h x 4 bytes).
    /// Returns false without permission or on failure.
    /// </summary>
    public static bool Capture(int index, params (byte[] buf, int w, int h)[] targets)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        IntPtr img = Grab(index, null);
        if (img == IntPtr.Zero) return false;
        IntPtr cs = CGColorSpaceCreateDeviceRGB();
        try
        {
            if (CGImageGetWidth(img) < 64 || CGImageGetHeight(img) < 64) return false;
            foreach (var (buf, w, h) in targets)
                if (!Draw(img, cs, buf, w, h)) return false;
            return true;
        }
        finally { CGColorSpaceRelease(cs); CGImageRelease(img); }
    }

    /// <summary>Area <paramref name="px"/> (display pixels) at full resolution into <paramref name="buf"/> (w x h x 4 BGRA).</summary>
    public static bool CaptureArea(int index, System.Drawing.Rectangle px, byte[] buf)
    {
        if (!OperatingSystem.IsMacOS() || px.Width <= 0 || px.Height <= 0) return false;
        IntPtr img = Grab(index, px);
        if (img == IntPtr.Zero) return false;
        IntPtr cs = CGColorSpaceCreateDeviceRGB();
        try { return Draw(img, cs, buf, px.Width, px.Height); }
        finally { CGColorSpaceRelease(cs); CGImageRelease(img); }
    }
}

/// <summary>The same On Foot / Vehicle model as Windows (Hud/vehicle.onnx), run with ONNX Runtime on 256x144 BGR in [0,1].</summary>
public sealed class VehicleModel : IDisposable
{
    public const int InW = 256, InH = 144;
    readonly InferenceSession _session;
    readonly DenseTensor<float> _input = new(new[] { 1, 3, InH, InW });

    VehicleModel(InferenceSession s) { _session = s; }

    public static VehicleModel TryCreate(out string error)
    {
        error = null;
        try
        {
            using var s = typeof(VehicleModel).Assembly.GetManifestResourceStream("vehicle.onnx");
            if (s == null) { error = "model missing"; return null; }
            using var ms = new MemoryStream(); s.CopyTo(ms);
            var opts = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
            return new VehicleModel(new InferenceSession(ms.ToArray(), opts));
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    /// <summary>(vehicle vs on foot, menu) probabilities for this 256x144 BGRA frame (see MenuSwitch.FromLogits).</summary>
    public (double Vehicle, double Menu) Classify(byte[] bgra)
    {
        const int plane = InW * InH;
        var t = _input.Buffer.Span;
        for (int i = 0, o = 0; i < plane; i++, o += 4)
        {
            t[i] = bgra[o] / 255f;              // B
            t[plane + i] = bgra[o + 1] / 255f;  // G
            t[2 * plane + i] = bgra[o + 2] / 255f; // R
        }
        using var res = _session.Run(new[] { NamedOnnxValue.CreateFromTensor("x", _input) });
        var logits = res.First().AsEnumerable<float>().ToArray();
        return MenuSwitch.FromLogits(logits);
    }

    public void Dispose() => _session.Dispose();
}

/// <summary>
/// Experimental: watches the screen ~5x a second while the pad is locked and switches On Foot / Vehicles from the picture
/// (same rules as Windows: quick after F, otherwise only on a long near-certain run). Can also record training samples.
/// </summary>
public sealed class MacVehicleDetector : IDisposable
{
    const int IntervalMs = 200;
    const int Window = 8; const double ToVehicle = 0.95, ToFoot = 0.05;
    const long ArmedMs = 5000; const int ArmedN = 3; const double ArmedVeh = 0.7, ArmedFoot = 0.3;

    readonly MacEngine _engine;
    readonly Thread _thread;
    volatile bool _stop;
    VehicleModel _model; bool _modelFailed;
    readonly byte[] _small = new byte[VehicleModel.InW * VehicleModel.InH * 4];
    readonly Queue<double> _recent = new(), _afterPress = new();
    long _seenPress; bool _armedDone;
    readonly MacSampleRecorder _rec = new();

    public double Average { get; private set; } = -1;
    public string Status { get; private set; } = "off";

    public MacVehicleDetector(MacEngine engine)
    {
        _engine = engine;
        _thread = new Thread(Loop) { IsBackground = true, Name = "re-B.U.N.S vehicle detector", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    void Loop()
    {
        while (!_stop)
        {
            Thread.Sleep(IntervalMs);
            try { Step(); }
            catch (Exception ex) { Status = "error: " + ex.Message; }
        }
    }

    void Step()
    {
        var s = MacAppSettings.Instance;
        bool detect = s.AutoScenarioFromPicture, record = s.RecordScenarioSamples;
        if ((!detect && !record) || !_engine.Active)
        {
            Reset();
            Status = !detect && !record ? "off" : "waiting (start and lock the pad)";
            return;
        }
        if (!MacScreen.HasPermission()) { Status = "needs Screen Recording permission"; return; }

        long lastF = _engine.LastEnterExitMs, now = Environment.TickCount64;
        bool recordNow = record && (lastF == 0 || now - lastF > MacSampleRecorder.SkipAfterEnterExitMs) && _rec.Due(_engine.CurrentScenario);
        string rec = record ? $"recording ({_rec.Saved} this session)" : "";
        if (!detect && !recordNow) { Status = rec; return; }
        bool ok = recordNow
            ? MacScreen.Capture(s.DetectorDisplay, (_small, VehicleModel.InW, VehicleModel.InH), (_rec.Buffer, MacSampleRecorder.OutW, MacSampleRecorder.OutH))
            : MacScreen.Capture(s.DetectorDisplay, (_small, VehicleModel.InW, VehicleModel.InH));
        if (!ok) { Status = "screen capture failed"; return; }
        if (recordNow) { _rec.Save(_engine.CurrentScenario); rec = $"recording ({_rec.Saved} this session)"; }
        if (!detect) { Status = rec; return; }

        if (_model == null && !_modelFailed)
        {
            _model = VehicleModel.TryCreate(out var err);
            _modelFailed = _model == null;
            if (_modelFailed) { Status = "model failed: " + err; return; }
        }
        if (_model == null) return;

        var (pv, pm) = _model.Classify(_small);
        Update(pv, pm, now, lastF);
        Status = (rec.Length > 0 ? rec + ", " : "") + (_menu.InMenu ? "menu" : $"vehicle {Average:P0}");
    }

    readonly MenuSwitch _menu = new();

    void Update(double p, double pMenu, long now, long press)
    {
        // Menus use the On Foot controls; the previous controls come back when the menu closes.
        if (_menu.Step(pMenu, _engine.CurrentScenario, _engine.SetScenario, null)) return;
        _recent.Enqueue(p);
        while (_recent.Count > Window) _recent.Dequeue();
        Average = _recent.Average();

        if (press != _seenPress) { _seenPress = press; _afterPress.Clear(); _armedDone = false; }
        if (press != 0 && !_armedDone && now - press <= ArmedMs)
        {
            _afterPress.Enqueue(p);
            while (_afterPress.Count > ArmedN) _afterPress.Dequeue();
            if (_afterPress.Count == ArmedN && TrySwitch(_afterPress.Average(), ArmedVeh, ArmedFoot)) { _armedDone = true; _recent.Clear(); }
            return;
        }
        if (_recent.Count >= Window) TrySwitch(Average, ToVehicle, ToFoot);
    }

    bool TrySwitch(double avg, double toVeh, double toFoot)
    {
        string cur = _engine.CurrentScenario;
        if (avg >= toVeh && string.Equals(cur, MacEngine.ScenarioOnFoot, StringComparison.OrdinalIgnoreCase)) { _engine.SetScenario(MacEngine.ScenarioVehicles); return true; }
        if (avg <= toFoot && string.Equals(cur, MacEngine.ScenarioVehicles, StringComparison.OrdinalIgnoreCase)) { _engine.SetScenario(MacEngine.ScenarioOnFoot); return true; }
        return false;
    }

    void Reset() { _recent.Clear(); _afterPress.Clear(); _armedDone = false; Average = -1; _menu.Reset(); }

    /// <summary>Self-test: loads the model and classifies a blank frame (checks ONNX Runtime loads on this Mac).</summary>
    public static double SelfTestClassify()
    {
        using var m = VehicleModel.TryCreate(out var err) ?? throw new Exception("Vehicle model failed to load: " + err);
        return m.Classify(new byte[VehicleModel.InW * VehicleModel.InH * 4]).Vehicle;
    }

    public void Dispose() { _stop = true; _thread.Join(500); _model?.Dispose(); }
}

/// <summary>Training samples: about once a second a 384x216 JPEG into samples/&lt;scenario&gt;/ (same layout as Windows).</summary>
public sealed class MacSampleRecorder
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "samples");
    public const int OutW = 384, OutH = 216;
    public const long SkipAfterEnterExitMs = 3000; // getting in / out frames are ambiguous and often filed under the old scenario
    const int IntervalMs = 1000, SettleMs = 2000;
    const double MinChange = 3.0; // mean gray difference (0-255) to the last saved frame

    public readonly byte[] Buffer = new byte[OutW * OutH * 4];
    readonly byte[] _gray = new byte[OutW * OutH], _lastGray = new byte[OutW * OutH];
    bool _hasLast;
    long _next, _scenarioSince;
    string _scenario = "";
    public int Saved { get; private set; }

    /// <summary>True when a sample should be captured now for this scenario.</summary>
    public bool Due(string scenario)
    {
        long now = Environment.TickCount64;
        if (scenario != _scenario) { _scenario = scenario; _scenarioSince = now; }
        if (now < _next || now - _scenarioSince < SettleMs || string.IsNullOrWhiteSpace(scenario)) return false;
        _next = now + IntervalMs;
        return true;
    }

    /// <summary>Saves <see cref="Buffer"/> unless it barely changed since the last saved sample.</summary>
    public unsafe void Save(string scenario)
    {
        long diff = 0;
        for (int i = 0, o = 0; i < _gray.Length; i++, o += 4)
        {
            byte g = (byte)((Buffer[o] * 29 + Buffer[o + 1] * 150 + Buffer[o + 2] * 77) >> 8);
            _gray[i] = g;
            diff += Math.Abs(g - _lastGray[i]);
        }
        if (_hasLast && diff / (double)_gray.Length < MinChange) return;
        Array.Copy(_gray, _lastGray, _gray.Length); _hasLast = true;

        string dir = Path.Combine(Folder, Safe(scenario));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".jpg");
        var info = new SKImageInfo(OutW, OutH, SKColorType.Bgra8888, SKAlphaType.Premul);
        fixed (byte* p = Buffer)
        {
            using var img = SKImage.FromPixelCopy(info, (IntPtr)p, OutW * 4);
            using var data = img.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var fs = File.Create(file);
            data.SaveTo(fs);
        }
        Saved++;
    }

    static string Safe(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        s = s.Replace('/', '-');
        return s.Replace(" ", "").Trim();
    }

    public static string Summary()
    {
        try
        {
            if (!Directory.Exists(Folder)) return "none yet";
            var parts = Directory.GetDirectories(Folder).Select(d => $"{Path.GetFileName(d)} {Directory.GetFiles(d, "*.jpg").Length}").ToList();
            return parts.Count == 0 ? "none yet" : string.Join(", ", parts);
        }
        catch { return "?"; }
    }
}
