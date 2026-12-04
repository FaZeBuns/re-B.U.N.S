using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Themes.Fluent;
using Path = System.IO.Path;

namespace ReBuns;

public static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

        if (args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
            return RunSelfTest();

        // --scan-prompts <image...>: which button prompts the overlay detector finds in saved screenshots
        int si = Array.FindIndex(args, a => a.Equals("--scan-prompts", StringComparison.OrdinalIgnoreCase));
        if (si >= 0)
        {
            MacAppSettings.ReadOnly = true;
            string dir = Path.Combine(Path.GetTempPath(), "rebuns-scan-icons-" + Environment.ProcessId);
            PromptIconStore.DirOverride = dir;
            try
            {
                var store = new PromptIconStore();
                MacAppSettings.Instance.BundledIconsVersion = 0;
                store.InstallBundled();
                using var eng = new MacEngine();
                // --ps: match the PlayStation icon set (default Xbox, like the app)
                if (args.Any(a => a.Equals("--ps", StringComparison.OrdinalIgnoreCase)))
                    eng.SetProfile(new Profile { ControllerType = ControllerType.PlayStation });
                using var pd = new PromptDetector(eng, store, _ => { });
                foreach (var f in args.Skip(si + 1).Where(a => !a.StartsWith("--")))
                {
                    using var g = OpenCvSharp.Cv2.ImRead(f, OpenCvSharp.ImreadModes.Grayscale);
                    var found = pd.ScanFrameForTest(g);
                    Console.WriteLine($"{Path.GetFileName(f)}\t{string.Join(",", found.OrderBy(t => t.ToString()))}");
                }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            return 0;
        }

        // --classify <image...>: vehicle probability for saved screenshots (checks the detector without playing)
        int ci = Array.FindIndex(args, a => a.Equals("--classify", StringComparison.OrdinalIgnoreCase));
        if (ci >= 0)
        {
            using var m = VehicleModel.TryCreate(out var err);
            if (m == null) { Console.WriteLine("model failed: " + err); return 1; }
            foreach (var f in args.Skip(ci + 1))
            {
                using var src = SkiaSharp.SKBitmap.Decode(f);
                if (src == null) { Console.WriteLine($"{f}\tunreadable"); continue; }
                using var small = src.Resize(new SkiaSharp.SKImageInfo(VehicleModel.InW, VehicleModel.InH, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul), SkiaSharp.SKFilterQuality.High);
                var (pv, pm) = m.Classify(small.Bytes);
                Console.WriteLine($"{f}\t{pv:0.000}\tmenu {pm:0.000}");
            }
            return 0;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<MacApp>()
            .UsePlatformDetect()
            .LogToTrace();

    static int RunSelfTest()
    {
        Console.WriteLine("=== re-B.U.N.S macOS Native Self-Test ===");
        MacAppSettings.ReadOnly = true; // never touch the real settings file from a test run
        Console.WriteLine($"OS: {RuntimeInformationText()}");

        // 1. Test all 4 GTA 6 presets & 18 Tap/Hold callout specs
        var profiles = Profile.LoadAll();
        Console.WriteLine($"Loaded {profiles.Count} presets: {string.Join(", ", profiles.Select(p => p.Name))}");
        if (profiles.Count < 4) throw new Exception("Expected all 4 GTA 6 presets.");
        foreach (var info in Profile.GtaLayouts)
        {
            if (info.Callouts.Length != 18)
                throw new Exception($"Preset {info.SchemeName} expected 18 callouts, got {info.Callouts.Length}");
        }

        // 2. Test macOS CoreGraphics native library symbols if on macOS
        if (OperatingSystem.IsMacOS())
        {
            bool trusted = MacEngine.IsAccessibilityTrusted();
            Console.WriteLine($"macOS CoreGraphics AXIsProcessTrusted() call succeeded (trusted={trusted})");
        }

        // 3. Test MacEngine 1000 Hz Virtual Xbox 360 Controller mapping + simulated WASD + Mouse Look + RT shoot
        using var engine = new MacEngine();
        var rebuns = Profile.CreateGta6Preset(GtaLayoutId.ReBuns);
        engine.SetProfile(rebuns);
        engine.Start(startTickThread: false);

        // Simulate W (Move Forward), Mouse1 (RT Shoot), and Mouse Look (+30, -15)
        engine.SimulateInputForTest(InputNames.ToCode("W"), true, mouseDx: 30, mouseDy: -15);
        engine.SimulateInputForTest(InputNames.ToCode("Mouse1"), true);
        engine.StepTick(4.0);

        var snap = engine.Snapshot;
        string json = snap.ToW3CGamepadJson();
        Console.WriteLine($"Simulated Tick Output -> LY={snap.LY}, RT={snap.RT}, RX={snap.RX}, RY={snap.RY}");
        Console.WriteLine($"W3C Gamepad JSON: {json}");
        if (snap.LY <= 0 || snap.RT == 0 || snap.RX == 0)
            throw new Exception("Virtual pad simulation did not produce expected stick/trigger deflection.");

        // 4. Verify Browser Virtual Gamepad Extension files
        MacEngine.EnsureBrowserExtensionInstalled();
        if (!File.Exists(Path.Combine(MacEngine.BrowserExtensionDir, "manifest.json")))
            throw new Exception("Browser virtual gamepad extension manifest was not created.");

        // 5. Test Local HTTP Virtual Gamepad Bridge & HTML Emulator
        using var client = new HttpClient();
        string padResp = client.GetStringAsync("http://127.0.0.1:27654/pad").GetAwaiter().GetResult();
        if (!padResp.Contains("\"axes\"") || !padResp.Contains("\"buttons\""))
            throw new Exception("Local Gamepad HTTP Bridge returned invalid JSON: " + padResp);
        Console.WriteLine("Local Gamepad HTTP Bridge /pad returned valid W3C Gamepad JSON ✓");

        string emuHtml = client.GetStringAsync("http://127.0.0.1:27654/").GetAwaiter().GetResult();
        if (!emuHtml.Contains("Virtual Xbox 360 Controller Emulator"))
            throw new Exception("Local HTTP server did not return valid Gamepad Emulator HTML.");
        Console.WriteLine("Local Gamepad HTML Emulator served successfully at http://127.0.0.1:27654/ ✓");

        // 6. Weapon wheel slot key: wheel button held, look stick points at the slot once the wheel is open
        engine.SimulateInputForTest(InputNames.ToCode("W"), false);
        engine.SimulateInputForTest(InputNames.ToCode("Mouse1"), false);
        Thread.Sleep(60); // the mouse stop cutoff runs on real time: let the earlier mouse look settle
        for (int i = 0; i < 30; i++) engine.StepTick(4.0);
        engine.SimulateWheelKeyForTest(2); // slot 3 = right
        engine.StepTick(4.0);
        var w0 = engine.Snapshot;
        var wheelBtn = rebuns.LayoutId == GtaLayoutId.LeftHanded ? PadTarget.RB : PadTarget.LB;
        if (!w0.Has(wheelBtn)) throw new Exception("Weapon wheel: wheel button not held right after the slot key.");
        short early = rebuns.Mouse.Stick == MouseStick.Left ? w0.LX : w0.RX;
        if (Math.Abs((int)early) > 2000) throw new Exception("Weapon wheel: stick moved before the wheel opened (camera turn).");
        engine.SimulateWheelElapsedForTest(MacAppSettings.Instance.WeaponWheelHoldMs - 100);
        engine.StepTick(4.0);
        var w1 = engine.Snapshot;
        short late = rebuns.Mouse.Stick == MouseStick.Left ? w1.LX : w1.RX;
        if (late < 30000) throw new Exception($"Weapon wheel: stick not pointing right at slot 3 (got {late}).");
        Console.WriteLine($"Weapon wheel slot 3 -> {wheelBtn} held, stick {early} early / {late} once open ✓");

        // 6b. Stick hold: the stick stays where the mouse put it (hotwiring: hold + move down)
        Thread.Sleep(Math.Max(0, MacAppSettings.Instance.WeaponWheelHoldMs + 200)); // let the wheel pick finish
        engine.StepTick(4.0);
        engine.SimulateStickHoldForTest(true);
        engine.SimulateInputForTest(0, false, mouseDx: 0, mouseDy: 400); // mouse down a lot
        engine.StepTick(4.0);
        for (int i = 0; i < 20; i++) engine.StepTick(4.0);           // mouse still: the stick must stay down
        var sh = engine.Snapshot;
        short shY = rebuns.Mouse.Stick == MouseStick.Left ? sh.LY : sh.RY;
        if (shY > -30000) throw new Exception($"Stick hold: stick did not stay fully down (got {shY}).");
        engine.SimulateStickHoldForTest(false);
        for (int i = 0; i < 40; i++) engine.StepTick(4.0);
        var sr = engine.Snapshot;
        short srY = rebuns.Mouse.Stick == MouseStick.Left ? sr.LY : sr.RY;
        if (Math.Abs((int)srY) > 2000) throw new Exception($"Stick hold: stick did not return to centre after release (got {srY}).");
        Console.WriteLine($"Stick hold: stays at {shY} while held, back to {srY} on release ✓");

        // 6c. Flick carry: a flick far beyond full stick keeps turning at full stick after the mouse stops
        rebuns.Mouse.FlickCarryMs = 250;
        engine.SimulateInputForTest(0, false, mouseDx: 4000, mouseDy: 0);
        engine.StepTick(4.0);
        int fullTicks = 0;
        for (int i = 0; i < 60; i++)
        {
            engine.StepTick(4.0);
            var fs = engine.Snapshot;
            short fx = rebuns.Mouse.Stick == MouseStick.Left ? fs.LX : fs.RX;
            if (fx > 30000) fullTicks++;
        }
        if (fullTicks < 5) throw new Exception($"Flick carry: no carried turn after a big flick ({fullTicks} full-stick ticks).");
        for (int i = 0; i < 200; i++) engine.StepTick(4.0);
        Console.WriteLine($"Flick carry: {fullTicks} extra full-stick ticks after the flick ✓");

        // 6d. Mouse filter: a tiny nudge holds the stick about one 60 fps frame; a real movement stops within one smoothing window
        for (int i = 0; i < 400; i++) engine.StepTick(1.0);
        short Look(PadSnapshot sn) => rebuns.Mouse.Stick == MouseStick.Left ? sn.LX : sn.RX;
        engine.SimulateInputForTest(0, false, mouseDx: 1, mouseDy: 0);
        int nudgeMs = 0;
        for (int i = 0; i < 100; i++) { engine.StepTick(1.0); if (Look(engine.Snapshot) != 0) nudgeMs++; }
        if (nudgeMs < 16 || nudgeMs > 20) throw new Exception($"Mouse filter: a 1-count nudge held the stick {nudgeMs} ms (expected ~17).");
        for (int i = 0; i < 300; i++) { engine.SimulateInputForTest(0, false, mouseDx: 2, mouseDy: 0); engine.StepTick(1.0); }
        int stopMs = 0;
        while (stopMs < 200 && Look(engine.Snapshot) != 0) { engine.StepTick(1.0); stopMs++; }
        double win = Math.Max(rebuns.Mouse.SmoothingMs, 17); // the window is at least one 60 fps frame
        if (stopMs > win + 3) throw new Exception($"Mouse filter: the stick kept turning {stopMs} ms after the mouse stopped (window {win} ms).");
        Console.WriteLine($"Mouse filter: 1-count nudge holds {nudgeMs} ms, stops {stopMs} ms after the mouse ✓");

        // 7. Scenario switching API
        engine.SetScenario(MacEngine.ScenarioVehicles);
        if (engine.CurrentScenario != MacEngine.ScenarioVehicles) throw new Exception("SetScenario did not switch.");
        engine.SetScenario(MacEngine.ScenarioOnFoot);
        Console.WriteLine("Scenario switching ✓");

        // 8. Vehicle detector model loads in ONNX Runtime and gives a probability
        double pv = MacVehicleDetector.SelfTestClassify();
        if (double.IsNaN(pv) || pv < 0 || pv > 1) throw new Exception($"Vehicle model returned {pv}.");
        Console.WriteLine($"Vehicle detector model (ONNX Runtime) loaded, blank frame -> vehicle {pv:P0} ✓");

        // 8b. Menus switch to On Foot and the previous scenario comes back when they close
        {
            var ms = new MenuSwitch(); string scen = MacEngine.ScenarioVehicles;
            void Feed(double p, int n) { for (int i = 0; i < n; i++) ms.Step(p, scen, s => scen = s, null); }
            Feed(0.9, 2); if (scen != MacEngine.ScenarioVehicles) throw new Exception("Menu switch: switched on 2 frames.");
            Feed(0.9, 1); if (scen != MacEngine.ScenarioOnFoot) throw new Exception("Menu switch: did not switch to On Foot in a menu.");
            Feed(0.1, 3); if (scen != MacEngine.ScenarioVehicles) throw new Exception("Menu switch: did not restore Vehicles after the menu.");
            Feed(0.95, 3); scen = "Melee"; Feed(0.0, 3);
            if (scen != "Melee") throw new Exception("Menu switch: overrode a scenario picked during the menu.");
            var (v2, m2) = MenuSwitch.FromLogits(new float[] { 0, 0 });
            var (v4, m4) = MenuSwitch.FromLogits(new float[] { 0, 0, 5, 0 });
            if (m2 != 0 || Math.Abs(v2 - 0.5) > 1e-9 || m4 < 0.9 || Math.Abs(v4 - 0.5) > 1e-9) throw new Exception("Menu switch: logits mapping wrong.");
            Console.WriteLine("Menu switch: menu -> On Foot -> back to Vehicles ✓");
        }

        // 9. Screen capture APIs callable (CI runners have no Screen Recording permission, so a capture may fail)
        if (OperatingSystem.IsMacOS())
        {
            bool perm = MacScreen.HasPermission();
            var names = MacScreen.DisplayNames();
            bool cap = perm && MacScreen.Capture(0, (new byte[VehicleModel.InW * VehicleModel.InH * 4], VehicleModel.InW, VehicleModel.InH));
            Console.WriteLine($"Screen capture: permission={perm}, displays={names.Count} [{string.Join("; ", names)}], capture={cap} ✓");
        }

        // 10. Button prompt overlay: OpenCV loads, built-in icons install, and icons pasted into a 4K frame are found
        string iconDir = Path.Combine(Path.GetTempPath(), "rebuns-selftest-icons-" + Environment.ProcessId);
        PromptIconStore.DirOverride = iconDir;
        try
        {
            var store = new PromptIconStore();
            MacAppSettings.Instance.BundledIconsVersion = 0; // install into the temp folder regardless (settings are read-only here)
            store.InstallBundled();
            if (store.Count < 10) throw new Exception($"Expected the built-in prompt icons, got {store.Count}.");
            using var frame = new OpenCvSharp.Mat(2160, 3840, OpenCvSharp.MatType.CV_8UC1, OpenCvSharp.Scalar.All(40));
            var placed = new[] { (PadTarget.A, 900, 700), (PadTarget.Y, 2500, 1400), (PadTarget.LB, 1800, 300) };
            foreach (var (t, x, y) in placed)
            {
                using var icon = OpenCvSharp.Cv2.ImRead(Path.Combine(iconDir, $"gta6menu_{t}.png"), OpenCvSharp.ImreadModes.Unchanged);
                if (icon.Empty()) throw new Exception($"Built-in icon {t} missing.");
                for (int iy = 0; iy < icon.Height; iy++)
                    for (int ix = 0; ix < icon.Width; ix++)
                    {
                        var px = icon.At<OpenCvSharp.Vec4b>(iy, ix);
                        double a = px.Item3 / 255.0, g = 0.114 * px.Item0 + 0.587 * px.Item1 + 0.299 * px.Item2;
                        frame.Set(y + iy, x + ix, (byte)Math.Round(g * a + 40 * (1 - a)));
                    }
            }
            using var pd = new PromptDetector(engine, store, _ => { });
            var found = pd.ScanFrameForTest(frame);
            Console.WriteLine($"Prompt overlay (OpenCV {OpenCvSharp.Cv2.GetVersionString()}): {store.Count} icons, found [{string.Join(", ", found)}] in a synthetic 4K frame");
            foreach (var (t, _, _) in placed)
                if (!found.Contains(t)) throw new Exception($"Prompt overlay did not find the {t} icon.");
            if (found.Length > placed.Length) throw new Exception("Prompt overlay found icons that are not there.");
            Console.WriteLine("Prompt overlay detection ✓");

        }
        finally
        {
            PromptIconStore.DirOverride = null;
            try { Directory.Delete(iconDir, true); } catch { }
        }

        engine.Stop();
        Console.WriteLine("=== ALL re-B.U.N.S macOS SELF-TESTS PASSED ✓ ===");
        return 0;
    }

    static string RuntimeInformationText() =>
        $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})";
}

