using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ReBuns;

/// <summary>
/// macOS port of the Windows teach window: a borderless window over the game display showing one frozen
/// full-resolution frame. Drag a rectangle around a button prompt icon and pick which controller button it is.
/// </summary>
public sealed class MacPromptTeachWindow : Window
{
    static readonly PadTarget[] Buttons =
    {
        PadTarget.A, PadTarget.B, PadTarget.X, PadTarget.Y, PadTarget.LB, PadTarget.RB, PadTarget.LT, PadTarget.RT,
        PadTarget.LS, PadTarget.RS, PadTarget.Back, PadTarget.Start, PadTarget.DUp, PadTarget.DDown, PadTarget.DLeft, PadTarget.DRight,
        PadTarget.RStickDown, PadTarget.RStickRotate, PadTarget.RStickUpDown
    };

    sealed record Choice(PadTarget Target, string Name) { public override string ToString() => Name; }

    readonly byte[] _frame;
    readonly int _fw, _fh, _display;
    readonly Action<PadTarget, byte[], int, int> _onSave;
    readonly Canvas _canvas = new() { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Cross) };
    readonly Rectangle _sel = new()
    {
        Stroke = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)), StrokeThickness = 2,
        Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xF6, 0x87, 0xB3)), IsVisible = false, IsHitTestVisible = false
    };
    readonly TextBlock _hint;
    Border _picker;
    ComboBox _combo;
    bool _dragging;
    Point _start;
    System.Drawing.Rectangle _crop; // frame pixels

    public MacPromptTeachWindow(byte[] bgra, int w, int h, int display, ControllerType type, Action<PadTarget, byte[], int, int> onSave)
    {
        _frame = bgra; _fw = w; _fh = h; _display = display; _onSave = onSave;
        SystemDecorations = SystemDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        Background = Brushes.Black;
        if (MacScreen.DisplayPoints(display, out double x, out double y, out double pw, out double ph, out _))
        { Position = new PixelPoint((int)x, (int)y); Width = pw; Height = ph; }

        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            for (int row = 0; row < h; row++)
                System.Runtime.InteropServices.Marshal.Copy(bgra, row * w * 4, fb.Address + row * fb.RowBytes, w * 4);
        }

        var grid = new Grid();
        grid.Children.Add(new Image { Source = bmp, Stretch = Stretch.Fill });
        grid.Children.Add(_canvas);
        _canvas.Children.Add(_sel);
        _hint = new TextBlock
        {
            Text = "Drag a rectangle around the button prompt icon   ·   Esc = cancel",
            Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center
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

        KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        _canvas.PointerPressed += OnDown;
        _canvas.PointerMoved += OnMove;
        _canvas.PointerReleased += OnUp;
        Opened += (_, _) => { PlaceOverDisplay(); Activate(); Focus(); };
    }

    /// <summary>Exactly over the game display, above fullscreen apps (Cocoa frame, bottom-left origin).</summary>
    void PlaceOverDisplay()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var h = TryGetPlatformHandle();
            if (h == null || h.Handle == IntPtr.Zero) return;
            IntPtr win = string.Equals(h.HandleDescriptor, "NSWindow", StringComparison.OrdinalIgnoreCase) ? h.Handle : ObjC.SendPtr(h.Handle, ObjC.Sel("window"));
            if (win == IntPtr.Zero) return;
            ObjC.SendNInt(win, ObjC.Sel("setLevel:"), 1001);
            ObjC.SendNUInt(win, ObjC.Sel("setCollectionBehavior:"), (nuint)(1 | 16 | 256));
            if (MacScreen.DisplayPoints(_display, out double x, out double y, out double w, out double ph, out _) &&
                MacScreen.DisplayPoints(0, out _, out _, out _, out double mainH, out _))
                ObjC.SendRectBool(win, ObjC.Sel("setFrame:display:"), new ObjC.NSRect { X = x, Y = mainH - (y + ph), W = w, H = ph }, true);
        }
        catch (Exception ex) { PromptLog.Write("Teach window placement failed", ex); }
    }

    double SX => _fw / Math.Max(1, _canvas.Bounds.Width);
    double SY => _fh / Math.Max(1, _canvas.Bounds.Height);

    void OnDown(object s, PointerPressedEventArgs e)
    {
        if (_picker.IsVisible && _picker.Bounds.Contains(e.GetPosition(_canvas))) return; // clicks on the picker
        _picker.IsVisible = false;
        _start = e.GetPosition(_canvas);
        _dragging = true;
        e.Pointer.Capture(_canvas);
        _sel.IsVisible = true;
        UpdateSel(_start);
    }

    void OnMove(object s, PointerEventArgs e) { if (_dragging) UpdateSel(e.GetPosition(_canvas)); }

    void UpdateSel(Point p)
    {
        Canvas.SetLeft(_sel, Math.Min(_start.X, p.X)); Canvas.SetTop(_sel, Math.Min(_start.Y, p.Y));
        _sel.Width = Math.Abs(p.X - _start.X); _sel.Height = Math.Abs(p.Y - _start.Y);
    }

    void OnUp(object s, PointerReleasedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        var p = e.GetPosition(_canvas);
        int x0 = (int)Math.Round(Math.Min(_start.X, p.X) * SX), y0 = (int)Math.Round(Math.Min(_start.Y, p.Y) * SY);
        int x1 = (int)Math.Round(Math.Max(_start.X, p.X) * SX), y1 = (int)Math.Round(Math.Max(_start.Y, p.Y) * SY);
        x0 = Math.Clamp(x0, 0, _fw); x1 = Math.Clamp(x1, 0, _fw);
        y0 = Math.Clamp(y0, 0, _fh); y1 = Math.Clamp(y1, 0, _fh);
        if (x1 - x0 < 8 || y1 - y0 < 8)
        {
            _sel.IsVisible = false;
            _hint.Text = "Selection too small (minimum 8 × 8 px) — drag a rectangle around the icon   ·   Esc = cancel";
            return;
        }
        _crop = new System.Drawing.Rectangle(x0, y0, x1 - x0, y1 - y0);
        _hint.Text = $"Selected {_crop.Width} × {_crop.Height} px — pick the button and Save   ·   drag again to redo";
        ShowPicker(p);
    }

    void BuildPicker(ControllerType type)
    {
        _combo = new ComboBox
        {
            ItemsSource = Buttons.Select(t => new Choice(t, ControllerNames.ButtonName(t, type))).ToList(),
            SelectedIndex = 0, MinWidth = 150, Margin = new Thickness(0, 4, 0, 8)
        };
        var save = new Button { Content = "Save", Padding = new Thickness(14, 4), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4) };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(save); row.Children.Add(cancel);
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Which controller button is this?", Foreground = Brushes.White, FontWeight = FontWeight.SemiBold });
        body.Children.Add(_combo);
        body.Children.Add(row);
        _picker = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x14, 0x35)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = body, IsVisible = false
        };
        _canvas.Children.Add(_picker);
    }

    void ShowPicker(Point near)
    {
        _picker.IsVisible = true;
        _picker.Measure(Size.Infinity);
        double w = _picker.DesiredSize.Width, h = _picker.DesiredSize.Height;
        Canvas.SetLeft(_picker, Math.Clamp(near.X + 12, 0, Math.Max(0, _canvas.Bounds.Width - w)));
        Canvas.SetTop(_picker, Math.Clamp(near.Y + 12, 0, Math.Max(0, _canvas.Bounds.Height - h)));
    }

    void Save()
    {
        if (_combo.SelectedItem is not Choice c || _crop.Width < 8 || _crop.Height < 8) return;
        try
        {
            var crop = new byte[_crop.Width * _crop.Height * 4]; // full-resolution crop
            for (int row = 0; row < _crop.Height; row++)
                Buffer.BlockCopy(_frame, ((_crop.Y + row) * _fw + _crop.X) * 4, crop, row * _crop.Width * 4, _crop.Width * 4);
            for (int i = 3; i < crop.Length; i += 4) crop[i] = 255; // opaque, like a Windows teach crop
            _onSave(c.Target, crop, _crop.Width, _crop.Height);
        }
        catch (Exception ex) { PromptLog.Write("Saving taught icon failed", ex); }
        Close();
    }
}
