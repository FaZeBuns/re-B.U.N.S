using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ReBuns;

/// <summary>
/// Vector keyboard / mouse icons for the button-prompt overlay: a keycap for keys, a mouse with the pressed
/// button highlighted for mouse buttons and the wheel. Drawn in WPF (no image assets), sized to the prompt.
/// </summary>
public static class KeyIcons
{
    static readonly Brush CapTop = Frozen(new LinearGradientBrush(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xDD, 0xD3, 0xE6), 90));
    static readonly Brush CapSide = Frozen(new SolidColorBrush(Color.FromRgb(0x8E, 0x7C, 0x9C)));
    static readonly Brush CapEdge = Frozen(new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E)));
    static readonly Brush Ink = Frozen(new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E)));
    static readonly Brush Accent = Frozen(new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)));
    static readonly Brush MouseBody = Frozen(new LinearGradientBrush(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xD6, 0xCC, 0xE0), 90));
    static readonly Brush Amber = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57)));
    static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x00, 0x00, 0x00)));
    static readonly FontFamily Font = new("Segoe UI");
    static Brush Frozen(Brush b) { b.Freeze(); return b; }

    static bool IsMouse(string input) => input is "Mouse1" or "Mouse2" or "Mouse3" or "Mouse4" or "Mouse5" or "WheelUp" or "WheelDown";

    /// <summary>Short keycap text (the overlay is small).</summary>
    public static string CapText(string input) => input switch
    {
        "LShiftKey" or "RShiftKey" or "ShiftKey" => "Shift",
        "LControlKey" or "RControlKey" or "ControlKey" => "Ctrl",
        "LMenu" or "RMenu" or "Menu" => "Alt",
        "Return" => "Enter",
        "Back" => "Bksp",
        "Escape" => "Esc",
        "Capital" => "Caps",
        "Space" => "Space",
        "Tab" => "Tab",
        "LWin" or "RWin" => "Win",
        "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
        "Delete" => "Del", "Insert" => "Ins", "PageUp" => "PgUp", "Next" => "PgDn",
        _ => InputNames.Pretty(input)
    };

    /// <summary>
    /// Icons for up to two inputs side by side ("/" between them), height <paramref name="h"/> DIP.
    /// Width/Height are set explicitly so the overlay can centre and move it.
    /// </summary>
    public static FrameworkElement Build(IReadOnlyList<string> inputs, double h, bool unmapped, double pixelsPerDip)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        double width = 0;
        if (unmapped || inputs.Count == 0)
        {
            var q = Keycap("?", h, pixelsPerDip, Amber);
            row.Children.Add(q); width += q.Width;
        }
        else
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                if (i > 0)
                {
                    // "or" slash: white stroke over a dark outline so it reads on any background
                    double sw = h * 0.4;
                    var sep = new Canvas { Width = sw, Height = h };
                    sep.Children.Add(new Line { X1 = sw * 0.68, Y1 = h * 0.2, X2 = sw * 0.32, Y2 = h * 0.8, Stroke = CapEdge, StrokeThickness = Math.Max(3, h * 0.13), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    sep.Children.Add(new Line { X1 = sw * 0.68, Y1 = h * 0.2, X2 = sw * 0.32, Y2 = h * 0.8, Stroke = Brushes.White, StrokeThickness = Math.Max(1.5, h * 0.06), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    row.Children.Add(sep); width += sep.Width;
                }
                var el = IsMouse(inputs[i]) ? MouseIcon(inputs[i], h) : Keycap(CapText(inputs[i]), h, pixelsPerDip, null);
                row.Children.Add(el); width += el.Width;
            }
        }
        row.Width = width; row.Height = h;
        return row;
    }

    /// <summary>Raised keycap: dark edge, darker "side" under a light top face, key text in dark ink.</summary>
    static FrameworkElement Keycap(string text, double h, double ppd, Brush faceOverride)
    {
        double font = text.Length <= 2 ? h * 0.5 : h * 0.36;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), font, Ink, ppd);
        double w = Math.Max(h * 0.95, ft.Width + h * 0.55);
        double r = Math.Max(3, h * 0.18), side = Math.Max(2, h * 0.12);
        var g = new Grid { Width = w, Height = h };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = Shadow, Margin = new Thickness(0.5, 1.5, -0.5, -1) }); // drop shadow
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = CapSide, BorderBrush = CapEdge, BorderThickness = new Thickness(1.2) });
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Math.Max(2, r - 1)), Background = faceOverride ?? CapTop,
            Margin = new Thickness(1.2, 1.2, 1.2, side + 1.2),
            Child = new TextBlock
            {
                Text = text, FontFamily = Font, FontWeight = FontWeights.Bold, FontSize = font, Foreground = Ink,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
        return g;
    }

    /// <summary>Mouse outline with the used button (or wheel) highlighted; wheel up/down add an arrow, side buttons a tab.</summary>
    static FrameworkElement MouseIcon(string input, double h, double widthRatio = 0.68)
    {
        double w = h * widthRatio, pad = Math.Max(1, h * 0.04);
        double bw = w - 2 * pad, bh = h - 2 * pad;
        var c = new Canvas { Width = w, Height = h };
        var body = new RectangleGeometry(new Rect(pad, pad, bw, bh), bw * 0.48, bh * 0.36);
        double split = pad + bh * 0.44; // bottom of the buttons
        c.Children.Add(new Path { Data = body, Fill = Shadow, RenderTransform = new TranslateTransform(0.5, 1.5) });
        c.Children.Add(new Path { Data = body, Fill = MouseBody });

        Geometry Clip(Rect rc) => new CombinedGeometry(GeometryCombineMode.Intersect, body, new RectangleGeometry(rc));
        if (input == "Mouse1") c.Children.Add(new Path { Data = Clip(new Rect(pad, pad, bw / 2, split - pad)), Fill = Accent });
        if (input == "Mouse2") c.Children.Add(new Path { Data = Clip(new Rect(pad + bw / 2, pad, bw / 2, split - pad)), Fill = Accent });

        // seams: centre line between the buttons, line under the buttons
        double stroke = Math.Max(1, h * 0.05);
        c.Children.Add(new Line { X1 = w / 2, Y1 = pad, X2 = w / 2, Y2 = split, Stroke = CapEdge, StrokeThickness = stroke });
        c.Children.Add(new Path { Data = Clip(new Rect(pad, split - stroke / 2, bw, stroke)), Fill = CapEdge });

        // wheel
        double ww = Math.Max(2.5, bw * 0.2), wh = bh * 0.2;
        bool wheel = input is "Mouse3" or "WheelUp" or "WheelDown";
        var wheelRect = new Rectangle
        {
            Width = ww, Height = wh, RadiusX = ww / 2, RadiusY = ww / 2,
            Fill = wheel ? Accent : MouseBody, Stroke = CapEdge, StrokeThickness = Math.Max(0.8, stroke * 0.8)
        };
        Canvas.SetLeft(wheelRect, w / 2 - ww / 2); Canvas.SetTop(wheelRect, pad + bh * 0.12);
        c.Children.Add(wheelRect);

        if (input is "WheelUp" or "WheelDown")
        {
            // arrow in the palm area
            double ax = w / 2, ay = pad + bh * 0.7, s = bw * 0.26;
            bool up = input == "WheelUp";
            var tri = new Polygon
            {
                Points = up
                    ? new PointCollection { new(ax - s, ay + s * 0.55), new(ax + s, ay + s * 0.55), new(ax, ay - s * 0.6) }
                    : new PointCollection { new(ax - s, ay - s * 0.55), new(ax + s, ay - s * 0.55), new(ax, ay + s * 0.6) },
                Fill = Accent, Stroke = CapEdge, StrokeThickness = Math.Max(0.8, stroke * 0.8)
            };
            c.Children.Add(tri);
        }
        if (input is "Mouse4" or "Mouse5")
        {
            // side-button tab on the left edge + its number in the palm
            double tw = Math.Max(2.5, bw * 0.16), th = bh * 0.16;
            var tab = new Rectangle { Width = tw, Height = th, RadiusX = 1, RadiusY = 1, Fill = Accent, Stroke = CapEdge, StrokeThickness = 0.8 };
            Canvas.SetLeft(tab, pad - tw * 0.35); Canvas.SetTop(tab, pad + bh * (input == "Mouse4" ? 0.6 : 0.45));
            c.Children.Add(tab);
            var num = new TextBlock { Text = input == "Mouse4" ? "4" : "5", FontFamily = Font, FontWeight = FontWeights.Bold, FontSize = h * 0.3, Foreground = Ink };
            num.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(num, w / 2 - num.DesiredSize.Width / 2); Canvas.SetTop(num, pad + bh * 0.52);
            c.Children.Add(num);
        }
        // outline on top
        c.Children.Add(new Path { Data = body, Stroke = CapEdge, StrokeThickness = Math.Max(1.1, stroke) });
        return c;
    }
}
