using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ReBuns;

/// <summary>
/// Xbox Cloud Gaming (play.xbox) in its own window: borderless and covering the chosen monitor exactly (Windows 11
/// treats a window like that as fullscreen: no taskbar, the same fast path as a borderless game), F11 to a normal
/// window and back. The sign-in is kept in %APPDATA%\re-B.U.N.S\Browser. While it's open the mouse lock and the
/// prompt overlay use this window.
/// </summary>
public sealed class PlayWindow : Window
{
    public const string Url = "https://www.xbox.com/play";

    static PlayWindow _current;
    static IntPtr _hwnd;
    /// <summary>The open play window's handle (zero when closed). Safe to read from any thread.</summary>
    public static IntPtr Handle => _hwnd;
    public static PlayWindow Current => _current;

    /// <summary>Physical-pixel bounds of the monitor the window is on (for the mouse lock).</summary>
    public System.Drawing.Rectangle MonitorBounds { get; private set; }
    public bool IsFullscreen { get; private set; } = true;

    readonly WebView2 _web;
    System.Windows.Forms.Screen _screen;
    public event Action MonitorChanged;

    public static string UserDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "re-B.U.N.S", "Browser");

    /// <summary>Opens the window (or brings the open one forward, moved to <paramref name="screen"/>).</summary>
    public static PlayWindow Open(System.Windows.Forms.Screen screen)
    {
        if (_current != null)
        {
            _current.MoveTo(screen);
            if (_current.WindowState == WindowState.Minimized) _current.WindowState = WindowState.Normal;
            _current.Activate();
            return _current;
        }
        var w = new PlayWindow(screen);
        w.Show();
        return w;
    }

    PlayWindow(System.Windows.Forms.Screen screen)
    {
        _screen = screen;
        Title = "re-B.U.N.S — Xbox Cloud Gaming";
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/re-B.U.N.S.ico"));
        Background = Brushes.Black;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = true;

        Directory.CreateDirectory(UserDataFolder);
        _web = new WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.Black,
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = UserDataFolder },
        };
        _web.CoreWebView2InitializationCompleted += (_, e) =>
        {
            if (!e.IsSuccess)
            {
                MessageBox.Show(this, "The browser couldn't start: " + e.InitializationException?.Message +
                    "\n\nInstall or repair the Microsoft Edge WebView2 Runtime and try again.", "re-B.U.N.S", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }
            var s = _web.CoreWebView2.Settings;
            s.AreBrowserAcceleratorKeysEnabled = false; // F5 / Ctrl+R / Ctrl+zoom must not reload or zoom the game
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.AreDefaultContextMenusEnabled = false;
            // the page's own "fullscreen" button: the window already is; just keep the video filling it
            _web.CoreWebView2.ContainsFullScreenElementChanged += (_, _) => { if (!IsFullscreen) SetFullscreen(true); };
            // links that open new windows (sign-in pop-ups) stay in this window
            _web.CoreWebView2.NewWindowRequested += (_, a) => { a.Handled = true; _web.CoreWebView2.Navigate(a.Uri); };
        };
        _web.Source = new Uri(Url);
        Content = _web;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11) { SetFullscreen(!IsFullscreen); e.Handled = true; }
        };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            PlaceOnScreen();
        };
        Closed += (_, _) =>
        {
            _hwnd = IntPtr.Zero;
            _current = null;
            try { _web.Dispose(); } catch { }
            MonitorChanged?.Invoke();
        };
        _current = this;
    }

    public void MoveTo(System.Windows.Forms.Screen screen)
    {
        _screen = screen;
        PlaceOnScreen();
    }

    public void SetFullscreen(bool on)
    {
        IsFullscreen = on;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        PlaceOnScreen();
    }

    /// <summary>Fullscreen: exactly the monitor (physical pixels). Windowed: 1280x720 (or smaller) centred on it.</summary>
    void PlaceOnScreen()
    {
        if (_hwnd == IntPtr.Zero) return;
        var b = _screen.Bounds;
        MonitorBounds = b;
        WindowState = WindowState.Normal;
        int x = b.Left, y = b.Top, w = b.Width, h = b.Height;
        if (!IsFullscreen)
        {
            double scale = GetDpiForWindow(_hwnd) / 96.0;
            w = Math.Min((int)(1280 * scale), b.Width - 80);
            h = Math.Min((int)(760 * scale), b.Height - 80);
            x = b.Left + (b.Width - w) / 2;
            y = b.Top + (b.Height - h) / 2;
        }
        SetWindowPos(_hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        MonitorChanged?.Invoke();
    }

    const uint SWP_NOZORDER = 0x0004, SWP_FRAMECHANGED = 0x0020, SWP_SHOWWINDOW = 0x0040;
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    /// <summary>"1: 2560×1440 (main)" style names for the monitor picker.</summary>
    public static string ScreenLabel(System.Windows.Forms.Screen s, int i) =>
        $"Monitor {i + 1}:  {s.Bounds.Width}×{s.Bounds.Height}{(s.Primary ? "  (main)" : "")}";

    /// <summary>The saved monitor (by device name), else the main one.</summary>
    public static System.Windows.Forms.Screen SavedScreen()
    {
        var all = System.Windows.Forms.Screen.AllScreens;
        var name = AppSettings.Instance.PlayMonitorDevice;
        return all.FirstOrDefault(s => string.Equals(s.DeviceName, name, StringComparison.OrdinalIgnoreCase))
               ?? System.Windows.Forms.Screen.PrimaryScreen ?? all[0];
    }
}
