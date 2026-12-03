using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DynamicIsland.Stage;

/// <summary>
/// Power effects that reach beyond a character's own little window: beams, lightning, orbs, missiles, shockwaves,
/// portals and comic "POW"s. Each lives in a short-lived, click-through window sized to the effect.
/// All coordinates are screen DIPs.
/// </summary>
public static class Fx
{
    static int _open;
    const int MaxOpen = 12;

    public static void Beam(Point a, Point b, Color c, double secs = 0.6)
    {
        Spawn(Bounds(a, b, 40), secs, (dc, t, k) =>
        {
            double grow = Math.Min(1, t / 0.08), fade = k > 0.75 ? (1 - k) / 0.25 : 1;
            var end = new Point(a.X + (b.X - a.X) * grow, a.Y + (b.Y - a.Y) * grow);
            double wob = 1 + 0.15 * Math.Sin(t * 70);
            dc.DrawLine(Pen(c, 22 * wob, 0.12 * fade), a, end);
            dc.DrawLine(Pen(c, 11 * wob, 0.35 * fade), a, end);
            dc.DrawLine(Pen(Mix(c, Colors.White, 0.7), 4.5 * wob, 0.95 * fade), a, end);
            Glow(dc, a, c, 14 * wob, fade);
            if (grow >= 1) Glow(dc, end, c, 22 * wob, fade);
        });
    }

    public static void Bolt(Point a, Point b, Color c, double secs = 0.42)
    {
        Spawn(Bounds(a, b, 40), secs, (dc, t, k) =>
        {
            double fade = 1 - k;
            var pts = Zigzag(a, b, 9, 16, (int)(t * 40));
            DrawPolyline(dc, pts, Pen(c, 9, 0.25 * fade));
            DrawPolyline(dc, pts, Pen(Mix(c, Colors.White, 0.75), 2.6, fade));
            var fork = Zigzag(pts[pts.Count / 2], new Point(b.X + (a.Y - b.Y) * 0.15, b.Y + (b.X - a.X) * 0.15), 4, 10, (int)(t * 40) + 7);
            DrawPolyline(dc, fork, Pen(c, 1.6, 0.7 * fade));
            Glow(dc, b, c, 18, fade);
        });
    }

    /// A glowing ball that flies from a to b, then bursts. arrived() runs on impact.
    public static void Orb(Point a, Point b, Color c, double speed, Action? arrived, double size = 9)
    {
        double secs = Math.Max(0.15, Dist(a, b) / speed);
        Spawn(Bounds(a, b, 50), secs + 0.3, (dc, t, k) =>
        {
            if (t < secs)
            {
                double u = t / secs;
                var p = Lerp(a, b, u);
                for (int i = 1; i <= 6; i++)
                {
                    var q = Lerp(a, b, Math.Max(0, u - i * 0.035));
                    dc.DrawEllipse(B(c, 0.28 * (1 - i / 7.0)), null, q, size * (1 - i * 0.1), size * (1 - i * 0.1));
                }
                Glow(dc, p, c, size * 2.2, 1);
                dc.DrawEllipse(B(Mix(c, Colors.White, 0.8)), null, p, size * 0.55, size * 0.55);
            }
            else Burst(dc, b, c, (t - secs) / 0.3, 26);
        }, arrived, secs);
    }

    /// A small volley of missiles that curve up and dive in.
    public static void Missiles(Point a, Point b, Color c, Action? arrived)
    {
        double secs = Math.Clamp(Dist(a, b) / 700, 0.45, 1.1);
        var rnd = new Random();
        var offsets = new[] { rnd.Next(-90, -40), rnd.Next(-30, 30), rnd.Next(40, 90) };
        Spawn(Bounds(a, b, 130), secs + 0.4, (dc, t, k) =>
        {
            for (int m = 0; m < 3; m++)
            {
                double delay = m * 0.08, u = Math.Clamp((t - delay) / secs, 0, 1);
                var ctrl = new Point((a.X + b.X) / 2 + offsets[m], Math.Min(a.Y, b.Y) - 110 + offsets[m] * 0.4);
                Point At(double s) => Bez(a, ctrl, b, s);
                if (u <= 0) continue;
                if (u < 1)
                {
                    for (int i = 1; i <= 8; i++)
                    {
                        double s = Math.Max(0, u - i * 0.03);
                        dc.DrawEllipse(B(Color.FromRgb(0xD8, 0xDC, 0xE4), 0.3 * (1 - i / 9.0)), null, At(s), 3 + i * 0.7, 3 + i * 0.7);
                    }
                    var p = At(u);
                    Glow(dc, p, Color.FromRgb(0xFF, 0x9A, 0x3C), 7, 1);
                    dc.DrawEllipse(B(Colors.White), null, p, 2.4, 2.4);
                }
                else
                {
                    double bt = (t - delay - secs) / 0.4;
                    if (bt < 1) Burst(dc, new Point(b.X + offsets[m] * 0.15, b.Y + m * 4 - 4), Color.FromRgb(0xFF, 0x9A, 0x3C), bt, 20);
                }
            }
        }, arrived, secs + 0.16);
    }

