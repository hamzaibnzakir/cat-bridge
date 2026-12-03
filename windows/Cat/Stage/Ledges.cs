using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DynamicIsland.Stage;

public enum LedgeKind { Ground, Window, Card }

/// <summary>
/// Something flat a character can stand on: the taskbar line, the top of a window, or the top edge of a card,
/// image or panel inside the app you're using. Screen coordinates in DIPs. Window and card ledges remember the
/// window they belong to, so characters ride along when you move it.
/// </summary>
public sealed class Ledge
{
    public LedgeKind Kind;
    public IntPtr Hwnd;
    public double X0, X1, Y;
    /// The window's top-left corner (DIPs) when this ledge was measured; (0,0) for the ground.
    public double OriginX, OriginY;
    /// Height of the ledge inside its window (Y − OriginY). Stays put while the window moves.
    public double RelY;

    public double Width => X1 - X0;
    public bool Contains(double x, double margin = 0) => x >= X0 + margin && x <= X1 - margin;
    public override string ToString() => $"{Kind} {X0:0}–{X1:0} @ {Y:0}";
}

/// <summary>
/// Finds the ledges on screen. Window tops come from the window list (cheap, about 8× a second); card edges come from a
/// small, infrequent look at the app in front: long, clean horizontal edges with calm space above and below
/// (card tops, panels, images, dividers). Text lines don't qualify, so characters don't stand on sentences.
/// Only runs while a character needs it.
/// </summary>
public static class Ledges
{
    static List<Ledge> _all = new();
    static int _users;
    static DispatcherTimer? _timer;
    static volatile bool _scanning;
    static DateTime _nextScan;
    static readonly Dictionary<IntPtr, CardSet> _cards = new();

    sealed record CardSet(double W, double H, List<(double rx0, double rx1, double ry)> Edges, DateTime At);

    /// Stand on windows and web pages too (otherwise only the taskbar line).
    public static bool UseWindows { get; set; } = true;

    public static IReadOnlyList<Ledge> All => _all;
    public static Ledge Ground { get; private set; } = MakeGround();

