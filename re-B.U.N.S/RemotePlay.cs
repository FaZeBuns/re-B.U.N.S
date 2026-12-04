using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReBuns;

/// <summary>
/// PS Remote Play through chiaki-ng (open-source PS4/PS5 remote play client; Sony's own app ignores virtual
/// controllers). First use: downloads the official portable Windows build from github.com/chiaki-ng/chiaki-ng
/// (after asking), checks it against the SHA-256 GitHub publishes for that file, and unpacks it to
/// %LOCALAPPDATA%\re-B.U.N.S\chiaki-ng. Then it starts chiaki-ng and keeps its window borderless and fullscreen on
/// the chosen monitor; the mouse lock and the prompt overlay use that window.
/// </summary>
public static class RemotePlay
{
    const string Repo = "chiaki-ng/chiaki-ng"; // the project's official GitHub (it moved from streetpea/chiaki-ng)
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "re-B.U.N.S", "chiaki-ng");

    static Process _proc;
    static DispatcherTimer _watch;
    static IntPtr _hwnd;
    /// <summary>The chiaki-ng window being kept fullscreen (zero when not running). Safe to read from any thread.</summary>
    public static IntPtr Handle => _hwnd;
    public static System.Drawing.Rectangle? MonitorBounds { get; private set; }
    public static event Action Changed;

    // ---------------- finding / installing ----------------

    /// <summary>chiaki-ng's exe: our own copy first, then a normal install.</summary>
    public static string FindExe()
    {
        IEnumerable<string> roots = new[]
        {
            InstallDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "chiaki-ng"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "chiaki-ng"),
        };
        foreach (var r in roots.Where(Directory.Exists))
        {
            var exes = Directory.GetFiles(r, "*.exe", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f).StartsWith("chiaki", StringComparison.OrdinalIgnoreCase)).ToList();
            var pick = exes.FirstOrDefault(f => Path.GetFileName(f).Equals("chiaki.exe", StringComparison.OrdinalIgnoreCase))
                       ?? exes.FirstOrDefault(f => Path.GetFileName(f).Equals("chiaki-ng.exe", StringComparison.OrdinalIgnoreCase))
                       ?? exes.FirstOrDefault();
            if (pick != null) return pick;
        }
        return null;
    }

    public record Asset(string Tag, string Name, string Url, long Size, string Sha256);

    /// <summary>A GitHub client with no token (the user's GitHub token is only for re-B.U.N.S updates).</summary>
    static HttpClient Client(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("re-B.U.N.S", Updater.CurrentVersion.ToString()));
        return http;
    }

    /// <summary>The latest release's portable Windows zip for this PC (x64 / arm64) and its published SHA-256.</summary>
    public static async Task<Asset> LatestPortableAsync()
    {
        using var http = Client(TimeSpan.FromSeconds(20));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
        string tag = doc.RootElement.GetProperty("tag_name").GetString();
        string arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win_arm64" : "win_x64";
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            if (!name.Contains(arch, StringComparison.OrdinalIgnoreCase) || !name.Contains("portable", StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            string digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            string sha = digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null;
            return new Asset(tag, name, a.GetProperty("browser_download_url").GetString(), a.GetProperty("size").GetInt64(), sha);
        }
        throw new InvalidOperationException($"chiaki-ng {tag} has no portable Windows ({arch}) download.");
    }

    /// <summary>Downloads, verifies (SHA-256 must match GitHub's) and unpacks; returns chiaki-ng's exe.</summary>
    public static async Task<string> InstallAsync(Asset asset, IProgress<double> progress, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(asset.Sha256))
            throw new InvalidOperationException("GitHub didn't publish a checksum for this download, so it can't be verified. Install chiaki-ng yourself from its GitHub page instead.");
        if (!asset.Url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected download address: " + asset.Url);

        string tmpDir = Path.Combine(Path.GetTempPath(), "re-BUNS-chiaki-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        string zip = Path.Combine(tmpDir, asset.Name);
        try
        {
            using (var http = Client(TimeSpan.FromMinutes(30)))
            using (var resp = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? asset.Size;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zip);
                var buf = new byte[1 << 16]; long done = 0; int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    progress?.Report(total > 0 ? Math.Min(0.95, 0.95 * done / total) : 0);
                }
            }

            string got;
            await using (var f = File.OpenRead(zip)) got = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
            if (got != asset.Sha256)
                throw new InvalidDataException("The download doesn't match the checksum GitHub publishes for it, so it was deleted and nothing was installed.");

            string unpack = Path.Combine(tmpDir, "unpacked");
            ZipFile.ExtractToDirectory(zip, unpack);
            if (Directory.Exists(InstallDir)) Directory.Delete(InstallDir, true);
            Directory.CreateDirectory(Path.GetDirectoryName(InstallDir)!);
            Directory.Move(unpack, InstallDir);
            File.WriteAllText(Path.Combine(InstallDir, "re-BUNS-installed.txt"), $"{asset.Name}\n{asset.Tag}\nsha256 {asset.Sha256}\n{asset.Url}\n");
            progress?.Report(1);
            return FindExe() ?? throw new FileNotFoundException("chiaki-ng was unpacked, but its program file wasn't found in it.");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    // ---------------- launching / placing ----------------

    /// <summary>Starts chiaki-ng (or brings it forward) and keeps its main window fullscreen on <paramref name="screen"/>.</summary>
    public static void Launch(string exe, System.Windows.Forms.Screen screen)
    {
        _screen = screen;
        if (_proc == null || _proc.HasExited)
        {
            _proc = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
            Perf.Boost(_proc);
            _hwnd = IntPtr.Zero;
        }
        _watch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
        _watch.Start();
        Tick();
        if (_hwnd != IntPtr.Zero) SetForegroundWindow(_hwnd);
    }

    public static void MoveTo(System.Windows.Forms.Screen screen)
    {
        _screen = screen;
        if (_hwnd != IntPtr.Zero) Place(_hwnd);
    }

    static System.Windows.Forms.Screen _screen;

    /// <summary>Every half second: find chiaki-ng's main window and keep it borderless on the monitor (it may recreate it).</summary>
    static void Tick()
    {
        if (_proc == null || _proc.HasExited)
        {
            _watch?.Stop();
            if (_hwnd != IntPtr.Zero || MonitorBounds != null) { _hwnd = IntPtr.Zero; MonitorBounds = null; Changed?.Invoke(); }
            return;
        }
        var main = MainWindowOf((uint)_proc.Id);
        if (main == IntPtr.Zero) return;
        bool fresh = main != _hwnd;
        _hwnd = main;
        if (fresh || !IsPlaced(main)) Place(main);
    }

    /// <summary>The biggest visible, unowned top-level window of the process (dialogs are owned, so they're left alone).</summary>
    static IntPtr MainWindowOf(uint pid)
    {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p != pid || !IsWindowVisible(h) || GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;
            if (!GetWindowRect(h, out var r)) return true;
            long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea && area > 200 * 150) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    static bool IsPlaced(IntPtr h)
    {
        var b = _screen.Bounds;
        long style = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
        return GetWindowRect(h, out var r) && r.Left == b.Left && r.Top == b.Top && r.Right == b.Right && r.Bottom == b.Bottom &&
               (style & (WS_CAPTION | WS_THICKFRAME)) == 0;
    }

    /// <summary>Borderless, exactly the monitor (physical pixels): Windows treats it like a fullscreen game.</summary>
    static void Place(IntPtr h)
    {
        var b = _screen.Bounds;
        if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
        long style = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_MAXIMIZE);
        SetWindowLongPtr(h, GWL_STYLE, new IntPtr(style));
        SetWindowPos(h, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        MonitorBounds = b;
        Changed?.Invoke();
    }

    const int GWL_STYLE = -16; const uint GW_OWNER = 4;
    const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MAXIMIZE = 0x01000000;
    const uint SWP_NOZORDER = 0x0004, SWP_FRAMECHANGED = 0x0020, SWP_SHOWWINDOW = 0x0040; const int SW_RESTORE = 9;
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc fn, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

/// <summary>Small "Downloading chiaki-ng…" window with a progress bar and Cancel.</summary>
sealed class InstallProgressWindow : Window
{
    readonly ProgressBar _bar = new() { Height = 14, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 10, 0, 10) };
    readonly TextBlock _text = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    public CancellationTokenSource Cancel { get; } = new();

    public InstallProgressWindow(string what)
    {
        Title = "re-B.U.N.S — Setting up PS Remote Play";
        Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        Background = new LinearGradientBrush(Color.FromRgb(0x72, 0x38, 0x6C), Color.FromRgb(0x22, 0x10, 0x2C), 65);
        Foreground = Brushes.White; _text.Foreground = Brushes.White; _text.Text = what;
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(16, 5, 16, 5), HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true };
        cancel.Click += (_, _) => { Cancel.Cancel(); cancel.IsEnabled = false; _text.Text = "Cancelling…"; };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(_text); panel.Children.Add(_bar); panel.Children.Add(cancel);
        Content = panel;
        Closing += (_, _) => Cancel.Cancel();
    }

    public void Report(double v, string text) { _bar.Value = v; if (text != null) _text.Text = text; }
}
