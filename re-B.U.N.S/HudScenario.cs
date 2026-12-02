using System.IO;
using Cv = OpenCvSharp;

namespace ReBuns;

/// <summary>
/// Automatic On Foot / Vehicles switching from GTA VI's HUD (grayscale game frame, any resolution, 16:9 HUD):
/// - the minimap (bottom-left) shows its player arrow while driving - and on foot after a D-pad-down press;
/// - D-pad down also shows the money with its two icons at the top right (getting shot while driving shows the
///   health bars at the top left, which is why those are NOT used).
/// Minimap arrow without money icons = in a vehicle; neither = on foot. Switches only when the stable HUD state
/// changes, so a scenario picked with F1-F4 is kept until the HUD actually changes.
/// Measured on 1080p stream captures (masked correlation): arrow 0.88-1.00 shown / &lt;= 0.39 not shown;
/// money icons 1.00 shown (D-pad, ATM, shop) / 0.27 while driving.
/// </summary>
public sealed class HudScenario : IDisposable
{
    public const string OnFoot = "On Foot", Vehicles = "Land / Water Vehicles";
    const double ArrowOn = 0.65, ArrowOff = 0.50, MoneyOn = 0.70;
    const int VehicleFrames = 2, FootFrames = 5; // consecutive checks (~5/s) before a change counts
    // Wanted level: the minimap stays visible on foot (dark red), so the minimap can't tell driving from walking.
    // Detected by colour (either is enough): the compass bar at the top turns red (3768 red pixels on a wanted
    // capture, 0 on every other), and the filled red star in the top-right star slot (100 vs 0-5).
    const int WantedStarPixels1080 = 20, WantedHoldMs = 3000;
    const double WantedBarBand = 0.35, WantedBarOutsideMax = 0.15;
    bool _wantedLogged;
    long _wantedUntil;      // TickCount64: treat as wanted until then (stars flash while evading)
    bool _enforceNext;      // after a wanted level: the next stable reading sets the scenario even if unchanged

    /// <summary>The rightmost wanted-star slot (target-relative px) for a frame of this size.</summary>
    public static System.Drawing.Rectangle StarArea(int w, int h)
    {
        double s = h / 1080.0;
        return new System.Drawing.Rectangle((int)(w - 72 * s), (int)(20 * s), Math.Max(4, (int)(52 * s)), Math.Max(4, (int)(46 * s)));
    }

    /// <summary>
    /// The compass bar at the top centre plus a few rows above and below it (target-relative px). While wanted the bar
    /// (rows 31-37 at 1080p) flashes red / blue; the rows around it stay uncoloured - daytime sky colours them all.
    /// </summary>
    public static System.Drawing.Rectangle BarArea(int w, int h)
    {
        double s = h / 1080.0;
        return new System.Drawing.Rectangle((int)(w / 2.0 - 280 * s), (int)(22 * s), Math.Max(4, (int)(560 * s)), Math.Max(8, (int)(25 * s)));
    }

    /// <summary>
    /// Fraction of red/blue pixels in the bar's rows and in the rows just above / below it.
    /// Measured: wanted 0.96 / 0.00 (red, and recoloured blue); normal captures 0 / 0; blue sky 1.00 / 1.00.
    /// </summary>
    static (double Band, double Outside) BarColour(Cv.Mat bgra, double s)
    {
        int rows = bgra.Height;
        int b0 = (int)Math.Round(9 * s), b1 = Math.Min(rows, (int)Math.Round(16 * s)); // rows 31..37 at 1080p
        int aEnd = (int)Math.Round(6 * s), c0 = (int)Math.Round(19 * s);                  // 22..27 and 41..46
        int band = 0, bandN = 0, outside = 0, outN = 0;
        for (int y = 0; y < rows; y++)
        {
            bool inBand = y >= b0 && y < b1, inOut = y < aEnd || y >= c0;
            if (!inBand && !inOut) continue;
            for (int x = 0; x < bgra.Width; x++)
            {
                var p = bgra.At<Cv.Vec4b>(y, x);
                bool c = (p.Item2 > 100 && p.Item2 - p.Item1 > 45 && p.Item2 - p.Item0 > 35) ||
                         (p.Item0 > 100 && p.Item0 - p.Item2 > 45 && p.Item0 - p.Item1 > 20);
                if (inBand) { bandN++; if (c) band++; } else { outN++; if (c) outside++; }
            }
        }
        return (bandN == 0 ? 0 : band / (double)bandN, outN == 0 ? 1 : outside / (double)outN);
    }

