using System;
using System.IO;
using Cv = OpenCvSharp;

namespace ReBuns;

/// <summary>
/// Training data for a future On Foot / Vehicle image classifier: about once a second saves a small colour copy of the
/// game frame into samples\&lt;current scenario&gt;\. The scenario the player keeps set with F1-F4 is the label, so frames
/// right after a scenario change (the player may not have pressed the key yet / just pressed it) are skipped, and so
/// are frames that barely differ from the last one saved (standing still, menus).
/// </summary>
sealed class SampleRecorder : IDisposable
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "samples");
    const int IntervalMs = 1000, SettleMs = 2000, OutW = 384, OutH = 216;
    const double MinChange = 3.0; // mean gray difference (0-255) to the last saved frame

    readonly Cv.Mat _small = new(), _smallGray = new(), _lastGray = new();
    long _next, _scenarioSince;
    string _scenario = "";
    public int Saved { get; private set; }

    /// <summary>Called with each captured frame; <paramref name="grab"/> fills a full-frame BGRA copy (only when a sample is due).</summary>
    public void Offer(string scenario, Func<Cv.Mat, bool> grab, Cv.Mat bgraFull)
    {
        long now = Environment.TickCount64;
        if (scenario != _scenario) { _scenario = scenario; _scenarioSince = now; }
        if (now < _next || now - _scenarioSince < SettleMs || string.IsNullOrWhiteSpace(scenario)) return;
        _next = now + IntervalMs;
        if (!grab(bgraFull) || bgraFull.Empty() || bgraFull.Height < 200) return;

        Cv.Cv2.Resize(bgraFull, _small, new Cv.Size(OutW, OutH), 0, 0, Cv.InterpolationFlags.Area);
        Cv.Cv2.CvtColor(_small, _smallGray, Cv.ColorConversionCodes.BGRA2GRAY);
        if (!_lastGray.Empty())
        {
            using var diff = new Cv.Mat();
            Cv.Cv2.Absdiff(_smallGray, _lastGray, diff);
            if (Cv.Cv2.Mean(diff).Val0 < MinChange) return;
        }
        _smallGray.CopyTo(_lastGray);

        string dir = Path.Combine(Folder, Safe(scenario));
        Directory.CreateDirectory(dir);
        using var bgr = new Cv.Mat();
        Cv.Cv2.CvtColor(_small, bgr, Cv.ColorConversionCodes.BGRA2BGR);
        string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".jpg");
        Cv.Cv2.ImWrite(file, bgr, new Cv.ImageEncodingParam(Cv.ImwriteFlags.JpegQuality, 90));
        Saved++;
    }

    static string Safe(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        return s.Replace(" ", "").Trim();
    }

    /// <summary>Number of saved samples per scenario folder, e.g. "On Foot 812, Land-WaterVehicles 640".</summary>
    public static string Summary()
    {
        try
        {
            if (!Directory.Exists(Folder)) return "none yet";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var d in Directory.GetDirectories(Folder))
                parts.Add($"{Path.GetFileName(d)} {Directory.GetFiles(d, "*.jpg").Length}");
            return parts.Count == 0 ? "none yet" : string.Join(", ", parts);
        }
        catch { return "?"; }
    }

    public void Dispose() { _small.Dispose(); _smallGray.Dispose(); _lastGray.Dispose(); }
}
