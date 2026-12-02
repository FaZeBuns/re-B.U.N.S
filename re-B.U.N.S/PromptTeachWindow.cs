using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Drw = System.Drawing;

namespace ReBuns;

/// <summary>
/// Full-screen borderless window placed exactly over the capture target, showing one frozen full-resolution frame.
/// The user drags a rectangle around a button prompt icon and picks which controller button it is.
/// </summary>
public sealed class PromptTeachWindow : Window
{
    static readonly PadTarget[] Buttons =
    {
        PadTarget.A, PadTarget.B, PadTarget.X, PadTarget.Y, PadTarget.LB, PadTarget.RB, PadTarget.LT, PadTarget.RT,
        PadTarget.LS, PadTarget.RS, PadTarget.Back, PadTarget.Start, PadTarget.DUp, PadTarget.DDown, PadTarget.DLeft, PadTarget.DRight,
        PadTarget.RStickDown, PadTarget.RStickRotate, PadTarget.RStickUpDown
    };

    sealed record Choice(PadTarget Target, string Name) { public override string ToString() => Name; }

    readonly Drw.Bitmap _frame;
    readonly Drw.Rectangle _targetRect;
    readonly Action<PadTarget, Drw.Bitmap> _onSave;
    readonly Canvas _canvas = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross };
    readonly Rectangle _sel = new()
    {
        Stroke = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)), StrokeThickness = 2,
        Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xF6, 0x87, 0xB3)), Visibility = Visibility.Collapsed,
        IsHitTestVisible = false
    };
    readonly TextBlock _hint;
    Border _picker;
    bool _dragging;
    Point _start;
    Drw.Rectangle _crop; // image pixels

    public PromptTeachWindow(Drw.Bitmap frame, Drw.Rectangle targetRect, ControllerType type, Action<PadTarget, Drw.Bitmap> onSave)
    {
        _frame = frame; _targetRect = targetRect; _onSave = onSave;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000; Width = 100; Height = 100;
        Background = Brushes.Black;

        var grid = new Grid();
        grid.Children.Add(new System.Windows.Controls.Image { Source = ToSource(frame), Stretch = Stretch.Fill });
        grid.Children.Add(_canvas);
        _canvas.Children.Add(_sel);

        _hint = new TextBlock
        {
            Text = "Drag a rectangle around the button prompt icon   ·   Esc = cancel",
            Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center
        };
        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1E, 0x0E, 0x26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Child = _hint
        });
        Content = grid;

        BuildPicker(type);

        SourceInitialized += (_, _) => PlaceOverTarget();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => _frame.Dispose();
    }

    void PlaceOverTarget()
    {
        IntPtr h = new WindowInteropHelper(this).Handle;
        uint before = OvNative.GetDpiForWindow(h);
        OvNative.SetTopmostPx(h, _targetRect);
        if (OvNative.GetDpiForWindow(h) != before) OvNative.SetTopmostPx(h, _targetRect); // undo WM_DPICHANGED resize
    }

    static BitmapSource ToSource(Drw.Bitmap bmp)
    {
        var d = bmp.LockBits(new Drw.Rectangle(0, 0, bmp.Width, bmp.Height), Drw.Imaging.ImageLockMode.ReadOnly, Drw.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            var src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * bmp.Height, d.Stride);
            src.Freeze();
            return src;
        }
        finally { bmp.UnlockBits(d); }
    }

    // DIP -> frame pixel conversion (the image is stretched over the whole canvas)
    double SX => _frame.Width / Math.Max(1, _canvas.ActualWidth);
    double SY => _frame.Height / Math.Max(1, _canvas.ActualHeight);

    void OnDown(object s, MouseButtonEventArgs e)
    {
        HidePicker();
        _start = e.GetPosition(_canvas);
        _dragging = true;
        _canvas.CaptureMouse();
        _sel.Visibility = Visibility.Visible;
        UpdateSel(_start);
    }

    void OnMove(object s, MouseEventArgs e)
    {
        if (_dragging) UpdateSel(e.GetPosition(_canvas));
    }

    void UpdateSel(Point p)
    {
        double x = Math.Min(_start.X, p.X), y = Math.Min(_start.Y, p.Y);
        Canvas.SetLeft(_sel, x); Canvas.SetTop(_sel, y);
        _sel.Width = Math.Abs(p.X - _start.X); _sel.Height = Math.Abs(p.Y - _start.Y);
    }

    void OnUp(object s, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _canvas.ReleaseMouseCapture();
        var p = e.GetPosition(_canvas);
        int x0 = (int)Math.Round(Math.Min(_start.X, p.X) * SX), y0 = (int)Math.Round(Math.Min(_start.Y, p.Y) * SY);
        int x1 = (int)Math.Round(Math.Max(_start.X, p.X) * SX), y1 = (int)Math.Round(Math.Max(_start.Y, p.Y) * SY);
        x0 = Math.Clamp(x0, 0, _frame.Width); x1 = Math.Clamp(x1, 0, _frame.Width);
        y0 = Math.Clamp(y0, 0, _frame.Height); y1 = Math.Clamp(y1, 0, _frame.Height);
        if (x1 - x0 < 8 || y1 - y0 < 8)
        {
            _sel.Visibility = Visibility.Collapsed;
            _hint.Text = "Selection too small (minimum 8 × 8 px) — drag a rectangle around the icon   ·   Esc = cancel";
            return;
        }
        _crop = new Drw.Rectangle(x0, y0, x1 - x0, y1 - y0);
        _hint.Text = $"Selected {_crop.Width} × {_crop.Height} px — pick the button and Save   ·   drag again to redo";
        ShowPicker(p);
    }

    ComboBox _combo;

    void BuildPicker(ControllerType type)
    {
        _combo = new ComboBox
        {
            ItemsSource = Buttons.Select(t => new Choice(t, ControllerNames.ButtonName(t, type))).ToList(),
            SelectedIndex = 0, MinWidth = 150, Margin = new Thickness(0, 4, 0, 8)
        };
        var save = new Button { Content = "Save", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4) };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(save);
        row.Children.Add(cancel);
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Which controller button is this?", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold });
        body.Children.Add(_combo);
        body.Children.Add(row);
        _picker = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x14, 0x35)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = body, Visibility = Visibility.Collapsed
        };
        _picker.MouseLeftButtonDown += (_, e) => e.Handled = true; // don't start a new selection when clicking the picker
        _canvas.Children.Add(_picker);
    }

    void ShowPicker(Point near)
    {
        _picker.Visibility = Visibility.Visible;
        _picker.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _picker.DesiredSize.Width, h = _picker.DesiredSize.Height;
        double x = Math.Clamp(near.X + 12, 0, Math.Max(0, _canvas.ActualWidth - w));
        double y = Math.Clamp(near.Y + 12, 0, Math.Max(0, _canvas.ActualHeight - h));
        Canvas.SetLeft(_picker, x); Canvas.SetTop(_picker, y);
    }

    void HidePicker() => _picker.Visibility = Visibility.Collapsed;

    void Save()
    {
        if (_combo.SelectedItem is not Choice c || _crop.Width < 8 || _crop.Height < 8) return;
        try
        {
            using var crop = _frame.Clone(_crop, _frame.PixelFormat); // full-resolution crop
            _onSave(c.Target, crop);
        }
        catch (Exception ex) { PromptLog.Write("Saving taught icon failed", ex); }
        Close();
    }
}