    /// A ground-pound ring along a ledge, with dust.
    public static void Shock(Point at, double radius, Color c)
    {
        var area = new Rect(at.X - radius - 20, at.Y - 70, radius * 2 + 40, 90);
        var dust = new List<(double x, double vx, double vy, double s)>();
        var rnd = new Random();
        for (int i = 0; i < 18; i++) dust.Add((at.X + rnd.Next(-30, 30), rnd.Next(-260, 260), rnd.Next(-160, -60), rnd.Next(4, 10)));
        Spawn(area, 0.7, (dc, t, k) =>
        {
            double r = radius * Ease(k);
            dc.DrawEllipse(null, Pen(c, 6 * (1 - k) + 1, 0.8 * (1 - k)), at, r, r * 0.16);
            dc.DrawEllipse(null, Pen(Colors.White, 2, 0.6 * (1 - k)), at, r * 0.8, r * 0.12);
            foreach (var d in dust)
            {
                var p = new Point(d.x + d.vx * t, at.Y + d.vy * t + 300 * t * t);
                if (p.Y > at.Y) continue;
                dc.DrawEllipse(B(Color.FromRgb(0xC9, 0xB8, 0xA0), 0.55 * (1 - k)), null, p, d.s * (1 + k), d.s * (1 + k));
            }
        });
    }

    /// An upright swirling portal at a point (its bottom on the ledge).
    public static void Portal(Point bottom, Color c, double secs = 0.9, double h = 96)
    {
        var centre = new Point(bottom.X, bottom.Y - h / 2);
        Spawn(new Rect(bottom.X - h * 0.5, bottom.Y - h - 20, h, h + 40), secs, (dc, t, k) =>
        {
            double open = k < 0.25 ? Ease(k / 0.25) : k > 0.75 ? Ease((1 - k) / 0.25) : 1;
            double rx = h * 0.28 * open, ry = h * 0.5 * open;
            if (rx < 0.5) return;
            dc.DrawEllipse(B(Color.FromRgb(0x0A, 0x06, 0x14), 0.85), null, centre, rx, ry);
            for (int i = 0; i < 3; i++)
                dc.DrawEllipse(null, Pen(i == 0 ? Mix(c, Colors.White, 0.5) : c, 3 - i * 0.7, 0.9 - i * 0.25), centre, rx + i * 4, ry + i * 5);
            for (int i = 0; i < 12; i++)
            {
                double ang = t * 7 + i * Math.PI / 6;
                var sp = new Point(centre.X + Math.Cos(ang) * (rx + 8), centre.Y + Math.Sin(ang) * (ry + 8));
                dc.DrawEllipse(B(Colors.Gold, 0.8 * open), null, sp, 1.6, 1.6);
            }
        });
    }

