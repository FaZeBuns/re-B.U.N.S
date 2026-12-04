using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ReBuns;

/// <summary>
/// Top-center, click-through, non-activating HUD notification toast.
/// Shows clean status text for 7 seconds whenever the user locks/unlocks or switches scenarios (F1-F6).
/// Excluded from screen capture (WDA_EXCLUDEFROMCAPTURE) so it never interferes with overlays or classifiers.
/// </summary>
public class ToastNotificationWindow : Window
{
    const int GWL_EXSTYLE = -20;
    const int WS_EX_TRANSPARENT = 0x00000020;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    readonly Border _pill;
    readonly Ellipse _dot;
    readonly TextBlock _titleText;
    readonly TextBlock _subText;
    readonly DispatcherTimer _hideTimer;

    public ToastNotificationWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;

        _dot = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };

        _titleText = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeights.ExtraBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };

        _subText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xC4, 0xE2)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_dot);
        row.Children.Add(_titleText);
        row.Children.Add(_subText);

        _pill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(232, 0x1E, 0x0D, 0x28)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)),
            BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(18, 9, 20, 9),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 3,
                Opacity = 0.65
            },
            Child = row
        };

        Content = _pill;

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            FadeOutAndHide();
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                try { SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE); } catch { }
            }
        };
    }

    public void ShowToast(string title, string subtitle, Color accentColor, System.Drawing.Rectangle? monitorBoundsPx = null)
    {
        if (!AppSettings.Instance.ShowHudNotifications) return;

        _hideTimer.Stop();
        BeginAnimation(OpacityProperty, null);

        var accentBrush = new SolidColorBrush(accentColor);
        _dot.Fill = accentBrush;
        _pill.BorderBrush = accentBrush;
        _titleText.Text = title;
        if (string.IsNullOrWhiteSpace(subtitle))
        {
            _subText.Text = "";
            _subText.Visibility = Visibility.Collapsed;
        }
        else
        {
            _subText.Text = subtitle;
            _subText.Visibility = Visibility.Visible;
        }

        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }

        UpdateLayout();
        PositionTopCenter(monitorBoundsPx);

        var fadeIn = new DoubleAnimation(Opacity, 1.0, TimeSpan.FromMilliseconds(150));
        BeginAnimation(OpacityProperty, fadeIn);

        _hideTimer.Interval = TimeSpan.FromSeconds(7);
        _hideTimer.Start();
    }

    void PositionTopCenter(System.Drawing.Rectangle? monitorBoundsPx)
    {
        try
        {
            double dpiX = 1.0, dpiY = 1.0;
            var src = PresentationSource.FromVisual(this);
            if (src?.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            System.Drawing.Rectangle bounds = monitorBoundsPx ?? System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                ?? new System.Drawing.Rectangle(0, 0, (int)(SystemParameters.PrimaryScreenWidth * dpiX), (int)(SystemParameters.PrimaryScreenHeight * dpiY));

            double monLeftDip = bounds.Left / dpiX;
            double monTopDip = bounds.Top / dpiY;
            double monWidthDip = bounds.Width / dpiX;

            double w = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
            Left = monLeftDip + (monWidthDip - w) / 2.0;
            Top = monTopDip + 16.0;
        }
        catch
        {
            double w = ActualWidth > 0 ? ActualWidth : 280;
            Left = (SystemParameters.PrimaryScreenWidth - w) / 2.0;
            Top = 16.0;
        }
    }

    void FadeOutAndHide()
    {
        var fadeOut = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(280));
        fadeOut.Completed += (_, _) =>
        {
            if (!_hideTimer.IsEnabled)
                Hide();
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }
}
