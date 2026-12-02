using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drw = System.Drawing;

namespace ReBuns;

// Button Prompt Overlay glue: lifecycle and the BUTTON PROMPT OVERLAY settings card.
public partial class MainWindow
{
    PromptIconStore _ovStore;
    PromptDetector _ovDetector;
    PromptOverlayWindow _ovWindow;
    DispatcherTimer _ovTimer, _ovSaveTimer;
    Process _ovProc;
    TextBlock _ovStatus;
    string _ovNote = "";
    long _ovNoteUntil;

    sealed record OvProc(string Exe, string Hint, string Text) { public override string ToString() => Text; }

    /// <summary>What to remember about the chosen window's title: "xbox" for cloud gaming tabs, else nothing (largest window).</summary>
    static string TitleHint(string title) => title.Contains("xbox", StringComparison.OrdinalIgnoreCase) ? "xbox" : "";

    void InitPromptOverlay()
    {
        try
        {
            _ovStore = new PromptIconStore();
            _ovStore.InstallBundled();
            _ovWindow = new PromptOverlayWindow(_engine, () => _cur);
            _ovDetector = new PromptDetector(_engine, _ovStore, _ovWindow.Post);

            _ovTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _ovTimer.Tick += (_, _) => UpdateOverlayStatus();
            _ovTimer.Start();
            _ovSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _ovSaveTimer.Tick += (_, _) => { _ovSaveTimer.Stop(); AppSettings.Instance.Save(); };
        }
        catch (Exception ex) { PromptLog.Write("Overlay init failed", ex); }
    }

    void ShutdownPromptOverlay()
    {
        try { _ovTimer?.Stop(); } catch { }
        try { _ovDetector?.Dispose(); } catch (Exception ex) { PromptLog.Write("Detector dispose failed", ex); }
        try { _ovWindow?.Close(); } catch { }
        try { _ovProc?.Dispose(); } catch { }
    }

    void SetOverlayNote(string text)
    {
        _ovNote = text;
        _ovNoteUntil = Environment.TickCount64 + 6000;
        UpdateOverlayStatus();
    }