    /// Called by each character while it lives.
    public static void Retain()
    {
        if (_users++ > 0) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    public static void Release()
    {
        if (--_users > 0) return;
        _users = 0;
        _timer?.Stop();
        _timer = null;
        _cards.Clear();
    }

    static Ledge MakeGround()
    {
        var wa = SystemParameters.WorkArea;
        return new Ledge { Kind = LedgeKind.Ground, X0 = wa.Left, X1 = wa.Right, Y = wa.Bottom, RelY = wa.Bottom };
    }

    /// The ledge that <paramref name="old"/> has become after windows moved, or null if it's gone.
    /// relX is the character's offset from the old ledge's window; newX is where that puts it now.
    public static Ledge? Track(Ledge old, double relX, out double newX)
    {
        newX = old.OriginX + relX;
        if (old.Kind == LedgeKind.Ground) { newX = relX; return Ground; }
        Ledge? best = null;
        foreach (var l in _all)
        {
            if (l.Kind != old.Kind || l.Hwnd != old.Hwnd || Math.Abs(l.RelY - old.RelY) > 5) continue;
            double x = l.OriginX + relX;
            if (!l.Contains(x, 2)) continue;
            best = l;
            newX = x;
            break;
        }
        return best;
    }

    /// The first ledge crossed while moving down from y0 to y1 at x (one-way platforms: you can jump up through them).
    public static Ledge? Landing(double x, double y0, double y1, double margin = 6)
    {
        Ledge? best = null;
        foreach (var l in _all)
        {
            if (l.Y < y0 - 0.5 || l.Y > y1 || !l.Contains(x, margin)) continue;
            if (best == null || l.Y < best.Y) best = l;
        }
        return best;
    }

    /// The highest ledge at or below y under x (where something dropped here would land).
    public static Ledge Below(double x, double y)
    {
        Ledge best = Ground;
        foreach (var l in _all)
            if (l.Y >= y - 2 && l.Y < best.Y && l.Contains(x, 4)) best = l;
        return best;
    }

    /// A different ledge to jump to: within reach horizontally, not too far up.
    public static (Ledge ledge, double x)? PickTarget(Ledge? from, double x, double y, double maxDx, double maxUp, double minWidth = 60)
    {
        var options = new List<(Ledge, double, double)>();
        foreach (var l in _all)
        {
            if (l == from || l.Width < minWidth) continue;
            if (from != null && l.Kind == from.Kind && l.Hwnd == from.Hwnd && Math.Abs(l.Y - from.Y) < 2) continue;
            if (y - l.Y > maxUp) continue;
            double tx = Math.Clamp(x, l.X0 + 26, l.X1 - 26);
            // land a little way in, not on the very edge
            tx += (Random.Shared.NextDouble() - 0.5) * Math.Min(120, l.Width - 60);
            tx = Math.Clamp(tx, l.X0 + 24, l.X1 - 24);
            double dx = Math.Abs(tx - x);
            if (dx > maxDx || dx < 12 && Math.Abs(l.Y - y) < 10) continue;
            // prefer windows and cards over the floor, and nearer ledges
            double w = (l.Kind == LedgeKind.Ground ? 0.6 : 1.4) / (1 + dx / 250 + Math.Abs(l.Y - y) / 400);
            options.Add((l, tx, w));
        }
        if (options.Count == 0) return null;
        double sum = options.Sum(o => o.Item3), r = Random.Shared.NextDouble() * sum;
        foreach (var o in options) { r -= o.Item3; if (r <= 0) return (o.Item1, o.Item2); }
        var last = options[^1];
        return (last.Item1, last.Item2);
    }

    /// Velocities for a jump from (x0,y0) to (x1,y1) under gravity g, arcing a little above the higher end.
    public static bool PlanJump(double x0, double y0, double x1, double y1, double g, double maxSpeed, out double vx, out double vy, double extraArc = 0)
    {
        double apex = Math.Min(y0, y1) - (34 + Math.Abs(x1 - x0) * 0.12 + extraArc);
        double up = y0 - apex, down = y1 - apex;
        vy = -Math.Sqrt(2 * g * up);
        double t = Math.Sqrt(2 * up / g) + Math.Sqrt(2 * down / g);
        vx = (x1 - x0) / Math.Max(0.05, t);
        return Math.Abs(vx) <= maxSpeed && -vy <= maxSpeed * 1.9;
    }

    // ───────── refresh ─────────

    static void Refresh()
    {
        try
        {
            Ground = MakeGround();
            var list = new List<Ledge> { Ground };
            if (UseWindows)
            {
                var wins = Windows();
                AddWindowTops(wins, list);
                AddCards(wins, list);
                if (DateTime.UtcNow >= _nextScan && !_scanning) StartScan(wins);
            }
            _all = list;
        }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    sealed record Win(IntPtr H, Rect R, bool Eligible, bool Occludes);

    static double Scale()
    {
        var px = System.Windows.Forms.Screen.PrimaryScreen?.Bounds.Width ?? 0;
        return px > 0 && SystemParameters.PrimaryScreenWidth > 0 ? px / SystemParameters.PrimaryScreenWidth : 1;
    }

    /// Visible windows, front to back, in DIPs.
    static List<Win> Windows()
    {
        var res = new List<Win>();
        uint pid = (uint)Environment.ProcessId;
        double sc = Scale();
        var wa = SystemParameters.WorkArea;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(h, out uint p);
            if (p == pid) return true;
            var cls = Class(h);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow") return true;
            if (DwmGetWindowAttribute(h, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0 && !GetWindowRect(h, out r)) return true;
            var rect = new Rect(r.L / sc, r.T / sc, Math.Max(0, (r.R - r.L) / sc), Math.Max(0, (r.B - r.T) / sc));
            if (rect.Width < 30 || rect.Height < 20) return true;
            long ex = GetWindowLongPtr(h, -20).ToInt64(), st = GetWindowLongPtr(h, -16).ToInt64();
            bool transparent = (ex & 0x20) != 0;
            bool layered = (ex & 0x80000) != 0, tool = (ex & 0x80) != 0, topmost = (ex & 0x8) != 0;
            bool coversScreen = rect.Width >= wa.Width - 2 && rect.Height >= wa.Height - 2;
            bool occludes = !transparent && !(layered && (topmost || tool) && coversScreen);
            bool eligible = occludes && !tool && (st & 0x00C00000) != 0 /*caption*/ && rect.Width >= 160 && rect.Height >= 100;
            res.Add(new Win(h, rect, eligible, occludes));
            return true;
        }, IntPtr.Zero);
        return res;
    }

    /// Parts of the line y between x0 and x1 that no window in front of index covers.
    static List<(double, double)> Visible(List<Win> wins, int index, double x0, double x1, double y)
    {
        var segs = new List<(double a, double b)> { (x0, x1) };
        for (int i = 0; i < index && segs.Count > 0; i++)
        {
            var o = wins[i];
            if (!o.Occludes || o.R.Top > y || o.R.Bottom <= y) continue;
            var next = new List<(double, double)>();
            foreach (var (a, b) in segs)
            {
                if (o.R.Right <= a || o.R.Left >= b) { next.Add((a, b)); continue; }
                if (o.R.Left > a) next.Add((a, o.R.Left));
                if (o.R.Right < b) next.Add((o.R.Right, b));
            }
            segs = next;
        }
        return segs;
    }

    static void AddWindowTops(List<Win> wins, List<Ledge> list)
    {
        var wa = SystemParameters.WorkArea;
        for (int i = 0; i < wins.Count; i++)
        {
            var w = wins[i];
            if (!w.Eligible) continue;
            double y = w.R.Top + 1;
            if (y < wa.Top + 95 || y > wa.Bottom - 30) continue; // room above for a body; not a maximised window
            foreach (var (a, b) in Visible(wins, i, Math.Max(wa.Left, w.R.Left + 6), Math.Min(wa.Right, w.R.Right - 6), y))
                if (b - a >= 70) list.Add(new Ledge { Kind = LedgeKind.Window, Hwnd = w.H, X0 = a, X1 = b, Y = y, OriginX = w.R.Left, OriginY = w.R.Top, RelY = y - w.R.Top });
        }
    }

    static void AddCards(List<Win> wins, List<Ledge> list)
    {
        var wa = SystemParameters.WorkArea;
        var alive = new HashSet<IntPtr>();
        for (int i = 0; i < wins.Count; i++)
        {
            var w = wins[i];
            alive.Add(w.H);
            if (!w.Eligible || !_cards.TryGetValue(w.H, out var set)) continue;
            // a resized window has moved its layout around: forget until it's measured again
            if (Math.Abs(set.W - w.R.Width) > 1 || Math.Abs(set.H - w.R.Height) > 1) { _cards.Remove(w.H); continue; }
            foreach (var (rx0, rx1, ry) in set.Edges)
            {
                double y = w.R.Top + ry;
                if (y < wa.Top + 95 || y > wa.Bottom - 20) continue;
                foreach (var (a, b) in Visible(wins, i, Math.Max(wa.Left, w.R.Left + rx0), Math.Min(wa.Right, w.R.Left + rx1), y))
                    if (b - a >= 70) list.Add(new Ledge { Kind = LedgeKind.Card, Hwnd = w.H, X0 = a, X1 = b, Y = y, OriginX = w.R.Left, OriginY = w.R.Top, RelY = ry });
            }
        }
        foreach (var h in _cards.Keys.Where(h => !alive.Contains(h)).ToList()) _cards.Remove(h);
    }

    // ───────── card edges from a quick look at the front app ─────────

    static void StartScan(List<Win> wins)
    {
        var fg = GetForegroundWindow();
        int idx = wins.FindIndex(w => w.H == fg);
        if (idx < 0 || !wins[idx].Eligible) { _nextScan = DateTime.UtcNow.AddMilliseconds(700); return; }
        var w = wins[idx];
        double sc = Scale();
        var wa = SystemParameters.WorkArea;
        var area = Rect.Intersect(w.R, wa);
        if (area.IsEmpty || area.Width < 150 || area.Height < 120) { _nextScan = DateTime.UtcNow.AddMilliseconds(700); return; }
        _scanning = true;
        var disp = Dispatcher.CurrentDispatcher;
        Task.Run(() =>
        {
            List<(double, double, double)>? edges = null;
            var started = DateTime.UtcNow;
            try { edges = Scan(area, sc, w.R); }
            catch (Exception ex) { Debug.WriteLine(ex); }
            var took = DateTime.UtcNow - started;
            disp.BeginInvoke(() =>
            {
                _scanning = false;
                // look again soon, but never spend more than ~4% of the time looking
                _nextScan = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Max(650, took.TotalMilliseconds * 25));
                if (edges != null && _users > 0) _cards[w.H] = new CardSet(w.R.Width, w.R.Height, edges, DateTime.UtcNow);
            });
        });
    }