public class MacAppSettings
{
    public string GitHubRepo { get; set; } = "FaZeBuns/re-B.U.N.S";
    public bool AutoCheckUpdates { get; set; } = true;
    public bool PlayIntroMusic { get; set; } = true;
    public bool ShowHudNotifications { get; set; } = true;
    public bool HasCompletedInitialSetup { get; set; }
    public string LastSelectedProfile { get; set; } = "";

    // Quick scenario switcher (F-keys may need fn on a Mac keyboard)
    public string HotkeyOnFoot { get; set; } = "F1";
    public string HotkeyVehicles { get; set; } = "F2";
    public string HotkeyMelee { get; set; } = "F3";
    public string HotkeyAiming { get; set; } = "F4";
    public bool AutoSwitchAimOnRightClick { get; set; } = false;
    public string HotkeyStickHold { get; set; } = "Mouse4";  // hold: the mouse places the stick and it stays (hotwiring / key cloner)

    // Weapon wheel slot keys
    public bool WeaponWheelKeys { get; set; } = false;
    public int WeaponWheelHoldMs { get; set; } = 700;       // how long the wheel button is held (opens the Loadout)
    public string[] WeaponWheelSlotKeys { get; set; } = DefaultWheelKeys(); // keys for Loadout slots 1-8 (1 = top, clockwise)
    public static string[] DefaultWheelKeys() => new[] { "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8" };

