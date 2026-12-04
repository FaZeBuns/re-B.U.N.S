using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using AvPath = Avalonia.Controls.Shapes.Path;

namespace ReBuns;

/// <summary>
/// The Windows overlay's vector keyboard / mouse icons (KeyIcons.cs), drawn with Avalonia: a keycap for keys, a mouse
/// with the pressed button highlighted for mouse buttons and the wheel, a mouse + arrow for "move the mouse".
/// </summary>
public static class KeyIcons
{
    static IBrush Vertical(Color top, Color bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) }
    };
    static readonly IBrush CapTop = Vertical(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xDD, 0xD3, 0xE6));
    static readonly IBrush CapSide = new SolidColorBrush(Color.FromRgb(0x8E, 0x7C, 0x9C));
    static readonly IBrush CapEdge = new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E));
    static readonly IBrush Ink = new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x2E));
    static readonly IBrush Accent = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3));
    static readonly IBrush MouseBody = Vertical(Color.FromRgb(0xFB, 0xF8, 0xFD), Color.FromRgb(0xD6, 0xCC, 0xE0));
    static readonly IBrush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57));
    static readonly IBrush Shadow = new SolidColorBrush(Color.FromArgb(0x70, 0x00, 0x00, 0x00));

    static bool IsMouse(string input) => input is "Mouse1" or "Mouse2" or "Mouse3" or "Mouse4" or "Mouse5" or "WheelUp" or "WheelDown";
    static bool IsMouseMove(string input) => input is "MouseMoveUp" or "MouseMoveDown" or "MouseMoveLeft" or "MouseMoveRight" or "MouseMoveRotate" or "MouseMoveUpDown";

    /// <summary>Short keycap text (the overlay is small).</summary>
    public static string CapText(string input) => input switch
    {
        "LShiftKey" or "RShiftKey" or "ShiftKey" => "Shift",
        "LControlKey" or "RControlKey" or "ControlKey" => "Ctrl",
        "LMenu" or "RMenu" or "Menu" => "Opt",
        "Return" => "Enter",
        "Back" => "Del",
        "Escape" => "Esc",
        "Capital" => "Caps",
        "Space" => "Space",
        "Tab" => "Tab",
        "LWin" or "RWin" => "⌘",
        "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
        "Delete" => "Del",
        _ => InputNames.Pretty(input)
    };

    static Line Stroke(double x1, double y1, double x2, double y2, IBrush b, double th) =>
        new() { StartPoint = new Point(x1, y1), EndPoint = new Point(x2, y2), Stroke = b, StrokeThickness = th, StrokeLineCap = PenLineCap.Round };

    static Polygon Poly(IList<Point> pts, IBrush fill, IBrush stroke = null, double th = 0, double dx = 0, double dy = 0) => new()
    {
        Points = pts, Fill = fill, Stroke = stroke, StrokeThickness = th, StrokeJoin = PenLineJoin.Round,
        RenderTransform = dx != 0 || dy != 0 ? new TranslateTransform(dx, dy) : null
    };

    /// <summary>
    /// Icons for up to two inputs side by side ("/" between them, or "+" when <paramref name="combo"/>: press together),
    /// height <paramref name="h"/> DIP. Width/Height are set explicitly so the overlay can centre and move it.
    /// </summary>
    public static Control Build(IReadOnlyList<string> inputs, double h, bool unmapped, bool combo = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
        double width = 0;
        if (unmapped || inputs.Count == 0)
        {
            var q = Keycap("?", h, Amber);
            row.Children.Add(q); width += q.Width;
        }
        else
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                if (i > 0 && combo)
                {
                    double pw = h * 0.5, arm = h * 0.17, t1 = Math.Max(3, h * 0.13), t2 = Math.Max(1.5, h * 0.06);
                    var plus = new Canvas { Width = pw, Height = h };
                    foreach (var (st, th) in new[] { (CapEdge, t1), ((IBrush)Brushes.White, t2) })
                    {
                        plus.Children.Add(Stroke(pw / 2 - arm, h / 2, pw / 2 + arm, h / 2, st, th));
                        plus.Children.Add(Stroke(pw / 2, h / 2 - arm, pw / 2, h / 2 + arm, st, th));
                    }
                    row.Children.Add(plus); width += plus.Width;
                }
                else if (i > 0)
                {
                    double sw = h * 0.4;
                    var sep = new Canvas { Width = sw, Height = h };
                    sep.Children.Add(Stroke(sw * 0.68, h * 0.2, sw * 0.32, h * 0.8, CapEdge, Math.Max(3, h * 0.13)));
                    sep.Children.Add(Stroke(sw * 0.68, h * 0.2, sw * 0.32, h * 0.8, Brushes.White, Math.Max(1.5, h * 0.06)));
                    row.Children.Add(sep); width += sep.Width;
                }
                var el = IsMouseMove(inputs[i]) ? MouseMoveIcon(inputs[i]["MouseMove".Length..], h)
                    : IsMouse(inputs[i]) ? MouseIcon(inputs[i], h) : Keycap(CapText(inputs[i]), h, null);
                row.Children.Add(el); width += el.Width;
            }
        }
        row.Width = width; row.Height = h;
        return row;
    }

    /// <summary>Raised keycap: dark edge, darker "side" under a light top face, key text in dark ink.</summary>
    static Control Keycap(string text, double h, IBrush faceOverride)
    {
        double font = text.Length <= 2 ? h * 0.5 : h * 0.36;
        var tb = new TextBlock
        {
            Text = text, FontWeight = FontWeight.Bold, FontSize = font, Foreground = Ink,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        tb.Measure(Size.Infinity);
        double w = Math.Max(h * 0.95, tb.DesiredSize.Width + h * 0.55);
        double r = Math.Max(3, h * 0.18), side = Math.Max(2, h * 0.12);
        var g = new Grid { Width = w, Height = h };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = Shadow, Margin = new Thickness(0.5, 1.5, -0.5, -1) });
        g.Children.Add(new Border { CornerRadius = new CornerRadius(r), Background = CapSide, BorderBrush = CapEdge, BorderThickness = new Thickness(1.2) });
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Math.Max(2, r - 1)), Background = faceOverride ?? CapTop,
            Margin = new Thickness(1.2, 1.2, 1.2, side + 1.2), Child = tb
        });
        return g;
    }

    /// <summary>Rounded rectangle as a path (corner radii rx / ry), like WPF's RectangleGeometry(rect, rx, ry).</summary>
    static Geometry RoundRect(Rect rc, double rx, double ry)
    {
        rx = Math.Min(rx, rc.Width / 2); ry = Math.Min(ry, rc.Height / 2);
        var sz = new Size(rx, ry);
        var f = new PathFigure { StartPoint = new Point(rc.Left + rx, rc.Top), IsClosed = true, IsFilled = true, Segments = new PathSegments() };
        void L(double x, double y) => f.Segments.Add(new LineSegment { Point = new Point(x, y) });
        void A(double x, double y) => f.Segments.Add(new ArcSegment { Point = new Point(x, y), Size = sz, SweepDirection = SweepDirection.Clockwise });
        L(rc.Right - rx, rc.Top); A(rc.Right, rc.Top + ry);
        L(rc.Right, rc.Bottom - ry); A(rc.Right - rx, rc.Bottom);
        L(rc.Left + rx, rc.Bottom); A(rc.Left, rc.Bottom - ry);
        L(rc.Left, rc.Top + ry); A(rc.Left + rx, rc.Top);
        return new PathGeometry { Figures = new PathFigures { f } };
    }

    /// <summary>A plain mouse with a bold arrow beside it: "move the mouse this way" (Up / Down / Left / Right / Rotate / UpDown).</summary>
    static Control MouseMoveIcon(string dir, double h)
    {
        double mh = h * 0.86;
        var mouse = MouseIcon("", mh);
        double mw = mouse.Width, aw = h * 0.5;
        var c = new Canvas { Width = mw + aw, Height = h };
        Canvas.SetLeft(mouse, 0); Canvas.SetTop(mouse, (h - mh) / 2);
        c.Children.Add(mouse);
        if (dir == "Rotate")
        {
            double rcx = mw + aw / 2, rcy = h / 2, rr = Math.Min(aw * 0.42, h * 0.3), th = Math.Max(2, h * 0.1);
            Point P(double deg, double r) => new(rcx + r * Math.Cos(deg * Math.PI / 180), rcy + r * Math.Sin(deg * Math.PI / 180));
            Geometry Arc() => new PathGeometry
            {
                Figures = new PathFigures
                {
                    new PathFigure
                    {
                        StartPoint = P(-60, rr), IsClosed = false, IsFilled = false,
                        Segments = new PathSegments { new ArcSegment { Point = P(210, rr), Size = new Size(rr, rr), IsLargeArc = true, SweepDirection = SweepDirection.Clockwise } }
                    }
                }
            };
            c.Children.Add(new AvPath { Data = Arc(), Stroke = CapEdge, StrokeThickness = th + Math.Max(2, h * 0.08), StrokeLineCap = PenLineCap.Round });
            c.Children.Add(new AvPath { Data = Arc(), Stroke = Accent, StrokeThickness = th, StrokeLineCap = PenLineCap.Round });
            double hl = h * 0.2;
            var tip = P(210, rr);
            double tx = -Math.Sin(210 * Math.PI / 180), ty = Math.Cos(210 * Math.PI / 180);
            double nx = Math.Cos(210 * Math.PI / 180), ny = Math.Sin(210 * Math.PI / 180);
            var head = new List<Point> { new(tip.X + tx * hl, tip.Y + ty * hl), new(tip.X + nx * hl * 0.75, tip.Y + ny * hl * 0.75), new(tip.X - nx * hl * 0.75, tip.Y - ny * hl * 0.75) };
            c.Children.Add(Poly(head, Accent, CapEdge, Math.Max(1, h * 0.045)));
            return c;
        }
        if (dir == "UpDown")
        {
            double cx2 = mw + aw / 2, cy2 = h / 2, L2 = h * 0.4, hw2 = h * 0.16, hl2 = h * 0.17, sw2 = Math.Max(1.6, h * 0.065);
            var pts2 = new List<Point>
            {
                new(cx2, cy2 - L2), new(cx2 + hw2, cy2 - L2 + hl2), new(cx2 + sw2, cy2 - L2 + hl2), new(cx2 + sw2, cy2 + L2 - hl2),
                new(cx2 + hw2, cy2 + L2 - hl2), new(cx2, cy2 + L2), new(cx2 - hw2, cy2 + L2 - hl2), new(cx2 - sw2, cy2 + L2 - hl2),
                new(cx2 - sw2, cy2 - L2 + hl2), new(cx2 - hw2, cy2 - L2 + hl2)
            };
            c.Children.Add(Poly(pts2, Shadow, dx: 0.5, dy: 1.5));
            c.Children.Add(Poly(pts2, Accent, CapEdge, Math.Max(1, h * 0.045)));
            return c;
        }
        double ax = mw + aw / 2, ay = h / 2, L = h * 0.36, hw = h * 0.17, sw = Math.Max(1.6, h * 0.07);
        (double x, double y) R(double u, double v) => dir switch
        {
            "Up" => (ax + v, ay - u), "Down" => (ax + v, ay + u), "Left" => (ax - u, ay + v), _ => (ax + u, ay + v)
        };
        var pts = new List<Point>();
        foreach (var (u, v) in new[] { (-L, -sw), (L - hw * 1.1, -sw), (L - hw * 1.1, -hw), (L, 0.0), (L - hw * 1.1, hw), (L - hw * 1.1, sw), (-L, sw) })
        { var (x, y) = R(u, v); pts.Add(new Point(x, y)); }
        c.Children.Add(Poly(pts, Shadow, dx: 0.5, dy: 1.5));
        c.Children.Add(Poly(pts, Accent, CapEdge, Math.Max(1, h * 0.045)));
        return c;
    }

    /// <summary>Mouse outline with the used button (or wheel) highlighted; wheel up/down add an arrow, side buttons a tab.</summary>
    static Control MouseIcon(string input, double h, double widthRatio = 0.68)
    {
        double w = h * widthRatio, pad = Math.Max(1, h * 0.04);
        double bw = w - 2 * pad, bh = h - 2 * pad;
        var c = new Canvas { Width = w, Height = h };
        Geometry Body() => RoundRect(new Rect(pad, pad, bw, bh), bw * 0.48, bh * 0.36);
        double split = pad + bh * 0.44;
        c.Children.Add(new AvPath { Data = Body(), Fill = Shadow, RenderTransform = new TranslateTransform(0.5, 1.5) });
        c.Children.Add(new AvPath { Data = Body(), Fill = MouseBody });

        Geometry Clip(Rect rc) => new CombinedGeometry(GeometryCombineMode.Intersect, Body(), new RectangleGeometry(rc));
        if (input == "Mouse1") c.Children.Add(new AvPath { Data = Clip(new Rect(pad, pad, bw / 2, split - pad)), Fill = Accent });
        if (input == "Mouse2") c.Children.Add(new AvPath { Data = Clip(new Rect(pad + bw / 2, pad, bw / 2, split - pad)), Fill = Accent });

        double stroke = Math.Max(1, h * 0.05);
        c.Children.Add(new Line { StartPoint = new Point(w / 2, pad), EndPoint = new Point(w / 2, split), Stroke = CapEdge, StrokeThickness = stroke });
        c.Children.Add(new AvPath { Data = Clip(new Rect(pad, split - stroke / 2, bw, stroke)), Fill = CapEdge });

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
            double ax = w / 2, ay = pad + bh * 0.7, s = bw * 0.26;
            bool up = input == "WheelUp";
            var tri = up
                ? new List<Point> { new(ax - s, ay + s * 0.55), new(ax + s, ay + s * 0.55), new(ax, ay - s * 0.6) }
                : new List<Point> { new(ax - s, ay - s * 0.55), new(ax + s, ay - s * 0.55), new(ax, ay + s * 0.6) };
            c.Children.Add(Poly(tri, Accent, CapEdge, Math.Max(0.8, stroke * 0.8)));
        }
        if (input is "Mouse4" or "Mouse5")
        {
            double tw = Math.Max(2.5, bw * 0.16), th = bh * 0.16;
            var tab = new Rectangle { Width = tw, Height = th, RadiusX = 1, RadiusY = 1, Fill = Accent, Stroke = CapEdge, StrokeThickness = 0.8 };
            Canvas.SetLeft(tab, pad - tw * 0.35); Canvas.SetTop(tab, pad + bh * (input == "Mouse4" ? 0.6 : 0.45));
            c.Children.Add(tab);
            var num = new TextBlock { Text = input == "Mouse4" ? "4" : "5", FontWeight = FontWeight.Bold, FontSize = h * 0.3, Foreground = Ink };
            num.Measure(Size.Infinity);
            Canvas.SetLeft(num, w / 2 - num.DesiredSize.Width / 2); Canvas.SetTop(num, pad + bh * 0.52);
            c.Children.Add(num);
        }
        c.Children.Add(new AvPath { Data = Body(), Stroke = CapEdge, StrokeThickness = Math.Max(1.1, stroke) });
        return c;
    }
}
