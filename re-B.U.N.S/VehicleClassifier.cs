using System;
using System.Collections.Generic;
using System.IO;
using Cv = OpenCvSharp;

namespace ReBuns;

/// <summary>
/// On Foot / Vehicle from the game picture: a small CNN (Hud/vehicle.onnx, trained on the player's own recorded samples)
/// looks at the whole frame shrunk to 256x144. The probability is averaged over the last second; the scenario only
/// switches when that average is clearly one way, and only between On Foot and Vehicles (Aiming / Melee are left alone).
/// </summary>
sealed class VehicleClassifier : IDisposable
{
    const int InW = 256, InH = 144, Window = 8;
    const double ToVehicle = 0.95, ToFoot = 0.05;
    const string Foot = "On Foot", Veh = "Land / Water Vehicles";

    readonly Cv.Dnn.Net _net;
    readonly Cv.Mat _small = new(), _bgr = new();
    readonly Queue<double> _recent = new();
    public double Last { get; private set; } = -1;
    public double Average { get; private set; } = -1;
    public string Seen => _menu.InMenu ? "menu" : Average < 0 ? "" : $"vehicle {Average:P0}";

    VehicleClassifier(Cv.Dnn.Net net) { _net = net; }

    public static VehicleClassifier TryCreate()
    {
        try
        {
            using var s = typeof(VehicleClassifier).Assembly.GetManifestResourceStream("Hud/vehicle.onnx");
            if (s == null) { PromptLog.Write("Vehicle detector model missing"); return null; }
            using var ms = new MemoryStream(); s.CopyTo(ms);
            var net = Cv.Dnn.CvDnn.ReadNetFromOnnx(ms.ToArray());
            if (net == null || net.Empty()) { PromptLog.Write("Vehicle detector model failed to load"); return null; }
            net.SetPreferableBackend(Cv.Dnn.Backend.OPENCV);
            net.SetPreferableTarget(Cv.Dnn.Target.CPU);
            return new VehicleClassifier(net);
        }
        catch (Exception ex) { PromptLog.Write("Vehicle detector failed to load", ex); return null; }
    }

    /// <summary>
    /// Vehicle = probability (0..1) of vehicle vs on foot; Menu = probability the frame is a menu (pause, map, settings,
    /// phone, Xbox guide). The model's classes are 0 on foot, 1 vehicle, 2 menu, 3 weapon wheel (older 2-class models: no menu).
    /// </summary>
    public (double Vehicle, double Menu) Classify(Cv.Mat bgraFull)
    {
        Cv.Cv2.Resize(bgraFull, _small, new Cv.Size(InW, InH), 0, 0, Cv.InterpolationFlags.Area);
        Cv.Cv2.CvtColor(_small, _bgr, Cv.ColorConversionCodes.BGRA2BGR);
        // the training saved 384x216 JPEGs and shrank them again; one extra area resize step here is close enough
        using var blob = Cv.Dnn.CvDnn.BlobFromImage(_bgr, 1.0 / 255, new Cv.Size(InW, InH), new Cv.Scalar(0, 0, 0), swapRB: false, crop: false);
        _net.SetInput(blob, "x");
        using var logits = _net.Forward("logits");
        var l = new float[logits.Cols];
        for (int i = 0; i < l.Length; i++) l[i] = logits.At<float>(0, i);
        return MenuSwitch.FromLogits(l);
    }

    // After F (Enter / Exit Vehicle) the answer is about to change, so a few checks taken after the press are enough
    // and the bar is lower; the rest of the time it needs a long, near-certain run (cutscenes, menus, walking past cars).
    const long ArmedMs = 5000; const int ArmedN = 3; const double ArmedVeh = 0.7, ArmedFoot = 0.3;
    readonly Queue<double> _afterPress = new();
    long _seenPress; bool _armedDone;

    readonly MenuSwitch _menu = new();
    public double LastMenu { get; private set; }

    /// <summary>Classifies, averages recent checks and switches the scenario when it's clear.</summary>
    public void Update(Cv.Mat bgraFull, Engine engine)
    {
        double menu;
        (Last, menu) = Classify(bgraFull);
        LastMenu = menu;
        // Menus use the On Foot controls; the previous controls come back when the menu closes.
        if (_menu.Step(menu, engine.CurrentScenario, engine.SetScenario, msg => PromptLog.Write("Vehicle detector: " + msg))) return;
        _recent.Enqueue(Last);
        while (_recent.Count > Window) _recent.Dequeue();
        double sum = 0; foreach (var p in _recent) sum += p;
        Average = sum / _recent.Count;

        long press = engine.LastEnterExitMs, now = Environment.TickCount64;
        if (press != _seenPress) { _seenPress = press; _afterPress.Clear(); _armedDone = false; }
        if (press != 0 && !_armedDone && now - press <= ArmedMs)
        {
            _afterPress.Enqueue(Last);
            while (_afterPress.Count > ArmedN) _afterPress.Dequeue();
            if (_afterPress.Count == ArmedN)
            {
                double s = 0; foreach (var p in _afterPress) s += p;
                if (TrySwitch(engine, s / ArmedN, ArmedVeh, ArmedFoot, "after F")) { _armedDone = true; _recent.Clear(); }
            }
            return;
        }
        if (_recent.Count < Window) return;
        TrySwitch(engine, Average, ToVehicle, ToFoot, "");
    }

    static bool TrySwitch(Engine engine, double avg, double toVeh, double toFoot, string why)
    {
        string cur = engine.CurrentScenario;
        string tag = why.Length > 0 ? $", {why}" : "";
        if (avg >= toVeh && string.Equals(cur, Foot, StringComparison.OrdinalIgnoreCase))
        {
            engine.SetScenario(Veh);
            PromptLog.Write($"Vehicle detector: in a vehicle ({avg:P0}{tag}) -> {Veh}");
            return true;
        }
        if (avg <= toFoot && string.Equals(cur, Veh, StringComparison.OrdinalIgnoreCase))
        {
            engine.SetScenario(Foot);
            PromptLog.Write($"Vehicle detector: on foot ({avg:P0}{tag}) -> {Foot}");
            return true;
        }
        return false;
    }

    public void Reset() { _recent.Clear(); _afterPress.Clear(); _armedDone = false; Average = -1; Last = -1; _menu.Reset(); }

    public void Dispose() { _net.Dispose(); _small.Dispose(); _bgr.Dispose(); }
}
