using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drw = System.Drawing;

namespace ReBuns;

// Button Prompt Overlay glue: lifecycle, teach flow and the BUTTON PROMPT OVERLAY settings card.
public partial class MainWindow
{
    PromptIconStore _ovStore;
    PromptDetector _ovDetector;
    PromptOverlayWindow _ovWindow;
    PromptTeachWindow _teachWin;
    DispatcherTimer _ovTimer, _ovSaveTimer, _countdownTimer;
    Process _ovProc;
    TextBlock _ovStatus, _ovHint;
    StackPanel _ovIconList;
    Button _ovTeachBtn;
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
            _engine.TeachRequested += () => Dispatcher.BeginInvoke(new Action(() => BeginTeach()));
            _ovStore.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshOverlayIconList));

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
        try { _ovTimer?.Stop(); _countdownTimer?.Stop(); } catch { }
        try { _ovDetector?.Dispose(); } catch (Exception ex) { PromptLog.Write("Detector dispose failed", ex); }
        try { _teachWin?.Close(); } catch { }
        try { _ovWindow?.Close(); } catch { }
        try { _ovProc?.Dispose(); } catch { }
    }

    void SetOverlayNote(string text)
    {
        _ovNote = text;
        _ovNoteUntil = Environment.TickCount64 + 6000;
        UpdateOverlayStatus();
    }

    // ---------------- Teach flow ----------------
    void BeginTeach()
    {
        if (_teachWin != null || _ovDetector == null) return;
        try
        {
            if (!_ovDetector.TryResolveTarget(out var rect, out var desc))
            {
                SetOverlayNote("Teach failed — capture target not found (" + (string.IsNullOrWhiteSpace(AppSettings.Instance.OverlayTargetProcess) ? "locked screen" : AppSettings.Instance.OverlayTargetProcess) + ").");
                return;
            }
            _engine.Unlock(); // free the mouse so the user can drag a rectangle
            var frame = _ovDetector.CaptureTarget(rect);
            var win = new PromptTeachWindow(frame, rect, _engine.ControllerType, (target, crop) =>
            {
                _ovStore.Add(crop, target, frame.Height);
                SetOverlayNote($"Saved {ControllerNames.ButtonName(target, _engine.ControllerType)} icon.");
            });
            _teachWin = win;
            win.Closed += (_, _) => _teachWin = null;
            win.Show();
            win.Activate();
        }
        catch (Exception ex)
        {
            _teachWin = null;
            PromptLog.Write("Teach failed", ex);
            SetOverlayNote("Teach failed: " + ex.Message);
        }
    }

    void StartTeachCountdown()
    {
        if (_countdownTimer != null && _countdownTimer.IsEnabled) return;
        int n = 3;
        _ovTeachBtn.Content = $"Teach in {n}…";
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (_, _) =>
        {
            n--;
            if (n > 0) { _ovTeachBtn.Content = $"Teach in {n}…"; return; }
            _countdownTimer.Stop();
            _ovTeachBtn.Content = "Teach icon (3 s countdown)";
            BeginTeach();
        };
        _countdownTimer.Start();
    }

    // ---------------- Settings card ----------------
    string TeachKeyHint()
    {
        var k = AppSettings.Instance.HotkeyTeach;
        return IsKeySet(k) ? $"Or press [{HkName(k)}] in game while a prompt is visible"
                           : "Or set a Teach hotkey in the Hotkeys panel to capture while in game";
    }

    void UpdateOverlayHint()
    {
        if (_ovHint != null) _ovHint.Text = TeachKeyHint();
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
            Text = "Playing in a browser (play.xbox.com)? Pick that browser window. The overlay then reads only that window, so other windows on top don't matter.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
        });
        addCheck(c, "Show overlay in screen shares & recordings (Discord, OBS)", s.OverlayShowInCapture, v => { s.OverlayShowInCapture = v; s.Save(); UpdateCaptureVisibility(); });
        c.Children.Add(new TextBlock
        {
            Text = "Needs a game window picked above (not \"Screen the mouse is locked to\"). In Discord, share your Screen, not the browser window.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4)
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

        // Automatic On Foot / Vehicles from the HUD
        addCheck(c, "Auto-switch On Foot ↔ Vehicles (reads the minimap)", s.AutoScenarioFromHud, v => { s.AutoScenarioFromHud = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "Minimap at the bottom left without the money at the top right = in a vehicle; no minimap = on foot. Pressing D-pad down (minimap + money) changes nothing. Works even with the prompt overlay off, while the pad is locked. Needs the stream full screen in the game window above.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8)
        });

        addCheck(c, "Auto-switch On Foot ↔ Vehicles (vehicle detector, EXPERIMENTAL)", s.AutoScenarioFromPicture, v => { s.AutoScenarioFromPicture = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "A small image model trained on recorded gameplay looks at the game about 5 times a second and switches only when it has been sure for about a second. Still learning: it needs more recorded driving (record samples with this off), and the status line shows how sure it is. Replaces the minimap switch above when both are on. Aiming / Melee are left alone; F1-F4 still work.",
            FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8)
        });

        // Training samples for the future On Foot / Vehicle image classifier
        addCheck(c, "Record scenario samples (for the vehicle detector)", s.RecordScenarioSamples, v => { s.RecordScenarioSamples = v; s.Save(); });
        c.Children.Add(new TextBlock
        {
            Text = "While the pad is locked, saves a small screenshot about once a second into a folder named after the current scenario. Keep the scenario right with F1-F4 as you play (the minimap auto-switch is paused while recording). Frames from the first 2 s after a scenario change, and frames that barely changed, are skipped. Even with the prompt overlay off, the stream must be the game window above.",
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

        var traceBtn = new Button
        {
            Content = "Record label trace (60 s)", HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 0, 8),
            ToolTip = "For fixing choppy labels: click, then within 60 s move around with a prompt on screen. Saves label-trace.csv next to crash.log."
        };
        traceBtn.Click += (_, _) => _ovWindow?.StartTrace(60);
        c.Children.Add(traceBtn);

        // Teach
        _ovTeachBtn = new Button { Content = "Teach icon (3 s countdown)", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 6, 14, 6) };
        _ovTeachBtn.Click += (_, _) => StartTeachCountdown();
        c.Children.Add(_ovTeachBtn);
        _ovHint = new TextBlock { FontSize = 11.5, Foreground = (Brush)FindResource("Dim"), Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
        UpdateOverlayHint();
        c.Children.Add(_ovHint);

        c.Children.Add(new TextBlock { Text = "Taught icons", FontSize = 12, Foreground = (Brush)FindResource("Dim"), Margin = new Thickness(0, 0, 0, 4) });
        _ovIconList = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        c.Children.Add(_ovIconList);
        RefreshOverlayIconList();

        addSlider(c, "Icon brightness threshold (prompt glyphs must be brighter than this)", 120, 250, Math.Clamp(s.OverlayBrightThreshold, 120, 250), v =>
        {
            s.OverlayBrightThreshold = v;
            _ovSaveTimer?.Stop();
            _ovSaveTimer?.Start();
        });
        addCheck(c, "Thorough mode (slower, max 3 scans/s — for icons that are not bright)", s.OverlayThoroughMode, v => { s.OverlayThoroughMode = v; s.Save(); });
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

    void RefreshOverlayIconList()
    {
        if (_ovIconList == null || _ovStore == null) return;
        _ovIconList.Children.Clear();
        var icons = _ovStore.Snapshot();
        if (icons.Length == 0)
        {
            _ovIconList.Children.Add(new TextBlock { Text = "None yet — teach at least one icon.", FontSize = 11.5, Foreground = (Brush)FindResource("Dim") });
            return;
        }
        foreach (var icon in icons)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
            var del = new Button { Content = "✕", Padding = new Thickness(7, 1, 7, 1), ToolTip = "Delete this icon", VerticalAlignment = VerticalAlignment.Center };
            var ic = icon;
            del.Click += (_, _) => _ovStore.Remove(ic);
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            var img = new System.Windows.Controls.Image { Height = 32, Margin = new Thickness(0, 0, 10, 0), Stretch = Stretch.Uniform };
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = new MemoryStream(File.ReadAllBytes(PromptIconStore.PathOf(icon)));
                bi.EndInit();
                bi.Freeze();
                img.Source = bi;
            }
            catch { }
            row.Children.Add(img);
            row.Children.Add(new TextBlock
            {
                Text = ControllerNames.ButtonName(icon.Target, _engine.ControllerType), FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center
            });
            _ovIconList.Children.Add(row);
        }
    }

    /// <summary>The overlay may be visible to screen captures only while the detector reads the game window itself.</summary>
    void UpdateCaptureVisibility()
    {
        try { _ovWindow?.SetCaptureVisible(AppSettings.Instance.OverlayShowInCapture && _ovDetector != null && _ovDetector.WindowCaptureActive); }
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