    static int RedPixels(Cv.Mat bgra) => PolicePixels(bgra, blueToo: false);

    /// <summary>Best match of the star's edge shape in the star slot (0..1), whatever its colour or fill.</summary>
    double StarShape(Cv.Mat bgra)
    {
        if (_starTpl == null || bgra.Width <= _starTpl.Width + 1 || bgra.Height <= _starTpl.Height + 1) return 0;
        Cv.Cv2.CvtColor(bgra, _starGray, Cv.ColorConversionCodes.BGRA2GRAY);
        _starGray.ConvertTo(_starGray, Cv.MatType.CV_32F);
        Cv.Cv2.Sobel(_starGray, _gx, Cv.MatType.CV_32F, 1, 0, 3);
        Cv.Cv2.Sobel(_starGray, _gy, Cv.MatType.CV_32F, 0, 1, 3);
        Cv.Cv2.Magnitude(_gx, _gy, _starEdge);
        Cv.Cv2.GaussianBlur(_starEdge, _starEdge, new Cv.Size(3, 3), 0);
        PromptDetector.MaskedMatchPublic(_starEdge, _starTpl, _starMask, _starRes);
        PromptDetector.SanitizePublic(_starRes);
        Cv.Cv2.MinMaxLoc(_starRes, out _, out double max);
        return max;
    }

    /// <summary>Saturated red pixels (and with <paramref name="blueToo"/> also blue: the compass bar flashes red / blue).</summary>
    static int PolicePixels(Cv.Mat bgra, bool blueToo)
    {
        int n = 0;
        for (int y = 0; y < bgra.Height; y++)
            for (int x = 0; x < bgra.Width; x++)
            {
                var p = bgra.At<Cv.Vec4b>(y, x); // B, G, R, A
                if (p.Item2 > 100 && p.Item2 - p.Item1 > 45 && p.Item2 - p.Item0 > 35) n++;           // red
                else if (blueToo && p.Item0 > 100 && p.Item0 - p.Item2 > 45 && p.Item0 - p.Item1 > 20) n++; // blue
            }
        return n;
    }

    readonly Cv.Mat _arrow, _money;     // 1080p templates (gray)
    readonly Cv.Mat _starSil;           // wanted-star silhouette (255 = star), 1080p, 5 px margin
    Cv.Mat _starTpl, _starMask, _starGray = new(), _starEdge = new(), _gx = new(), _gy = new(), _starRes = new();
    // Star SHAPE (edges), any fill: red / white / grey filled or a white outline. Measured on the real star shape drawn
    // on game backgrounds and plain sky: 0.54-0.98; normal captures (incl. the D-pad money icons there): <= 0.38.
    const double WantedStarShape = 0.5;
    Cv.Mat _arrowS, _arrowM, _moneyS, _moneyM, _res = new();
    int _scaledFor = -1;
    string _stable;                     // last stable state: "vehicle" / "foot" (null = unknown yet)
    string _pending; int _pendingCount;

    /// <summary>Last raw reading, for the status line.</summary>
    public string Seen { get; private set; } = "";

    public HudScenario()
    {
        _arrow = Load("Hud/arrow.png");
        _starSil = Load("Hud/star.png");
        _money = Load("Hud/money.png");
    }

    static Cv.Mat Load(string name)
    {
        using var s = typeof(HudScenario).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("missing " + name);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return Cv.Cv2.ImDecode(ms.ToArray(), Cv.ImreadModes.Grayscale);
    }