    void BuildOverlayCard(StackPanel c, Action<StackPanel, string, bool, Action<bool>> addCheck,
        Action<StackPanel, string, double, double, double, Action<double>> addSlider)
    {
        var s = AppSettings.Instance;
        addCheck(c, "Enable button prompt overlay", s.OverlayEnabled, v => { s.OverlayEnabled = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "Draws your mapped key on top of the game's on-screen button prompts (A / RB / LT …) while the pad is locked.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6)
        });

        // Target
        c.Children.Add(new TextBlock { Text = "Game window (where the stream plays):", FontSize = 12, Foreground = (Brush)FindResource("Dim"), Margin = new Thickness(0, 4, 0, 4) });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        var combo = new ComboBox { Width = 420 };
        var refresh = new Button { Content = "↻", Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Refresh the list of open windows" };
        bool filling = false;
        void Fill()
        {
            filling = true;
            var items = new List<OvProc> { new("", "", "Screen the mouse is locked to") };
            try
            {
                // one entry per window, so the browser window playing play.xbox.com can be picked
                foreach (var (exe, title) in WinInfo.ListWindows().OrderBy(x => x.Exe, StringComparer.OrdinalIgnoreCase))
                    items.Add(new OvProc(exe, TitleHint(title), $"{exe} — {(title.Length > 56 ? title[..56] + "…" : title)}"));
            }
            catch (Exception ex) { PromptLog.Write("Window list failed", ex); }
            var st = AppSettings.Instance;
            string saved = st.OverlayTargetProcess ?? "", savedHint = st.OverlayTargetTitle ?? "";
            int idx = items.FindIndex(i => string.Equals(i.Exe, saved, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Hint, savedHint, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = items.FindIndex(i => string.Equals(i.Exe, saved, StringComparison.OrdinalIgnoreCase));
            if (idx < 0 && saved != "") { items.Add(new OvProc(saved, savedHint, savedHint == "" ? saved : $"{saved} — window with \"{savedHint}\" in its title")); idx = items.Count - 1; }
            combo.ItemsSource = items;
            combo.SelectedIndex = Math.Max(0, idx);
            filling = false;
        }
        combo.SelectionChanged += (_, _) =>
        {
            if (filling || combo.SelectedItem is not OvProc p) return;
            AppSettings.Instance.OverlayTargetProcess = p.Exe;
            AppSettings.Instance.OverlayTargetTitle = p.Hint;
            AppSettings.Instance.Save();
            UpdateCaptureVisibility();
        };
        refresh.Click += (_, _) => Fill();
        Fill();
        row.Children.Add(combo);
        row.Children.Add(refresh);
        c.Children.Add(row);
        c.Children.Add(new TextBlock
        {
            Text = "Playing in a browser (play.xbox.com)? Pick that browser window. The overlay then reads only that window, so other windows on top don't matter, and Discord / OBS screen shares show the labels (share your Screen, not the browser window).",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
        });
        var borderBtn = new Button
        {
            Content = "Hide the yellow border around the game window…", HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 0, 2),
            ToolTip = "Opens Windows Settings > Privacy & security > Screenshot borders. Turn on letting desktop apps hide the border; the overlay picks it up within a few seconds."
        };
        borderBtn.Click += (_, _) => WindowCapture.OpenBorderSettings();
        c.Children.Add(borderBtn);
        c.Children.Add(new TextBlock
        {
            Text = "Windows draws that border while an app reads a window. It can only be hidden after you allow it in Windows Settings (Screenshot borders).",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });

        addCheck(c, "Auto-switch On Foot ↔ Vehicles (vehicle detector, EXPERIMENTAL)", s.AutoScenarioFromPicture, v => { s.AutoScenarioFromPicture = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "A small image model trained on recorded gameplay looks at the game about 5 times a second and switches only when it has been sure for about a second. Still learning: it needs more recorded driving (record samples with this off), and the status line shows how sure it is. Aiming / Melee are left alone; F1-F4 still work.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8)
        });

        // Training samples for the future On Foot / Vehicle image classifier
        addCheck(c, "Record scenario samples (for the vehicle detector)", s.RecordScenarioSamples, v => { s.RecordScenarioSamples = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "While the pad is locked, saves a small screenshot about once a second into a folder named after the current scenario. Keep the scenario right with F1-F4 as you play; the vehicle detector keeps switching if it's on, so fix any wrong switch straight away. Frames from the first 2 s after a scenario change, the first 3 s after pressing F (getting in / out), and frames that barely changed are skipped. Even with the prompt overlay off, the stream must be the game window above.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4)
        });
        var samplesBtn = new Button
        {
            Content = "Open samples folder", HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 0, 8)
        };
        samplesBtn.Click += (_, _) =>
        {
            try { System.IO.Directory.CreateDirectory(SampleRecorder.Folder); System.Diagnostics.Process.Start("explorer.exe", SampleRecorder.Folder); } catch { }
        };
        samplesBtn.ToolTip = "Saved so far: " + SampleRecorder.Summary();
        samplesBtn.ToolTipOpening += (_, _) => samplesBtn.ToolTip = "Saved so far: " + SampleRecorder.Summary();
        c.Children.Add(samplesBtn);

        addSlider(c, "Match sensitivity (higher = stricter)", 0.55, 0.95, Math.Clamp(s.OverlayMatchScore, 0.55, 0.95), v =>
        {
            s.OverlayMatchScore = v;
            _ovSaveTimer?.Stop();
            _ovSaveTimer?.Start(); // debounce disk writes while dragging
        });

        _ovStatus = new TextBlock { FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        c.Children.Add(_ovStatus);
        UpdateOverlayStatus();
    }

    /// <summary>
    /// Discord / OBS see the overlay whenever the detector reads the game window itself (window capture). With a
    /// screen grab it must stay hidden from captures, or the detector would see its own labels covering the icons.
    /// </summary>
    void UpdateCaptureVisibility()
    {
        try { _ovWindow?.SetCaptureVisible(_ovDetector != null && _ovDetector.WindowCaptureActive); }
        catch (Exception ex) { PromptLog.Write("Capture visibility change failed", ex); }
    }

    void UpdateOverlayStatus()
    {
        UpdateCaptureVisibility();
        if (_ovStatus == null || _ovDetector == null) return;
        try
        {
            _ovProc ??= Process.GetCurrentProcess();
            _ovProc.Refresh();
            double mb = _ovProc.PrivateMemorySize64 / 1048576.0;
            string text = _ovDetector.StatusText();
            string hud = _ovDetector.HudStatus;
            if (hud != "") text += $"\nAuto scenario: {hud} · now: {_engine.CurrentScenario}";
            if (_ovDetector.WindowCaptureHasBorder) text += "\nYellow border shown: allow hiding it with the button above (Windows Settings).";
            if (Environment.TickCount64 < _ovNoteUntil && _ovNote != "") text = _ovNote + "\n" + text;
            _ovStatus.Text = text + "\nMemory: " + mb.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
        }
        catch { }
    }
}
