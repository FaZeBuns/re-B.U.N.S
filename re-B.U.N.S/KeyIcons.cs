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
    static readonly Brush LightCapTop = Frozen(new LinearGradientBrush(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xDD, 0xD3, 0xE6), 90));
    static readonly Brush LightCapSide = Frozen(new SolidColorBrush(Color.FromRgb(0x8E, 0x7C, 0x9C)));
    static readonly Brush LightCapEdge = Frozen(new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E)));
    static readonly Brush LightInk = Frozen(new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E)));
    static readonly Brush LightAccent = Frozen(new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)));
    static readonly Brush LightMouseBody = Frozen(new LinearGradientBrush(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xD6, 0xCC, 0xE0), 90));
    static readonly Brush Amber = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57)));
    static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x00, 0x00, 0x00)));
    static FontFamily Font { get { try { return new FontFamily(AppSettings.Instance.LabelFont); } catch { return new FontFamily("Segoe UI"); } } }

    sealed record Pal(Brush Face, Brush Ink, Brush Side, Brush Edge, Brush Accent, Brush Mouse);
    static readonly Dictionary<string, Pal> Pals = new();
    static Pal _pal;
    /// <summary>Colours for the chosen label theme (keycaps, mouse icons, arrows). Re-read at the start of every Build.</summary>
    static Pal Theme()
    {
        string name = AppSettings.Instance.LabelTheme ?? "Light";
        if (Pals.TryGetValue(name, out var cached)) return cached;
        static Color C(string c) => (Color)ColorConverter.ConvertFromString(c);
        static Brush G(string a, string b) => Frozen(new LinearGradientBrush(C(a), C(b), 90));
        static Brush S(string c) => Frozen(new SolidColorBrush(C(c)));
        Pal p = name switch
        {
            "Dark" => new(G("#3A3A46", "#25252E"), S("#F2EEF6"), S("#14141A"), S("#0A0A10"), S("#F687B3"), G("#4A4A58", "#2C2C36")),
            "Pink" => new(G("#FFD5E6", "#F687B3"), S("#3A0F24"), S("#A8456F"), S("#3A0F24"), S("#B0124F"), G("#FFD5E6", "#F687B3")),
            "Amber" => new(G("#FFE7A3", "#FFC857"), S("#2E1E00"), S("#A8782A"), S("#2E1E00"), S("#C85A00"), G("#FFE7A3", "#FFC857")),
            _ => new(LightCapTop, LightInk, LightCapSide, LightCapEdge, LightAccent, LightMouseBody)
        };
        Pals[name] = p;
        return p;
    }
    static Brush CapTop => (_pal ??= Theme()).Face;
    static Brush CapSide => (_pal ??= Theme()).Side;
    static Brush CapEdge => (_pal ??= Theme()).Edge;
    static Brush Ink => (_pal ??= Theme()).Ink;
    static Brush Accent => (_pal ??= Theme()).Accent;
    static Brush MouseBody => (_pal ??= Theme()).Mouse;

    static Brush Frozen(Brush b) { b.Freeze(); return b; }

    static bool IsMouse(string input) => input is "Mouse1" or "Mouse2" or "Mouse3" or "Mouse4" or "Mouse5" or "WheelUp" or "WheelDown";
    static bool IsMouseMove(string input) => input is "MouseMoveUp" or "MouseMoveDown" or "MouseMoveLeft" or "MouseMoveRight" or "MouseMoveRotate" or "MouseMoveUpDown";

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
    /// Icons for up to two inputs side by side ("/" between them, or "+" when <paramref name="combo"/>: press together),
    /// height <paramref name="h"/> DIP. Width/Height are set explicitly so the overlay can centre and move it.
    /// "MouseMoveUp/Down/Left/Right" draw a mouse with a movement arrow.
    /// </summary>
    public static FrameworkElement Build(IReadOnlyList<string> inputs, double h, bool unmapped, double pixelsPerDip, bool combo = false)
    {
        _pal = Theme();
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
                if (i > 0 && combo)
                {
                    // "+" (press together): white over a dark outline
                    double pw = h * 0.5, arm = h * 0.17, t1 = Math.Max(3, h * 0.13), t2 = Math.Max(1.5, h * 0.06);
                    var plus = new Canvas { Width = pw, Height = h };
                    foreach (var (st, th) in new[] { (CapEdge, t1), ((Brush)Brushes.White, t2) })
                    {
                        plus.Children.Add(new Line { X1 = pw / 2 - arm, Y1 = h / 2, X2 = pw / 2 + arm, Y2 = h / 2, Stroke = st, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                        plus.Children.Add(new Line { X1 = pw / 2, Y1 = h / 2 - arm, X2 = pw / 2, Y2 = h / 2 + arm, Stroke = st, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    }
                    row.Children.Add(plus); width += plus.Width;
                }
                else if (i > 0)
                {
                    // "or" slash: white stroke over a dark outline so it reads on any background
                    double sw = h * 0.4;
                    var sep = new Canvas { Width = sw, Height = h };
                    sep.Children.Add(new Line { X1 = sw * 0.68, Y1 = h * 0.2, X2 = sw * 0.32, Y2 = h * 0.8, Stroke = CapEdge, StrokeThickness = Math.Max(3, h * 0.13), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    sep.Children.Add(new Line { X1 = sw * 0.68, Y1 = h * 0.2, X2 = sw * 0.32, Y2 = h * 0.8, Stroke = Brushes.White, StrokeThickness = Math.Max(1.5, h * 0.06), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    row.Children.Add(sep); width += sep.Width;
                }
                var el = IsMouseMove(inputs[i]) ? MouseMoveIcon(inputs[i]["MouseMove".Length..], h)
                    : IsMouse(inputs[i]) ? MouseIcon(inputs[i], h) : Keycap(CapText(inputs[i]), h, pixelsPerDip, null);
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
        var (face, ink, sideBr, edge, _, _) = Theme();
        var fam = Font;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(fam, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), font, ink, ppd);
        double w = Math.Max(h * 0.95, ft.Width + h * 0.55);
        double r = Math.Max(3, h * 0.18), side = Math.Max(2, h * 0.12);
        var g = new Grid { Width = w, Height = h };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = Shadow, Margin = new Thickness(0.5, 1.5, -0.5, -1) }); // drop shadow
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = sideBr, BorderBrush = edge, BorderThickness = new Thickness(1.2) });
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Math.Max(2, r - 1)), Background = faceOverride ?? face,
            Margin = new Thickness(1.2, 1.2, 1.2, side + 1.2),
            Child = new TextBlock
            {
                Text = text, FontFamily = fam, FontWeight = FontWeights.Bold, FontSize = font, Foreground = ink,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
        return g;
    }

    /// <summary>A plain mouse with a bold arrow beside it: "move the mouse this way" (Up / Down / Left / Right).</summary>
    static FrameworkElement MouseMoveIcon(string dir, double h)
    {
        double mh = h * 0.86;                   // slightly smaller mouse, leaves room for the arrow
        var mouse = MouseIcon("", mh);
        double mw = mouse.Width, aw = h * 0.5;  // arrow column width
        var c = new Canvas { Width = mw + aw, Height = h };
        Canvas.SetLeft(mouse, 0); Canvas.SetTop(mouse, (h - mh) / 2);
        c.Children.Add(mouse);
        if (dir == "Rotate")
        {
            // circular arrow: 3/4 ring + arrow head
            double rcx = mw + aw / 2, rcy = h / 2, rr = Math.Min(aw * 0.42, h * 0.3), th = Math.Max(2, h * 0.1);
            Point P(double deg, double r) => new(rcx + r * Math.Cos(deg * Math.PI / 180), rcy + r * Math.Sin(deg * Math.PI / 180));
            var arc = new PathGeometry(new[] { new PathFigure(P(-60, rr), new PathSegment[] { new ArcSegment(P(210, rr), new Size(rr, rr), 0, true, SweepDirection.Clockwise, true) }, false) });
            c.Children.Add(new Path { Data = arc, Stroke = CapEdge, StrokeThickness = th + Math.Max(2, h * 0.08), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Flat });
            c.Children.Add(new Path { Data = arc, Stroke = Accent, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Flat });
            // head at the arc end (210 deg), pointing along the clockwise tangent
            double hl = h * 0.2;
            var tip = P(210, rr);
            double tx = -Math.Sin(210 * Math.PI / 180), ty = Math.Cos(210 * Math.PI / 180); // clockwise tangent (screen coords)
            double nx = Math.Cos(210 * Math.PI / 180), ny = Math.Sin(210 * Math.PI / 180);
            var head = new PointCollection { new(tip.X + tx * hl, tip.Y + ty * hl), new(tip.X + nx * hl * 0.75, tip.Y + ny * hl * 0.75), new(tip.X - nx * hl * 0.75, tip.Y - ny * hl * 0.75) };
            c.Children.Add(new Polygon { Points = head, Fill = Accent, Stroke = CapEdge, StrokeThickness = Math.Max(1, h * 0.045), StrokeLineJoin = PenLineJoin.Round });
            return c;
        }
        if (dir == "UpDown")
        {
            // double-headed vertical arrow
            double cx2 = mw + aw / 2, cy2 = h / 2, L2 = h * 0.4, hw2 = h * 0.16, hl2 = h * 0.17, sw2 = Math.Max(1.6, h * 0.065);
            var pts2 = new PointCollection
            {
                new(cx2, cy2 - L2), new(cx2 + hw2, cy2 - L2 + hl2), new(cx2 + sw2, cy2 - L2 + hl2), new(cx2 + sw2, cy2 + L2 - hl2),
                new(cx2 + hw2, cy2 + L2 - hl2), new(cx2, cy2 + L2), new(cx2 - hw2, cy2 + L2 - hl2), new(cx2 - sw2, cy2 + L2 - hl2),
                new(cx2 - sw2, cy2 - L2 + hl2), new(cx2 - hw2, cy2 - L2 + hl2)
            };
            c.Children.Add(new Polygon { Points = pts2, Fill = Shadow, RenderTransform = new TranslateTransform(0.5, 1.5) });
            c.Children.Add(new Polygon { Points = pts2, Fill = Accent, Stroke = CapEdge, StrokeThickness = Math.Max(1, h * 0.045), StrokeLineJoin = PenLineJoin.Round });
            return c;
        }
        // Arrow (shaft + head), accent fill with a dark outline, centred in the column right of the mouse
        double ax = mw + aw / 2, ay = h / 2, L = h * 0.36, hw = h * 0.17, sw = Math.Max(1.6, h * 0.07);
        (double x, double y) R(double u, double v) => dir switch // u: along the arrow (+ = the way it points), v: across
        {
            "Up" => (ax + v, ay - u), "Down" => (ax + v, ay + u), "Left" => (ax - u, ay + v), _ => (ax + u, ay + v)
        };
        var pts = new PointCollection();
        foreach (var (u, v) in new[] { (-L, -sw), (L - hw * 1.1, -sw), (L - hw * 1.1, -hw), (L, 0.0), (L - hw * 1.1, hw), (L - hw * 1.1, sw), (-L, sw) })
        { var (x, y) = R(u, v); pts.Add(new Point(x, y)); }
        c.Children.Add(new Polygon { Points = pts, Fill = Shadow, RenderTransform = new TranslateTransform(0.5, 1.5) });
        c.Children.Add(new Polygon { Points = pts, Fill = Accent, Stroke = CapEdge, StrokeThickness = Math.Max(1, h * 0.045), StrokeLineJoin = PenLineJoin.Round });
        return c;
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