    /// A comic-book word burst: POW, ZAP, BOOM…
    public static void Pow(Point at, string word, Color c)
    {
        Spawn(new Rect(at.X - 70, at.Y - 50, 140, 100), 0.75, (dc, t, k) =>
        {
            double s = k < 0.18 ? 0.4 + Ease(k / 0.18) * 0.75 : 1.15 - (k - 0.18) * 0.2;
            double fade = k > 0.7 ? (1 - k) / 0.3 : 1;
            dc.PushTransform(new RotateTransform(-8, at.X, at.Y));
            dc.PushTransform(new ScaleTransform(s, s, at.X, at.Y));
            dc.PushOpacity(fade);
            var star = Star(at, 9, 34, 20);
            dc.DrawGeometry(B(Mix(c, Colors.White, 0.25)), Pen(Color.FromRgb(0x14, 0x10, 0x18), 2.2, 1), star);
            var ft = new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI Black, Arial Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 18,
                Brushes.White, 1.25);
            var geo = ft.BuildGeometry(new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2));
            dc.DrawGeometry(B(Colors.White), Pen(Color.FromRgb(0x14, 0x10, 0x18), 3.2, 1), geo);
            dc.DrawGeometry(B(Colors.White), null, geo);
            dc.Pop(); dc.Pop(); dc.Pop();
        });
    }

    /// The lightning a speedster leaves behind along the path it ran.
    public static void Trail(IReadOnlyList<Point> path, Color c, double secs = 0.55)
    {
        if (path.Count < 2) return;
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var p in path) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
        var pts = new List<Point>(path);
        Spawn(new Rect(x0 - 40, y0 - 40, x1 - x0 + 80, y1 - y0 + 80), secs, (dc, t, k) =>
        {
            double fade = 1 - k;
            var rnd = new Random((int)(t * 30));
            var j = new List<Point>();
            foreach (var p in pts) j.Add(new Point(p.X + rnd.Next(-5, 6), p.Y + rnd.Next(-7, 4)));
            DrawPolyline(dc, j, Pen(c, 8, 0.2 * fade));
            DrawPolyline(dc, j, Pen(Mix(c, Colors.White, 0.7), 2, 0.9 * fade));
        });
    }

    /// A rock lobbed in an arc (the strongman's ranged move).
    public static void Rock(Point a, Point b, Action? arrived)
    {
        double secs = Math.Clamp(Dist(a, b) / 650, 0.4, 1.0);
        var ctrl = new Point((a.X + b.X) / 2, Math.Min(a.Y, b.Y) - 120);
        Spawn(Bounds(a, b, 140), secs + 0.35, (dc, t, k) =>
        {
            if (t < secs)
            {
                var p = Bez(a, ctrl, b, t / secs);
                dc.PushTransform(new RotateTransform(t * 540, p.X, p.Y));
                var g = Star(p, 7, 13, 10);
                dc.DrawGeometry(B(Color.FromRgb(0x8A, 0x8F, 0x98)), Pen(Color.FromRgb(0x3C, 0x3F, 0x45), 2, 1), g);
                dc.Pop();
            }
            else Burst(dc, b, Color.FromRgb(0xC9, 0xB8, 0xA0), (t - secs) / 0.35, 30);
        }, arrived, secs);
    }

    /// A round shield that flashes when it blocks.
    public static void Shield(Point centre, double r, Color c, double secs = 0.7)
    {
        Spawn(new Rect(centre.X - r - 20, centre.Y - r - 20, r * 2 + 40, r * 2 + 40), secs, (dc, t, k) =>
        {
            double open = k < 0.2 ? Ease(k / 0.2) : k > 0.7 ? (1 - k) / 0.3 : 1;
            dc.DrawEllipse(B(c, 0.14 * open), Pen(c, 2.5, 0.9 * open), centre, r * open, r * open);
            for (int i = 0; i < 8; i++)
            {
                double ang = t * 2 + i * Math.PI / 4;
                var p1 = new Point(centre.X + Math.Cos(ang) * r * 0.7 * open, centre.Y + Math.Sin(ang) * r * 0.7 * open);
                var p2 = new Point(centre.X + Math.Cos(ang + 0.5) * r * 0.7 * open, centre.Y + Math.Sin(ang + 0.5) * r * 0.7 * open);
                dc.DrawLine(Pen(Colors.Gold, 1.4, 0.8 * open), p1, p2);
            }
        });
    }

    // ───────── the window ─────────

    static void Spawn(Rect area, double secs, Action<DrawingContext, double, double> draw, Action? done = null, double doneAt = -1)
    {
        if (_open >= MaxOpen || Application.Current == null) { done?.Invoke(); return; }
        try
        {
            var w = new FxWindow(area, secs, draw, done, doneAt < 0 ? secs : doneAt);
            _open++;
            w.Closed += (_, _) => _open--;
            w.Show();
        }
        catch { done?.Invoke(); }
    }

    sealed class FxWindow : Window
    {
        readonly FxCanvas _canvas;
        readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        readonly DateTime _born = DateTime.Now;
        readonly double _secs, _doneAt;
        Action? _done;

        public FxWindow(Rect area, double secs, Action<DrawingContext, double, double> draw, Action? done, double doneAt)
        {
            _secs = secs; _done = done; _doneAt = doneAt;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Left = Math.Floor(area.X); Top = Math.Floor(area.Y);
            Width = Math.Ceiling(area.Width) + 1; Height = Math.Ceiling(area.Height) + 1;
            _canvas = new FxCanvas(draw, Left, Top);
            Content = _canvas;
            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
                ex = (ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20) & ~Native.WS_EX_APPWINDOW;
                Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex));
            };
            _timer.Tick += (_, _) => Tick();
            Loaded += (_, _) => _timer.Start();
        }

        void Tick()
        {
            double t = (DateTime.Now - _born).TotalSeconds;
            if (_done != null && t >= _doneAt) { var d = _done; _done = null; try { d(); } catch { } }
            if (t >= _secs) { _timer.Stop(); Close(); return; }
            _canvas.T = t; _canvas.K = t / _secs;
            _canvas.InvalidateVisual();
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            if (_done != null) { var d = _done; _done = null; try { d(); } catch { } }
            base.OnClosed(e);
        }
    }

    sealed class FxCanvas : FrameworkElement
    {
        readonly Action<DrawingContext, double, double> _draw;
        readonly TranslateTransform _origin;
        public double T, K;

        public FxCanvas(Action<DrawingContext, double, double> draw, double left, double top)
        {
            _draw = draw;
            _origin = new TranslateTransform(-left, -top);
            _origin.Freeze();
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(_origin);
            try { _draw(dc, T, Math.Clamp(K, 0, 1)); } catch { }
            dc.Pop();
        }
    }

    // ───────── drawing helpers ─────────

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Brush B(Color c, double opacity = 1)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(c.A * opacity, 0, 255), c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    public static Pen Pen(Color c, double w, double opacity)
    {
        var p = new Pen(B(c, opacity), Math.Max(0.1, w)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    public static void Glow(DrawingContext dc, Point p, Color c, double r, double opacity)
    {
        if (r <= 0 || opacity <= 0) return;
        var g = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb((byte)(255 * opacity), 255, 255, 255), 0),
            new GradientStop(Color.FromArgb((byte)(200 * opacity), c.R, c.G, c.B), 0.25),
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
        });
        g.Freeze();
        dc.DrawEllipse(g, null, p, r, r);
    }

    static void Burst(DrawingContext dc, Point p, Color c, double u, double r)
    {
        u = Math.Clamp(u, 0, 1);
        Glow(dc, p, c, r * (0.6 + u), 1 - u);
        for (int i = 0; i < 10; i++)
        {
            double ang = i * Math.PI / 5 + 0.3;
            var a = new Point(p.X + Math.Cos(ang) * r * u * 0.6, p.Y + Math.Sin(ang) * r * u * 0.6);
            var b = new Point(p.X + Math.Cos(ang) * r * (0.4 + u), p.Y + Math.Sin(ang) * r * (0.4 + u));
            dc.DrawLine(Pen(Mix(c, Colors.White, 0.5), 2.2, 1 - u), a, b);
        }
    }

    static StreamGeometry Star(Point c, int points, double outer, double inner)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            for (int i = 0; i < points * 2; i++)
            {
                double r = i % 2 == 0 ? outer : inner, ang = i * Math.PI / points - Math.PI / 2;
                var p = new Point(c.X + Math.Cos(ang) * r * 1.25, c.Y + Math.Sin(ang) * r * 0.85);
                if (i == 0) ctx.BeginFigure(p, true, true); else ctx.LineTo(p, true, true);
            }
        }
        g.Freeze();
        return g;
    }

    static List<Point> Zigzag(Point a, Point b, int segments, double amp, int seed)
    {
        var rnd = new Random(seed);
        var pts = new List<Point> { a };
        double nx = -(b.Y - a.Y), ny = b.X - a.X, len = Math.Max(1, Math.Sqrt(nx * nx + ny * ny));
        nx /= len; ny /= len;
        for (int i = 1; i < segments; i++)
        {
            double u = i / (double)segments, off = (rnd.NextDouble() - 0.5) * 2 * amp;
            pts.Add(new Point(a.X + (b.X - a.X) * u + nx * off, a.Y + (b.Y - a.Y) * u + ny * off));
        }
        pts.Add(b);
        return pts;
    }

    static void DrawPolyline(DrawingContext dc, IList<Point> pts, Pen pen)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(pts[0], false, false);
            for (int i = 1; i < pts.Count; i++) ctx.LineTo(pts[i], true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    static Rect Bounds(Point a, Point b, double pad) =>
        new(Math.Min(a.X, b.X) - pad, Math.Min(a.Y, b.Y) - pad, Math.Abs(a.X - b.X) + pad * 2, Math.Abs(a.Y - b.Y) + pad * 2);

    static Point Lerp(Point a, Point b, double u) => new(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u);
    static Point Bez(Point a, Point c, Point b, double u) => new(
        (1 - u) * (1 - u) * a.X + 2 * (1 - u) * u * c.X + u * u * b.X,
        (1 - u) * (1 - u) * a.Y + 2 * (1 - u) * u * c.Y + u * u * b.Y);
    static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    static double Ease(double u) => 1 - Math.Pow(1 - Math.Clamp(u, 0, 1), 3);
}