    static byte[] _buf = Array.Empty<byte>();
    static byte[] _lum = Array.Empty<byte>();

    /// Long horizontal edges in the given screen area (DIPs), returned relative to the window's top-left.
    static unsafe List<(double, double, double)> Scan(Rect area, double sc, Rect win)
    {
        int px = (int)Math.Round(area.X * sc), py = (int)Math.Round(area.Y * sc);
        int pw = (int)Math.Round(area.Width * sc), ph = (int)Math.Round(area.Height * sc);
        using var bmp = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(px, py, 0, 0, new System.Drawing.Size(pw, ph), CopyPixelOperation.SourceCopy);

        // half resolution brightness map
        int w = pw / 2, h = ph / 2;
        if (_lum.Length < w * h) _lum = new byte[w * h];
        var data = bmp.LockBits(new Rectangle(0, 0, pw, ph), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            byte* b0 = (byte*)data.Scan0;
            for (int y = 0; y < h; y++)
            {
                byte* row = b0 + (y * 2) * data.Stride;
                int o = y * w;
                for (int x = 0; x < w; x++)
                {
                    byte* p = row + x * 8;
                    _lum[o + x] = (byte)((p[0] + p[1] * 5 + p[2] * 2) >> 3);
                }
            }
        }
        finally { bmp.UnlockBits(data); }

        var lum = _lum;
        int minRun = (int)(110 * sc / 2);
        var found = new List<(int y, int x0, int x1)>();
        for (int y = 4; y < h - 4; y++)
        {
            int o = y * w, up = (y - 1) * w, above = (y - 3) * w, below = (y + 2) * w;
            int start = -1, gap = 0, hits = 0;
            for (int x = 1; x <= w; x++)
            {
                bool edge = false;
                if (x < w)
                {
                    int d = Math.Abs(lum[o + x] - lum[up + x]);
                    // a real step down into a surface, with calm space above it
                    edge = d >= 20 && Math.Abs(lum[above + x] - lum[up + x]) < 9 && Math.Abs(lum[above + x] - lum[above + x - 1]) < 9;
                }
                if (edge)
                {
                    if (start < 0) { start = x; hits = 0; }
                    hits++; gap = 0;
                }
                else if (start >= 0 && ++gap > 1)
                {
                    int end = x - gap;
                    if (end - start >= minRun && hits >= (end - start) * 0.9 && Calm(lum, below, start, end) && Calm(lum, above, start, end))
                        found.Add((y, start, end));
                    start = -1;
                }
            }
        }

        // keep the longest edge of each stack, at most a few dozen
        found.Sort((a, b) => (b.x1 - b.x0).CompareTo(a.x1 - a.x0));
        var kept = new List<(int y, int x0, int x1)>();
        int minGap = (int)(22 * sc / 2);
        foreach (var f in found)
        {
            bool clash = false;
            foreach (var k in kept)
            {
                int ov = Math.Min(k.x1, f.x1) - Math.Max(k.x0, f.x0);
                if (ov > 0 && Math.Abs(k.y - f.y) < minGap) { clash = true; break; }
            }
            if (!clash) kept.Add(f);
            if (kept.Count >= 36) break;
        }

        var res = new List<(double, double, double)>();
        foreach (var k in kept)
        {
            double sy = area.Y + k.y * 2 / sc, sx0 = area.X + k.x0 * 2 / sc, sx1 = area.X + k.x1 * 2 / sc;
            if (sy - win.Top < 12) continue; // the window's own top edge already counts
            res.Add((sx0 - win.Left, sx1 - win.Left, sy - win.Top));
        }
        return res;
    }

    /// A row with little texture along a run: a plain surface, not text or a photo.
    static bool Calm(byte[] lum, int rowStart, int x0, int x1)
    {
        long sum = 0;
        int n = 0;
        for (int x = x0 + 1; x < x1; x += 2) { sum += Math.Abs(lum[rowStart + x] - lum[rowStart + x - 1]); n++; }
        return n > 0 && sum / (double)n < 5;
    }

    // ───────── Win32 ─────────

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT v, int size);

    static string Class(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }
}