    // Experimental picture-based On Foot / Vehicles detector
    public bool AutoScenarioFromPicture { get; set; } = false;
    public bool RecordScenarioSamples { get; set; } = false;
    public int DetectorDisplay { get; set; } = 0;           // index into the active display list (0 = main display)

    // Experimental button prompt overlay (ported from Windows)
    public bool OverlayEnabled { get; set; } = false;
    public double OverlayMatchScore { get; set; } = 0.70;   // masked full-res score needed to show a label
    public int BundledIconsVersion { get; set; }             // last built-in prompt-icon set installed

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "re-B.U.N.S", "settings.json");

    public static MacAppSettings Instance { get; } = Load();

    static MacAppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<MacAppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    /// <summary>Self-test: never write settings (on a Windows dev PC this path is the Windows app's settings file).</summary>
    public static bool ReadOnly;

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public class MacApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MacMainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public class MacMainWindow : Window
{
    readonly MacEngine _engine = new();
    readonly MacVehicleDetector _detector;
    readonly PromptIconStore _icons;
    readonly PromptDetector _prompt;
    readonly MacPromptOverlayWindow _ovWin;
    readonly string _overlayError;
    readonly List<Profile> _profiles;
    Profile _cur;
    PadTarget _sel = PadTarget.DUp;
    SchematicHoldView _holdView = SchematicHoldView.TapAndHold;
    ControllerType _controllerType = ControllerType.Xbox;

    Button _xboxToggleBtn;
    Button _psToggleBtn;

    readonly TextBlock _schemeNameText = new() { FontSize = 17, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse("#1A0C24")), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _schemeIdxText = new() { FontSize = 15, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse("#1A0C24")), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock _statusText = new() { Text = "STOPPED", FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Brushes.White };
    readonly Border _statusPill = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 6), Background = new SolidColorBrush(Color.Parse("#3B1D47")), Margin = new Thickness(0, 0, 10, 0) };
    readonly Button _startBtn = new() { Content = "▶  START VIRTUAL PAD", FontWeight = FontWeight.ExtraBold, Padding = new Thickness(16, 7), Background = new SolidColorBrush(Color.Parse("#1E8A5A")), Foreground = Brushes.White };
    readonly TextBlock _selName = new() { Text = "Click any action or button →", FontSize = 15, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White };
    readonly TextBlock _selSub = new() { Text = "Click any callout row to customize its macOS key or Tap/Hold/Double-Tap mode.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) };
    readonly StackPanel _selKeys = new() { Spacing = 4 };
    readonly Button _addKeyBtn = new() { Content = "＋ BIND KEY / MOUSE", FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock _liveText = new() { FontSize = 12, Foreground = Brushes.White };
    readonly Border _launchOverlay;
    readonly TextBlock _splashStatus;
    readonly Border _splashBar;

    record CalloutUI(int Slot, bool IsLeft, Border Row, TextBlock ActionTxt, TextBlock KeyTxt, TextBlock GlyphTxt);
    readonly List<CalloutUI> _callouts = new();

    public MacMainWindow()
    {
        Title = "re-B.U.N.S (macOS) — GTA 6 Control Scheme & Keyboard/Mouse Remapper";
        Width = 1420;
        Height = 860;
        MinWidth = 1100;
        MinHeight = 700;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#72386C"), 0.0),
                new GradientStop(Color.Parse("#532856"), 0.52),
                new GradientStop(Color.Parse("#291435"), 1.0)
            }
        };

        var logoBmp = LoadLogoBitmap();
        if (logoBmp != null) Icon = new WindowIcon(logoBmp);

        _profiles = Profile.LoadAll();
        int idx = _profiles.FindIndex(p => p.Name == MacAppSettings.Instance.LastSelectedProfile);
        if (idx < 0) idx = _profiles.FindIndex(p => p.LayoutId == GtaLayoutId.ReBuns);
        _cur = _profiles[Math.Max(0, idx)];
        _controllerType = _cur.ControllerType;
        _engine.SetProfile(_cur);

        var rootGrid = new Grid();

        // Main UI
        var mainDock = new DockPanel();

        // Header
        var hdr = new DockPanel { Margin = new Thickness(28, 16, 28, 8) };
        DockPanel.SetDock(hdr, Dock.Top);

        var rightHdr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(rightHdr, Dock.Right);

        // Controller Layout Toggle (Xbox / PlayStation)
        _xboxToggleBtn = MakeGtaButton("🎮 Xbox", _controllerType == ControllerType.Xbox);
        _psToggleBtn = MakeGtaButton("🎮 PlayStation", _controllerType == ControllerType.PlayStation);
        _xboxToggleBtn.Click += (_, _) => SetMacControllerType(ControllerType.Xbox);
        _psToggleBtn.Click += (_, _) => SetMacControllerType(ControllerType.PlayStation);
        var padToggleGroup = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        padToggleGroup.Children.Add(_xboxToggleBtn);
        padToggleGroup.Children.Add(_psToggleBtn);
        rightHdr.Children.Add(padToggleGroup);

        var cloudBtn = MakeGtaButton("🌐 Launch Cloud", false);
        cloudBtn.Click += (_, _) => MacEngine.LaunchCloudGamingBrowser();
        rightHdr.Children.Add(cloudBtn);

        var emuBtn = MakeGtaButton("🎮 Open Controller Emulator", false);
        emuBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("http://127.0.0.1:27654/") { UseShellExecute = true }); } catch { }
        };
        rightHdr.Children.Add(emuBtn);

        var expBtn = MakeGtaButton("🧪 Experimental", false);
        expBtn.Click += (_, _) => ShowExperimentalWindow();
        rightHdr.Children.Add(expBtn);

        var accessBtn = MakeGtaButton(MacEngine.IsAccessibilityTrusted() ? "✓ macOS Ready" : "⚠ Grant Accessibility", false);
        accessBtn.Click += (_, _) => ShowMacSetupDialog();
        rightHdr.Children.Add(accessBtn);

        _statusPill.Child = _statusText;
        rightHdr.Children.Add(_statusPill);

        _startBtn.Click += StartBtn_Click;
        rightHdr.Children.Add(_startBtn);
        hdr.Children.Add(rightHdr);

        var leftHdr = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        if (logoBmp != null)
            leftHdr.Children.Add(new Image { Source = logoBmp, Width = 58, Height = 42 });
        leftHdr.Children.Add(new TextBlock { Text = "SETTINGS", FontSize = 26, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        leftHdr.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#3D1F4C")),
            BorderBrush = new SolidColorBrush(Color.Parse("#754A84")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = $"v{Assembly.GetExecutingAssembly().GetName().Version} · macOS", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")) }
        });
        leftHdr.Children.Add(new TextBlock { Text = "re-B.U.N.S · GTA 6 KEYBOARD & MOUSE", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")), VerticalAlignment = VerticalAlignment.Center });
        hdr.Children.Add(leftHdr);
        mainDock.Children.Add(hdr);

        // Footer
        var footer = new DockPanel { Margin = new Thickness(28, 8, 28, 14) };
        DockPanel.SetDock(footer, Dock.Bottom);
        var rightFoot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        DockPanel.SetDock(rightFoot, Dock.Right);
        var cycleHoldBtn = MakeGtaButton("⟳ CYCLE TAP / HOLD VIEW", false);
        cycleHoldBtn.Click += (_, _) => { _holdView = (SchematicHoldView)(((int)_holdView + 1) % 3); RefreshSchematic(); };
        var resetBtn = MakeGtaButton("ⓧ RESTORE DEFAULT", false);
        resetBtn.Click += (_, _) => ResetCurrentScheme();
        rightFoot.Children.Add(cycleHoldBtn);
        rightFoot.Children.Add(resetBtn);
        footer.Children.Add(rightFoot);
        footer.Children.Add(new TextBlock
        {
            Text = "[⌘ COMMAND KEY] = Pause / Play Virtual Pad   ·   [CONTROL + OPTION + DELETE] = Stop Virtual Pad",
            Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        mainDock.Children.Add(footer);

        // Center Content Grid (Left Control Scheme Selector + Right GTA 6 Controller Schematic)
        var contentGrid = new Grid
        {
            Margin = new Thickness(28, 8, 28, 8),
            ColumnDefinitions = new ColumnDefinitions("320,2,*")
        };

        // Left Column
        var leftCol = new DockPanel { Margin = new Thickness(0, 0, 20, 0) };
        var leftTop = new StackPanel { Spacing = 8 };
        DockPanel.SetDock(leftTop, Dock.Top);
        leftTop.Children.Add(new TextBlock { Text = "CONTROL SCHEME", FontSize = 18, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White });

        // White gradient selector box ("★ re-B.U.N.S   1 / 4   < >")
        var whiteBox = new Border
        {
            Height = 46,
            CornerRadius = new CornerRadius(3),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Colors.White, 0.0),
                    new GradientStop(Color.Parse("#F3EDF6"), 0.58),
                    new GradientStop(Color.Parse("#9B7CA6"), 1.0)
                }
            },
            Padding = new Thickness(14, 0, 10, 0)
        };
        var wbDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var wbRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(wbRight, Dock.Right);
        wbRight.Children.Add(_schemeIdxText);
        var prevBtn = MakeGtaButton("❮", false); prevBtn.Padding = new Thickness(8, 3); prevBtn.Click += (_, _) => CycleScheme(-1);
        var nextBtn = MakeGtaButton("❯", false); nextBtn.Padding = new Thickness(8, 3); nextBtn.Click += (_, _) => CycleScheme(+1);
        wbRight.Children.Add(prevBtn);
        wbRight.Children.Add(nextBtn);
        wbDock.Children.Add(wbRight);
        wbDock.Children.Add(_schemeNameText);
        whiteBox.Child = wbDock;
        leftTop.Children.Add(whiteBox);

        // Mouse sensitivity sliders card
        var mouseCard = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#261230")),
            BorderBrush = new SolidColorBrush(Color.Parse("#724880")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var mouseStack = new StackPanel { Spacing = 4 };
        mouseStack.Children.Add(new TextBlock { Text = "MOUSE → ANALOG LOOK STICK", FontSize = 11, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse("#F687B3")) });
        var sensLbl = new TextBlock { Text = $"Sensitivity: {_cur.Mouse.SensitivityX:0.#}   ·   Anti-Deadzone: {_cur.Mouse.AntiDeadzone:0.#}%", FontSize = 12, Foreground = Brushes.White };
        var sensSlider = new Slider { Minimum = 1, Maximum = 60, Value = _cur.Mouse.SensitivityX };
        sensSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty)
            {
                _cur.Mouse.SensitivityX = _cur.Mouse.SensitivityY = Math.Round(sensSlider.Value, 1);
                sensLbl.Text = $"Sensitivity: {_cur.Mouse.SensitivityX:0.#}   ·   Anti-Deadzone: {_cur.Mouse.AntiDeadzone:0.#}%";
                _cur.Save();
            }
        };
        mouseStack.Children.Add(sensLbl);
        mouseStack.Children.Add(sensSlider);
        mouseStack.Children.Add(_liveText);
        mouseCard.Child = mouseStack;
        leftTop.Children.Add(mouseCard);
        leftCol.Children.Add(leftTop);

        // Bottom-left selected action inspector
        var inspCard = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#261230")),
            BorderBrush = new SolidColorBrush(Color.Parse("#724880")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 10, 0, 0)
        };
        DockPanel.SetDock(inspCard, Dock.Bottom);
        var inspStack = new StackPanel { Spacing = 4 };
        inspStack.Children.Add(new TextBlock { Text = "SELECTED CONTROLLER ACTION", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#F687B3")) });
        inspStack.Children.Add(_selName);
        inspStack.Children.Add(_selSub);
        inspStack.Children.Add(new ScrollViewer { MaxHeight = 140, Content = _selKeys });
        _addKeyBtn.Click += (_, _) =>
        {
            _addKeyBtn.Content = "PRESS ANY KEY OR MOUSE…";
            var target = _sel;
            _engine.Capture = name => Dispatcher.UIThread.Post(() =>
            {
                _cur.Bindings.Add(new Binding { Input = name, Target = target });
                _cur.Save();
                _engine.SetProfile(_cur);
                _addKeyBtn.Content = "＋ BIND KEY / MOUSE";
                RefreshSchematic();
            });
        };
        inspStack.Children.Add(_addKeyBtn);
        inspCard.Child = inspStack;
        leftCol.Children.Add(inspCard);

        Grid.SetColumn(leftCol, 0);
        contentGrid.Children.Add(leftCol);

        var div = new Border { Background = new SolidColorBrush(Color.Parse("#623870")), Width = 1.5 };
        Grid.SetColumn(div, 1);
        contentGrid.Children.Add(div);

        // Right Area: 18 Callout Rows + Center White Xbox Controller
        var rightGrid = new Grid
        {
            Margin = new Thickness(16, 0, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("1.25*,220,1.25*"),
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        var onFootHdr = new TextBlock
        {
            Text = "ON FOOT",
            FontSize = 22,
            FontWeight = FontWeight.ExtraBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid.SetColumnSpan(onFootHdr, 3);
        rightGrid.Children.Add(onFootHdr);

        var leftCalloutsStack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var rightCalloutsStack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 9; i++)
        {
            leftCalloutsStack.Children.Add(CreateCalloutRow(i, true));
            rightCalloutsStack.Children.Add(CreateCalloutRow(i, false));
        }
        Grid.SetRow(leftCalloutsStack, 1); Grid.SetColumn(leftCalloutsStack, 0);
        Grid.SetRow(rightCalloutsStack, 1); Grid.SetColumn(rightCalloutsStack, 2);
        rightGrid.Children.Add(leftCalloutsStack);
        rightGrid.Children.Add(rightCalloutsStack);

        // Center Controller Display
        var centerStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 10 };
        if (logoBmp != null)
            centerStack.Children.Add(new Image { Source = logoBmp, Width = 220, Height = 220 });
        Grid.SetRow(centerStack, 1); Grid.SetColumn(centerStack, 1);
        rightGrid.Children.Add(centerStack);

        Grid.SetColumn(rightGrid, 2);
        contentGrid.Children.Add(rightGrid);
        mainDock.Children.Add(contentGrid);
        rootGrid.Children.Add(mainDock);

        // Launch Splash Overlay
        _splashStatus = new TextBlock { Text = "INITIALIZING re-B.U.N.S macOS ENGINE...", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        _splashBar = new Border { Width = 30, Height = 6, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse("#3DDC97")) };
        var splashStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (logoBmp != null)
            splashStack.Children.Add(new Image { Source = logoBmp, Width = 240, Height = 240, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
        splashStack.Children.Add(new TextBlock { Text = "re-B.U.N.S", FontSize = 36, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
        splashStack.Children.Add(new TextBlock { Text = "GTA 6 KEYBOARD & MOUSE CONTROLLER ENGINE · macOS", FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#F687B3")), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 20) });
        splashStack.Children.Add(new Border { Width = 380, Height = 8, Background = new SolidColorBrush(Color.Parse("#2B1438")), CornerRadius = new CornerRadius(4), Padding = new Thickness(1), Child = _splashBar });
        splashStack.Children.Add(_splashStatus);

        _launchOverlay = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#471E4A"), 0), new GradientStop(Color.Parse("#14081C"), 1) }
            },
            Child = splashStack
        };
        rootGrid.Children.Add(_launchOverlay);

        Content = rootGrid;

        _engine.StateChanged += () => Dispatcher.UIThread.Post(UpdateStatus);
        _detector = new MacVehicleDetector(_engine);
        try
        {
            _icons = new PromptIconStore();
            _icons.InstallBundled();
            _ovWin = new MacPromptOverlayWindow(() => _cur);
            _prompt = new PromptDetector(_engine, _icons, s => _ovWin.Post(s));
            if (MacAppSettings.Instance.OverlayEnabled) _ovWin.Show();
        }
        catch (Exception ex) { PromptLog.Write("Button prompt overlay failed to start", ex); _overlayError = ex.Message; }
        Closed += (_, _) => { _prompt?.Dispose(); _ovWin?.Close(); _detector.Dispose(); _engine.Dispose(); };
        RefreshSchematic();
        UpdateStatus();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            var s = _engine.Snapshot;
            _liveText.Text = $"LS: {s.LX},{s.LY}   RS: {s.RX},{s.RY}   LT:{s.LT} RT:{s.RT}   [{s.FormatButtons()}]";
        };
        timer.Start();

        Opened += async (_, _) =>
        {
            await RunMacIntroAsync();
            var cmdArgs = Environment.GetCommandLineArgs();
            int pIdx = Array.FindIndex(cmdArgs, a => a.Equals("--render-preview", StringComparison.OrdinalIgnoreCase));
            if (pIdx >= 0 && pIdx + 1 < cmdArgs.Length)
            {
                await Task.Delay(350);
                try
                {
                    var rtb = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height), new Vector(96, 96));
                    rtb.Render(this);
                    rtb.Save(cmdArgs[pIdx + 1]);
                }
                catch { }
                Close();
            }
        };
    }

    static Bitmap LoadLogoBitmap()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo.png");
            if (s != null) return new Bitmap(s);
        }
        catch { }
        return null;
    }

    static void PlayMacIntroSound()
    {
        if (!MacAppSettings.Instance.PlayIntroMusic) return;
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S");
            Directory.CreateDirectory(dir);
            string mp3 = Path.Combine(dir, "intro.mp3");
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("intro.mp3"))
            {
                if (s != null)
                {
                    using var fs = new FileStream(mp3, FileMode.Create, FileAccess.Write, FileShare.Read);
                    s.CopyTo(fs);
                }
            }
            if (OperatingSystem.IsMacOS() && File.Exists(mp3))
            {
                Process.Start(new ProcessStartInfo("afplay", $"\"{mp3}\"") { UseShellExecute = false, CreateNoWindow = true });
            }
        }
        catch { }
    }

    async Task RunMacIntroAsync()
    {
        PlayMacIntroSound();
        for (int i = 1; i <= 20; i++)
        {
            _splashBar.Width = 18 * i;
            if (i == 7) _splashStatus.Text = "LOADING re-B.U.N.S GTA 6 CONTROL SCHEMES...";
            if (i == 14) _splashStatus.Text = $"READY  ·  ACTIVE PRESET: {_cur.Name.ToUpper()}";
            await Task.Delay(170);
        }
        _launchOverlay.IsVisible = false;
    }

    static Button MakeGtaButton(string text, bool whiteActive) => new()
    {
        Content = text,
        FontWeight = FontWeight.Bold,
        FontSize = 12,
        Padding = new Thickness(12, 6),
        Background = whiteActive ? Brushes.White : new SolidColorBrush(Color.Parse("#3D1F4C")),
        Foreground = whiteActive ? new SolidColorBrush(Color.Parse("#1A0C24")) : Brushes.White,
        BorderBrush = whiteActive ? Brushes.White : new SolidColorBrush(Color.Parse("#7A4E8A")),
        BorderThickness = new Thickness(1)
    };

    Border CreateCalloutRow(int slot, bool isLeft)
    {
        var actionTxt = new TextBlock { FontSize = 12.0, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        var keyTxt = new TextBlock { FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#3DDC97")), VerticalAlignment = VerticalAlignment.Center };
        var keyPill = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#22102C")),
            BorderBrush = new SolidColorBrush(Color.Parse("#3DDC97")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2),
            Margin = new Thickness(6, 0),
            Child = keyTxt
        };
        var glyphTxt = new TextBlock { FontSize = 10.5, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var glyphBadge = new Border
        {
            Width = 30, Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.Parse("#1E1626")),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5),
            Child = glyphTxt
        };

        var sp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (isLeft) { sp.Children.Add(keyPill); sp.Children.Add(actionTxt); sp.Children.Add(glyphBadge); }
        else { sp.Children.Add(glyphBadge); sp.Children.Add(actionTxt); sp.Children.Add(keyPill); }

        var row = new Border
        {
            Height = 38,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8, 2),
            Background = Brushes.Transparent,
            Child = sp
        };
        var ui = new CalloutUI(slot, isLeft, row, actionTxt, keyTxt, glyphTxt);
        row.PointerPressed += (_, _) =>
        {
            var spec = GetSpec(ui);
            if (spec != null) { _sel = spec.Target; RefreshSchematic(); }
        };
        _callouts.Add(ui);
        return row;
    }

    CalloutSpec GetSpec(CalloutUI ui)
    {
        var curId = _cur?.LayoutId ?? GtaLayoutId.ReBuns;
        var info = Profile.GtaLayouts.FirstOrDefault(x => x.Id == curId) ?? Profile.GtaLayouts[0];
        var side = info.Callouts.Where(c => c.IsLeft == ui.IsLeft).ToArray();
        return ui.Slot < side.Length ? side[ui.Slot] : null;
    }

    void CycleScheme(int delta)
    {
        int total = Profile.GtaLayouts.Length;
        int cur = _cur?.LayoutId is not null and not GtaLayoutId.Custom ? (int)_cur.LayoutId : 1;
        int next = ((cur - 1 + delta + total) % total) + 1;
        var id = (GtaLayoutId)next;
        var info = Profile.GtaLayouts.First(x => x.Id == id);
        var existing = _profiles.FirstOrDefault(p => p.LayoutId == id);
        if (existing == null) { existing = Profile.CreateGta6Preset(id); existing.Save(); _profiles.Add(existing); }
        _cur = existing;
        MacAppSettings.Instance.LastSelectedProfile = _cur.Name;
        MacAppSettings.Instance.Save();
        _engine.SetProfile(_cur);
        RefreshSchematic();
    }

    void ResetCurrentScheme()
    {
        var id = _cur?.LayoutId is not null and not GtaLayoutId.Custom ? _cur.LayoutId : GtaLayoutId.ReBuns;
        int idx = _profiles.IndexOf(_cur);
        _cur = Profile.CreateGta6Preset(id);
        _cur.Save();
        if (idx >= 0) _profiles[idx] = _cur;
        _engine.SetProfile(_cur);
        RefreshSchematic();
    }

    void SetMacControllerType(ControllerType type)
    {
        _controllerType = type;
        if (_cur != null)
        {
            _cur.ControllerType = type;
            _cur.Save();
        }
        if (_xboxToggleBtn != null && _psToggleBtn != null)
        {
            bool isXbox = type == ControllerType.Xbox;
            _xboxToggleBtn.Background = isXbox ? Brushes.White : new SolidColorBrush(Color.Parse("#3D1F4C"));
            _xboxToggleBtn.Foreground = isXbox ? new SolidColorBrush(Color.Parse("#1A0C24")) : Brushes.White;
            _psToggleBtn.Background = !isXbox ? Brushes.White : new SolidColorBrush(Color.Parse("#3D1F4C"));
            _psToggleBtn.Foreground = !isXbox ? new SolidColorBrush(Color.Parse("#1A0C24")) : Brushes.White;
        }
        RefreshSchematic();
    }

    void RefreshSchematic()
    {
        var curId = _cur?.LayoutId ?? GtaLayoutId.ReBuns;
        var info = Profile.GtaLayouts.FirstOrDefault(x => x.Id == curId) ?? Profile.GtaLayouts[0];
        _schemeNameText.Text = info.SchemeName;
        _schemeIdxText.Text = $"{info.Index} / {Profile.GtaLayouts.Length}";

        foreach (var ui in _callouts)
        {
            var spec = GetSpec(ui);
            if (spec == null) continue;
            ui.GlyphTxt.Text = ControllerNames.Glyph(spec.Target, _controllerType);
            string actionText = spec.HoldLabel == null
                ? spec.TapLabel
                : _holdView switch
                {
                    SchematicHoldView.TapOnly => spec.TapLabel,
                    SchematicHoldView.HoldOnly => $"◎ {spec.HoldLabel}",
                    _ => $"{spec.TapLabel} / ◎ {spec.HoldLabel}"
                };
            ui.ActionTxt.Text = ControllerNames.FormatLabel(actionText, _controllerType);

            var keys = _cur.Bindings.Where(b => b.Target == spec.Target).Select(b => InputNames.Pretty(b.Input)).ToList();
            if (spec.Target == PadTarget.LStickUp && _cur.LayoutId != GtaLayoutId.LeftHanded) ui.KeyTxt.Text = "W A S D";
            else if (spec.Target == PadTarget.RStickUp && _cur.Mouse.Stick == MouseStick.Right) ui.KeyTxt.Text = "Mouse";
            else ui.KeyTxt.Text = keys.Count == 0 ? "—" : string.Join(" / ", keys.Take(3));

            bool isSel = spec.Target == _sel;
            ui.Row.Background = isSel ? Brushes.White : Brushes.Transparent;
            ui.ActionTxt.Foreground = isSel ? new SolidColorBrush(Color.Parse("#1A0C24")) : Brushes.White;
        }

        _selKeys.Children.Clear();
        var matchSpec = info.Callouts.FirstOrDefault(c => c.Target == _sel);
        var glyph = ControllerNames.Glyph(_sel, _controllerType);
        _selName.Text = matchSpec != null
            ? ControllerNames.FormatLabel(matchSpec.HoldLabel != null ? $"{matchSpec.TapLabel} / ◎ {matchSpec.HoldLabel} [{glyph}]" : $"{matchSpec.TapLabel} [{glyph}]", _controllerType)
            : $"Controller: {ControllerNames.ButtonName(_sel, _controllerType)}";
        foreach (var b in _cur.Bindings.Where(b => b.Target == _sel).ToList())
        {
            var row = new DockPanel();
            var del = MakeGtaButton("✕", false);
            del.Padding = new Thickness(6, 2);
            del.Click += (_, _) => { _cur.Bindings.Remove(b); _cur.Save(); _engine.SetProfile(_cur); RefreshSchematic(); };
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            row.Children.Add(new TextBlock { Text = $"{InputNames.Pretty(b.Input)}  ({b.Activator} · {b.Mode})", Foreground = new SolidColorBrush(Color.Parse("#3DDC97")), FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
            _selKeys.Children.Add(row);
        }
    }

    void StartBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.Running)
        {
            _engine.Stop();
        }
        else
        {
            ShowVirtualPadPopupAndStart();
        }
        UpdateStatus();
    }

    async void ShowVirtualPadPopupAndStart()
    {
        var dlg = new Window
        {
            Title = "re-B.U.N.S — Virtual Pad Controls",
            Width = 520, Height = 290,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#261230"))
        };
        var sp = new StackPanel { Margin = new Thickness(22), Spacing = 10 };
        sp.Children.Add(new TextBlock { Text = "🎮  VIRTUAL PAD READY (macOS)", FontSize = 13, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse("#3DDC97")) });
        sp.Children.Add(new TextBlock { Text = $"Active Preset: {_cur.Name}", FontSize = 18, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock { Text = "•  [⌘ COMMAND KEY]  →  Pause & Play Virtual Pad Controls", FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock { Text = "•  [CONTROL + OPTION + DELETE]  →  Stop Virtual Pad Completely", FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock { Text = "•  Local Virtual Xbox 360 Bridge active on http://127.0.0.1:27654/pad", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")) });
        var btn = MakeGtaButton("GOT IT — START & LOCK", true);
        btn.HorizontalAlignment = HorizontalAlignment.Right;
        btn.Click += (_, _) => dlg.Close();
        sp.Children.Add(btn);
        dlg.Content = sp;
        await dlg.ShowDialog(this);

        if (!_engine.Start())
            ShowMacSetupDialog();
        UpdateStatus();
    }

    async void ShowMacSetupDialog()
    {
        var dlg = new Window
        {
            Title = "re-B.U.N.S macOS Accessibility & Virtual Pad Setup",
            Width = 520, Height = 260,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#261230"))
        };
        var sp = new StackPanel { Margin = new Thickness(22), Spacing = 10 };
        bool ok = MacEngine.IsAccessibilityTrusted();
        sp.Children.Add(new TextBlock { Text = ok ? "✓ macOS Accessibility Permission Granted" : "⚠ macOS Accessibility Permission Required", FontSize = 16, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock
        {
            Text = "On macOS, enable re-B.U.N.S in System Settings → Privacy & Security → Accessibility so it can lock and remap your keyboard & mouse into the virtual Xbox 360 controller.",
            FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#E0D0E8")), TextWrapping = TextWrapping.Wrap
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var openSettings = MakeGtaButton("Open macOS Accessibility Settings", true);
        openSettings.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { UseShellExecute = true }); } catch { }
            dlg.Close();
        };
        var close = MakeGtaButton("Close", false);
        close.Click += (_, _) => dlg.Close();
        row.Children.Add(close);
        row.Children.Add(openSettings);
        sp.Children.Add(row);
        dlg.Content = sp;
        await dlg.ShowDialog(this);
    }

    // ================= Experimental features (ported from Windows, untested on a real Mac) =================
    Window _expWin;

    void ShowExperimentalWindow()
    {
        if (_expWin != null) { _expWin.Activate(); return; }
        var s = MacAppSettings.Instance;
        var dim = new SolidColorBrush(Color.Parse("#E0D0E8"));
        var pink = new SolidColorBrush(Color.Parse("#F687B3"));
        var sp = new StackPanel { Margin = new Thickness(22), Spacing = 8 };
        void Head(string t) => sp.Children.Add(new TextBlock { Text = t, FontSize = 12, FontWeight = FontWeight.ExtraBold, Foreground = pink, Margin = new Thickness(0, 10, 0, 0) });
        void Note(string t) => sp.Children.Add(new TextBlock { Text = t, FontSize = 11.5, Foreground = dim, TextWrapping = TextWrapping.Wrap });
        CheckBox Check(string t, bool v, Action<bool> set)
        {
            var cb = new CheckBox { Content = new TextBlock { Text = t, Foreground = Brushes.White, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap }, IsChecked = v };
            cb.IsCheckedChanged += (_, _) => { set(cb.IsChecked == true); s.Save(); };
            sp.Children.Add(cb);
            return cb;
        }
        // A button that shows a key and rebinds it on click (next key / mouse press)
        Button KeyButton(Func<string> get, Action<string> set)
        {
            var b = MakeGtaButton(InputNames.Pretty(get() ?? "") is { Length: > 0 } t ? t : "—", false);
            b.MinWidth = 70;
            b.Click += (_, _) =>
            {
                b.Content = "press…";
                _engine.Capture = name => Dispatcher.UIThread.Post(() =>
                {
                    if (name == "Escape") name = ""; // Esc clears
                    set(name); s.Save(); _engine.ReloadHotkeys();
                    b.Content = name.Length > 0 ? InputNames.Pretty(name) : "—";
                });
            };
            return b;
        }
        StackPanel Row(string label, Control c)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            r.Children.Add(new TextBlock { Text = label, Width = 150, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            r.Children.Add(c);
            return r;
        }

        sp.Children.Add(new TextBlock { Text = "🧪  EXPERIMENTAL — ported from Windows, not yet tested on a Mac", FontSize = 15, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        Note("These work on the Windows version. On macOS they are new and untested — please report what works and what doesn't.");

        // Scenario hotkeys
        Head("SCENARIO HOTKEYS");
        Note("Switch which bindings are active while playing. On most Mac keyboards hold fn for F1-F4. Click a key to change it (Esc clears).");
        sp.Children.Add(Row("On Foot", KeyButton(() => s.HotkeyOnFoot, v => s.HotkeyOnFoot = v)));
        sp.Children.Add(Row("Land / Water Vehicles", KeyButton(() => s.HotkeyVehicles, v => s.HotkeyVehicles = v)));
        sp.Children.Add(Row("Melee", KeyButton(() => s.HotkeyMelee, v => s.HotkeyMelee = v)));
        sp.Children.Add(Row("Aiming", KeyButton(() => s.HotkeyAiming, v => s.HotkeyAiming = v)));
        Check("Auto-switch to Aiming while holding right-click (On Foot only)", s.AutoSwitchAimOnRightClick, v => s.AutoSwitchAimOnRightClick = v);

        // Vehicle detector
        Head("ON FOOT / VEHICLES DETECTOR (PICTURE BASED)");
        Note("Looks at the screen about 5 times a second while the pad is locked and switches On Foot ↔ Vehicles by itself. After pressing F (enter / exit vehicle) it switches within about a second; otherwise it waits until it is very sure. Needs the Screen Recording permission; the game should fill the chosen display.");
        Check("Switch On Foot / Vehicles automatically from the picture", s.AutoScenarioFromPicture, v => s.AutoScenarioFromPicture = v);
        Check("Record training samples (one screenshot a second into a folder named after the current scenario)", s.RecordScenarioSamples, v => s.RecordScenarioSamples = v);
        Note("While recording, keep the scenario right with your hotkeys. The first 2 s after a scenario change and the first 3 s after F are skipped.");
        var displays = MacScreen.DisplayNames();
        var dispBox = new ComboBox { ItemsSource = displays.Count > 0 ? displays : new List<string> { "Display 1 (main)" }, SelectedIndex = Math.Clamp(s.DetectorDisplay, 0, Math.Max(0, displays.Count - 1)), MinWidth = 260 };
        dispBox.SelectionChanged += (_, _) => { if (dispBox.SelectedIndex >= 0) { s.DetectorDisplay = dispBox.SelectedIndex; s.Save(); } };
        sp.Children.Add(Row("Game display", dispBox));
        var permRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var permBtn = MakeGtaButton(MacScreen.HasPermission() ? "✓ Screen Recording allowed" : "⚠ Allow Screen Recording", false);
        permBtn.Click += (_, _) => { if (!MacScreen.RequestPermission()) MacScreen.OpenPermissionSettings(); };
        var folderBtn = MakeGtaButton("Open samples folder", false);
        folderBtn.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(MacSampleRecorder.Folder); Process.Start(new ProcessStartInfo("open", $"\"{MacSampleRecorder.Folder}\"") { UseShellExecute = false }); } catch { }
        };
        permRow.Children.Add(permBtn); permRow.Children.Add(folderBtn);
        sp.Children.Add(permRow);
        var detStatus = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#3DDC97")), FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(detStatus);

        // Button prompt overlay
        Head("BUTTON PROMPT OVERLAY");
        Note("Shows your key on top of the game's controller prompts (A, ✕, LB, D-pad…) on the game display chosen above, and follows them as they move. Needs the Screen Recording permission; clicks pass through it. Uses the built-in Xbox and PlayStation 5 prompt icons.");
        Check("Show my keys over button prompts", s.OverlayEnabled, v =>
        {
            s.OverlayEnabled = v;
            if (_ovWin == null) return;
            if (v) _ovWin.Show(); else _ovWin.Hide();
        });
        var scoreLbl = new TextBlock { Text = $"Match strictness: {s.OverlayMatchScore:0.00} (higher = fewer wrong labels, may miss some)", Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
        var scoreSlider = new Slider { Minimum = 0.5, Maximum = 0.95, Value = s.OverlayMatchScore, Width = 260 };
        scoreSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            s.OverlayMatchScore = Math.Round(scoreSlider.Value, 2);
            scoreLbl.Text = $"Match strictness: {s.OverlayMatchScore:0.00} (higher = fewer wrong labels, may miss some)"; s.Save();
        };
        sp.Children.Add(scoreLbl); sp.Children.Add(scoreSlider);
        var ovStatus = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#3DDC97")), FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(ovStatus);

        // Stick hold & flick carry
        Head("STICK HOLD & FLICKS");
        Note("Stick hold: while the key is held, the mouse moves the stick like your thumb and it stays there instead of springing back. Hotwiring: hold it and move the mouse down. Key cloner: hold it and move the mouse in circles.");
        sp.Children.Add(Row("Stick hold key", KeyButton(() => s.HotkeyStickHold, v => s.HotkeyStickHold = v)));
        Note("Flick carry: a fast mouse flick turns as far as the mouse moved, even though the game caps turning speed at full stick (0 = off).");
        var flickLbl = new TextBlock { Text = $"Flick carry: {_cur.Mouse.FlickCarryMs:0} ms", Foreground = Brushes.White };
        var flickSlider = new Slider { Minimum = 0, Maximum = 1000, Value = _cur.Mouse.FlickCarryMs, Width = 260 };
        flickSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            _cur.Mouse.FlickCarryMs = Math.Round(flickSlider.Value / 10) * 10;
            flickLbl.Text = $"Flick carry: {_cur.Mouse.FlickCarryMs:0} ms"; _cur.Save();
        };
        sp.Children.Add(flickLbl); sp.Children.Add(flickSlider);

        // Weapon wheel
        Head("WEAPON WHEEL SLOT KEYS");
        Note("Press a slot key to pick that Loadout slot: re-B.U.N.S holds the wheel button and points the look stick at the slot (1 = top, then clockwise). These keys take priority over bindings on the same keys.");
        Check("Weapon wheel slot keys", s.WeaponWheelKeys, v => s.WeaponWheelKeys = v);
        var holdLbl = new TextBlock { Text = $"Hold time: {s.WeaponWheelHoldMs} ms", Foreground = Brushes.White };
        var holdSlider = new Slider { Minimum = 300, Maximum = 2000, Value = s.WeaponWheelHoldMs, Width = 260 };
        holdSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            s.WeaponWheelHoldMs = (int)Math.Round(holdSlider.Value / 50) * 50;
            holdLbl.Text = $"Hold time: {s.WeaponWheelHoldMs} ms"; s.Save();
        };
        sp.Children.Add(holdLbl); sp.Children.Add(holdSlider);
        string[] slotNames = { "top", "top-right", "right", "bottom-right", "bottom", "bottom-left", "left", "top-left" };
        var grid = new WrapPanel();
        for (int i = 0; i < 8; i++)
        {
            int slot = i;
            var cell = new StackPanel { Margin = new Thickness(0, 0, 10, 6), Spacing = 2 };
            cell.Children.Add(new TextBlock { Text = $"Slot {slot + 1} ({slotNames[slot]})", FontSize = 11, Foreground = dim });
            cell.Children.Add(KeyButton(
                () => { var k = s.WeaponWheelSlotKeys ?? MacAppSettings.DefaultWheelKeys(); return slot < k.Length ? k[slot] : ""; },
                v => { var k = (s.WeaponWheelSlotKeys ?? MacAppSettings.DefaultWheelKeys()).ToArray(); if (k.Length < 8) Array.Resize(ref k, 8); k[slot] = v; s.WeaponWheelSlotKeys = k; }));
            grid.Children.Add(cell);
        }
        sp.Children.Add(grid);
        var reset = MakeGtaButton("Reset slot keys to 1-8", false);
        reset.Click += (_, _) => { s.WeaponWheelSlotKeys = MacAppSettings.DefaultWheelKeys(); s.Save(); _engine.ReloadHotkeys(); _expWin?.Close(); ShowExperimentalWindow(); };
        sp.Children.Add(reset);

        _expWin = new Window
        {
            Title = "re-B.U.N.S — Experimental (macOS)",
            Width = 620, Height = 820,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#261230")),
            Content = new ScrollViewer { Content = sp }
        };
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) =>
        {
            detStatus.Text = $"Scenario: {_engine.CurrentScenario}   ·   Detector: {_detector.Status}";
            ovStatus.Text = "Overlay: " + (_overlayError != null ? "failed to start: " + _overlayError : _prompt?.StatusText() ?? "unavailable");
            permBtn.Content = MacScreen.HasPermission() ? "✓ Screen Recording allowed" : "⚠ Allow Screen Recording";
        };
        t.Start();
        _expWin.Closed += (_, _) => { t.Stop(); _engine.Capture = null; _expWin = null; };
        _expWin.Show(this);
    }

    Window _toastWin;
    TextBlock _toastText;
    Border _toastPill;
    DispatcherTimer _toastTimer;
    bool _toastInit, _lastToastRunning, _lastToastLocked;
    string _lastToastScenario = "On Foot";

    void ShowMacToast(string message, string accentHex)
    {
        if (!MacAppSettings.Instance.ShowHudNotifications) return;
        try
        {
            if (_toastWin == null)
            {
                _toastText = new TextBlock { FontSize = 15, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White };
                _toastPill = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#E61E0D28")),
                    BorderThickness = new Thickness(1.6),
                    CornerRadius = new CornerRadius(20),
                    Padding = new Thickness(18, 9, 18, 9),
                    Child = _toastText
                };
                _toastWin = new Window
                {
                    SystemDecorations = SystemDecorations.None,
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
                    Background = Brushes.Transparent,
                    Topmost = true,
                    ShowInTaskbar = false,
                    CanResize = false,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    Content = _toastPill
                };
                _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
                _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toastWin?.Hide(); };
            }
            _toastText.Text = message;
            _toastPill.BorderBrush = new SolidColorBrush(Color.Parse(accentHex));
            _toastWin.Show();
            var screen = Screens.Primary;
            if (screen != null)
            {
                double w = _toastWin.Bounds.Width > 0 ? _toastWin.Bounds.Width : 280;
                _toastWin.Position = new PixelPoint((int)(screen.Bounds.X + (screen.Bounds.Width - w) / 2), screen.Bounds.Y + 24);
            }
            _toastTimer.Stop();
            _toastTimer.Start();
        }
        catch { }
    }

    void UpdateStatus()
    {
        _startBtn.Content = _engine.Running ? "■  STOP VIRTUAL PAD" : "▶  START VIRTUAL PAD";
        _startBtn.Background = new SolidColorBrush(Color.Parse(_engine.Running ? "#9A2842" : "#1E8A5A"));
        _statusText.Text = !_engine.Running ? "STOPPED" : (_engine.Locked ? $"LOCKED · {_engine.CurrentScenario.ToUpperInvariant()} (⌘ = Unlock)" : "UNLOCKED · Press ⌘ to Lock");

        if (!_toastInit)
        {
            _toastInit = true;
            _lastToastRunning = _engine.Running;
            _lastToastLocked = _engine.Locked;
            _lastToastScenario = _engine.CurrentScenario ?? "On Foot";
        }
        else
        {
            string sc = _engine.CurrentScenario ?? "On Foot";
            if (_lastToastRunning && !_engine.Running)
                ShowMacToast("VIRTUAL PAD STOPPED", "#FF6B8A");
            else if (_engine.Running && _lastToastLocked != _engine.Locked)
                ShowMacToast(_engine.Locked ? $"VIRTUAL PAD LOCKED · {sc.ToUpperInvariant()}" : "VIRTUAL PAD UNLOCKED", _engine.Locked ? "#3DDC97" : "#FFC857");
            else if (_engine.Running && !string.Equals(_lastToastScenario, sc, StringComparison.OrdinalIgnoreCase))
                ShowMacToast($"SCENARIO · {sc.ToUpperInvariant()}", "#00E5FF");
            _lastToastRunning = _engine.Running;
            _lastToastLocked = _engine.Locked;
            _lastToastScenario = sc;
        }
    }
}