    void Scale(int h)
    {
        if (h == _scaledFor) return;
        _arrowS?.Dispose(); _arrowM?.Dispose(); _moneyS?.Dispose(); _moneyM?.Dispose();
        double s = h / 1080.0;
        _arrowS = Resize(_arrow, s);
        _arrowM = Discs(_arrowS.Width, _arrowS.Height, s, (13, 13, 10));
        _moneyS = Resize(_money, s);
        _moneyM = Discs(_moneyS.Width, _moneyS.Height, s, (14, 16, 12), (14, 55, 12));
        // star: edge template = the silhouette's ~2 px contour (blurred, float), mask = star plus a small margin
        _starTpl?.Dispose(); _starMask?.Dispose();
        using (var sil = new Cv.Mat())
        using (var contour = new Cv.Mat())
        using (var k3 = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Rect, new Cv.Size(3, 3)))
        {
            Cv.Cv2.Resize(_starSil, sil, new Cv.Size(Math.Max(8, (int)Math.Round(_starSil.Width * s)), Math.Max(8, (int)Math.Round(_starSil.Height * s))), 0, 0, Cv.InterpolationFlags.Nearest);
            Cv.Cv2.MorphologyEx(sil, contour, Cv.MorphTypes.Gradient, k3);
            _starTpl = new Cv.Mat();
            contour.ConvertTo(_starTpl, Cv.MatType.CV_32F);
            Cv.Cv2.GaussianBlur(_starTpl, _starTpl, new Cv.Size(3, 3), 0);
            int d = Math.Max(3, (int)Math.Round(7 * s)) | 1;
            using var kd = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Rect, new Cv.Size(d, d));
            _starMask = new Cv.Mat();
            Cv.Cv2.Dilate(sil, _starMask, kd);
        }
        _scaledFor = h;
    }

    static Cv.Mat Resize(Cv.Mat m, double s)
    {
        var r = new Cv.Mat();
        Cv.Cv2.Resize(m, r, new Cv.Size(Math.Max(4, (int)Math.Round(m.Width * s)), Math.Max(4, (int)Math.Round(m.Height * s))), 0, 0,
            s < 1 ? Cv.InterpolationFlags.Area : Cv.InterpolationFlags.Linear);
        return r;
    }

    static Cv.Mat Discs(int w, int h, double s, params (int X, int Y, int R)[] discs)
    {
        var m = new Cv.Mat(h, w, Cv.MatType.CV_8UC1, Cv.Scalar.All(0));
        foreach (var d in discs) Cv.Cv2.Circle(m, new Cv.Point(d.X * s, d.Y * s), Math.Max(2, (int)Math.Round(d.R * s)), Cv.Scalar.All(255), -1);
        return m;
    }

    /// <summary>Best masked score of <paramref name="tpl"/> with its top-left near (x, y) in <paramref name="gray"/>.</summary>
    double Score(Cv.Mat gray, Cv.Mat tpl, Cv.Mat mask, double x, double y, double slack)
    {
        int x0 = Math.Max(0, (int)(x - slack)), y0 = Math.Max(0, (int)(y - slack));
        int x1 = Math.Min(gray.Width, (int)(x + tpl.Width + slack)), y1 = Math.Min(gray.Height, (int)(y + tpl.Height + slack));
        if (x1 - x0 < tpl.Width + 1 || y1 - y0 < tpl.Height + 1) return 0;
        using var roi = new Cv.Mat(gray, new Cv.Rect(x0, y0, x1 - x0, y1 - y0));
        PromptDetector.MaskedMatchPublic(roi, tpl, mask, _res);
        PromptDetector.SanitizePublic(_res);
        Cv.Cv2.MinMaxLoc(_res, out _, out double max);
        return max;
    }

    /// <summary>One check on a full game frame (gray, target resolution). Switches the engine's scenario on a stable change.</summary>
    public void Update(Cv.Mat gray, Cv.Mat barBgra, Cv.Mat starBgra, Engine engine)
    {
        if (gray == null || gray.Empty() || gray.Height < 200) return;
        Scale(gray.Height);
        double s = gray.Height / 1080.0, slack = 22 * s;

        long now = Environment.TickCount64;
        var bar = barBgra != null && !barBgra.Empty() ? BarColour(barBgra, s) : (0.0, 1.0);
        bool haveStar = starBgra != null && !starBgra.Empty();
        int star = haveStar ? RedPixels(starBgra) : 0;
        double shape = haveStar ? StarShape(starBgra) : 0;
        bool barWanted = bar.Item1 >= WantedBarBand && bar.Item2 <= WantedBarOutsideMax;
        if (barWanted || star >= WantedStarPixels1080 * s * s || shape >= WantedStarShape)
        {
            if (!_wantedLogged) { _wantedLogged = true; PromptLog.Write($"HUD: wanted level seen (compass bar {bar.Item1:P0} red/blue, around it {bar.Item2:P0}; red star {star} px; star shape {shape:F2}) - auto-switch paused, F in Vehicles = On Foot"); }
            _wantedUntil = now + WantedHoldMs;
        }
        else if (_wantedLogged && now >= _wantedUntil) { _wantedLogged = false; PromptLog.Write("HUD: wanted level over - auto-switch resumes"); }
        if (now < _wantedUntil)
        {
            // Wanted: the minimap shows on foot too, so the rule is paused (the scenario stays; F1-F4 still work).
            // F can't be used as an enter/exit signal here: it also breaks into safes during robberies.
            _pending = null; _pendingCount = 0; _enforceNext = true;
            engine.WantedExitOnF = true; // F in Vehicles = exit vehicle -> On Foot
            Seen = "wanted level → auto-switch paused; F in Vehicles = get out (F1-F4 still work)";
            return;
        }
        engine.WantedExitOnF = false;
        // minimap arrow: centre (179, 64 px above the bottom) in 1080p; money icons: centre 47 px from the right, y 42 / 81
        double arrow = Score(gray, _arrowS, _arrowM, 179 * s - _arrowS.Width / 2.0, gray.Height - 64 * s - _arrowS.Height / 2.0, slack);
        double money = Score(gray, _moneyS, _moneyM, gray.Width - (47 + 14) * s, 26 * s, slack);

        string state = arrow >= ArrowOn ? (money >= MoneyOn ? "dpad" : "vehicle") : arrow < ArrowOff ? "foot" : null;
        Seen = state switch
        {
            "vehicle" => "minimap → in a vehicle",
            "dpad" => "minimap + money → D-pad info (no change)",
            "foot" => "no minimap → on foot",
            _ => "unsure"
        };
        if (state is null or "dpad") { _pending = null; _pendingCount = 0; return; }
        if (state == _stable && !_enforceNext) { _pending = null; _pendingCount = 0; return; }
        if (state != _pending) { _pending = state; _pendingCount = 0; }
        if (++_pendingCount < (state == "vehicle" ? VehicleFrames : FootFrames)) return;

        bool first = _stable == null;
        _stable = state; _pending = null; _pendingCount = 0;
        bool enforce = _enforceNext; _enforceNext = false;
        if (first && state == "foot" && !enforce) return; // starting up on foot: nothing to undo
        string cur = engine.CurrentScenario ?? "";
        if (state == "vehicle" && (cur.Equals(OnFoot, StringComparison.OrdinalIgnoreCase) || cur.Equals("Melee", StringComparison.OrdinalIgnoreCase)))
            engine.SetScenario(Vehicles);
        else if (state == "foot" && cur.Equals(Vehicles, StringComparison.OrdinalIgnoreCase))
            engine.SetScenario(OnFoot);
    }

    /// <summary>Forget the stable state (pad unlocked / feature turned off).</summary>
    public void Reset() { _stable = null; _pending = null; _pendingCount = 0; Seen = ""; _wantedUntil = 0; _enforceNext = false; _wantedLogged = false; }

    public void Dispose()
    {
        _starSil.Dispose(); _starTpl?.Dispose(); _starMask?.Dispose(); _starGray.Dispose(); _starEdge.Dispose(); _gx.Dispose(); _gy.Dispose(); _starRes.Dispose();
        _arrow.Dispose(); _money.Dispose(); _res.Dispose();
        _arrowS?.Dispose(); _arrowM?.Dispose(); _moneyS?.Dispose(); _moneyM?.Dispose();
    }
}
