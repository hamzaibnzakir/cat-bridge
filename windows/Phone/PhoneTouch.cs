using System;
using System.Threading;
using System.Threading.Tasks;

namespace DynamicIsland.Phone;

/// <summary>
/// Turns the mouse over the iPhone window into touches, following what iOS does with HID input
/// (measured by lxe/phoneuse on real iPhones, MIT):
/// <list type="bullet">
/// <item>The absolute pointer lands exactly where asked; button presses only count from absolute reports.</item>
/// <item>An absolute move while pressed ends the touch after ~90 ms, so a drag is: absolute press, relative motion
/// (button 0 on those reports), absolute release where the touch is.</item>
/// <item>iOS ignores the mouse wheel, so scrolling is a drag at the pointer that starts and ends slowly (no fling).</item>
/// <item>Relative motion is accelerated by report size, so each report is sized from a measured table.</item>
/// </list>
/// Positions are fractions of the phone screen in its natural (portrait) orientation.
/// </summary>
public sealed class PhoneTouch
{
    readonly PhoneHid _hid;
    readonly SemaphoreSlim _gate = new(1, 1);

    /// Points moved by one relative report of N units over Bluetooth LE (iPhone 14 Pro Max, iOS 26.5, default
    /// AssistiveTouch Tracking Speed). Other speeds scale this; <see cref="SpeedFactor"/> corrects it.
    static readonly (int Units, double Pts)[] Table =
    {
        (1, 0.3), (2, 0.6), (3, 1.1), (4, 1.6), (5, 2.3), (6, 3.0), (8, 4.7), (10, 6.9),
        (12, 9.3), (16, 15.4), (20, 23.0), (28, 42.7), (40, 84.0),
    };

    /// The phone's screen in points (portrait). Updated from the screen stream.
    public double WidthPts { get; set; } = 393;
    public double HeightPts { get; set; } = 852;
    /// Multiplies the table when the phone's Tracking Speed isn't the default (drags too long: lower it).
    public double SpeedFactor { get; set; } = 1.0;

    bool _down;          // a finger is on the glass
    double _tx, _ty;     // where that finger is (fractions)
    double _hx = 0.5, _hy = 0.5; // where the pointer hovers
    double _backX, _backY; // drag motion still to deliver, in points
    bool _scrolling;
    DateTime _lastWheel;
    CancellationTokenSource? _pump;

    public PhoneTouch(PhoneHid hid) => _hid = hid;

    public bool Down => _down;

    // ───────── hover, press, drag, release ─────────

    bool _hoverPending;
    Task _hoverLoop = Task.CompletedTask;

    /// The pointer should be here. Only the newest position is sent, once per connection interval, so moving the
    /// mouse quickly never builds a queue of old positions.
    public Task Hover(double fx, double fy)
    {
        _hx = Clamp(fx); _hy = Clamp(fy);
        if (_down || !_hid.Ready) return Task.CompletedTask;
        _hoverPending = true;
        if (_hoverLoop.IsCompleted) _hoverLoop = HoverLoop();
        return Task.CompletedTask;
    }

    async Task HoverLoop()
    {
        while (_hoverPending && !_down)
        {
            _hoverPending = false;
            await _gate.WaitAsync();
            try { if (!_down) await _hid.Absolute(_hx, _hy, 0); }
            finally { _gate.Release(); }
        }
    }

    public async Task Press(double fx, double fy)
    {
        if (!_hid.Ready) return;
        await EndScroll();
        _down = true; // stops hovers from moving the pointer between our move and the press
        await _hoverLoop;
        await _gate.WaitAsync();
        try
        {
            _hx = _tx = Clamp(fx); _hy = _ty = Clamp(fy);
            // put the pointer there first, then press where it already is (two separate connection events)
            await _hid.Absolute(_tx, _ty, 0);
            await Task.Delay(24);
            await _hid.Absolute(_tx, _ty, 1);
            _down = true;
            _backX = _backY = 0;
        }
        finally { _gate.Release(); }
        StartPump();
    }

    /// While pressed: the touch should follow the pointer to here.
    public void DragTo(double fx, double fy)
    {
        _hx = Clamp(fx); _hy = Clamp(fy);
        if (!_down) return;
        // what's still owed, measured from where the touch will be once the backlog is delivered
        double tx = _tx + _backX / WidthPts, ty = _ty + _backY / HeightPts;
        _backX += (_hx - tx) * WidthPts;
        _backY += (_hy - ty) * HeightPts;
    }

    public async Task Release()
    {
        if (!_down) return;
        await Drain(TimeSpan.FromMilliseconds(600));
        StopPump();
        await _gate.WaitAsync();
        try { await _hid.Absolute(_tx, _ty, 0); }
        finally { _down = false; _gate.Release(); }
    }

    public async Task Tap(double fx, double fy, int holdMs = 70)
    {
        await Press(fx, fy);
        await Task.Delay(holdMs);
        await Release();
    }

    /// Hold for a moment: the iPhone's long press (context menus, rearranging icons).
    public Task LongPress(double fx, double fy) => Tap(fx, fy, 700);

    /// A finger drag along a straight line, for system gestures (Control Center, the app switcher…).
    public async Task Swipe(double x0, double y0, double x1, double y1, int holdEndMs = 0)
    {
        await Press(x0, y0);
        DragTo(x1, y1);
        await Drain(TimeSpan.FromSeconds(2));
        if (holdEndMs > 0) await Task.Delay(holdEndMs);
        await Release();
    }

    // ───────── wheel → slow drag ─────────

    /// One wheel step (120 = one notch). Positive scrolls up (content moves down, so the finger moves down).
    public Task Wheel(int delta) => Scroll(0, delta);

    /// Sideways scrolling (a touchpad's two-finger swipe left or right, or a tilting wheel). Positive scrolls right:
    /// the content moves left, so the finger moves left, like swiping to the next page.
    public Task WheelSideways(int delta) => Scroll(-delta, 0);

    /// A scroll gesture as a slow finger drag at the pointer. dx/dy are finger motion in wheel units (120 = one notch).
    async Task Scroll(int dx, int dy)
    {
        if (!_hid.Ready || (dx == 0 && dy == 0)) return;
        _lastWheel = DateTime.UtcNow;
        double px = dx / 120.0 * 70, py = dy / 120.0 * 70;
        if (!_down)
        {
            // grip with room to drag in the direction of travel: sideways swipes need over half the screen width
            // to turn a page, so start near the far side; vertical ones stay away from the top and bottom edges
            double gx = px < 0 ? 0.85 : px > 0 ? 0.15 : Math.Clamp(_hx, 0.15, 0.85);
            double gy = Math.Abs(py) > 0 ? Math.Clamp(_hy, 0.2, 0.8) : Math.Clamp(_hy, 0.25, 0.75);
            await Press(gx, gy);
            _scrolling = true;
            _ = WatchScroll();
        }
        if (!_scrolling) return;
        _backX += px;
        _backY += py;
        // near an edge: lift and grip again where there's room
        double tx = _tx + _backX / WidthPts, ty = _ty + _backY / HeightPts;
        if (ty < 0.06 || ty > 0.94 || tx < 0.04 || tx > 0.96)
        {
            await Release();
            _backX = _backY = 0;
        }
    }

    async Task WatchScroll()
    {
        while (_scrolling && _down)
        {
            await Task.Delay(60);
            // lift once the wheel stopped and the finger has come to rest (a resting finger lifts without a fling)
            if (DateTime.UtcNow - _lastWheel > TimeSpan.FromMilliseconds(220) && Math.Abs(_backY) < 0.5 && Math.Abs(_backX) < 0.5)
            {
                await Task.Delay(90);
                await Release();
            }
        }
        _scrolling = false;
    }

    async Task EndScroll()
    {
        if (_scrolling && _down) await Release();
        _scrolling = false;
    }

    // ───────── the motion pump ─────────

    void StartPump()
    {
        StopPump();
        var cts = new CancellationTokenSource();
        _pump = cts;
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                double mag = Math.Sqrt(_backX * _backX + _backY * _backY);
                if (mag < 0.3) { try { await Task.Delay(8, cts.Token); } catch { break; } continue; }

                // slow at the end of a scroll so iOS sees a slow lift, not a flick
                double cap = _scrolling ? (mag < 20 ? 3.0 : 15.4) : 84.0;
                var (units, pts) = Pick(Math.Min(mag, cap));
                if (units == 0) { _backX = _backY = 0; continue; }
                double ux = _backX / mag, uy = _backY / mag;
                int dx = (int)Math.Round(units * ux), dy = (int)Math.Round(units * uy);
                if (dx == 0 && dy == 0) { _backX = _backY = 0; continue; }

                await _gate.WaitAsync();
                try { await _hid.Relative(dx, dy, 0); }
                finally { _gate.Release(); }

                // what that report actually moved, in points, by axis
                double moved = pts * Math.Sqrt(dx * dx + dy * dy) / units;
                double mx = moved * dx / Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy)), my = moved * dy / Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                _backX -= mx; _backY -= my;
                _tx = Clamp(_tx + mx / WidthPts); _ty = Clamp(_ty + my / HeightPts);
            }
        });
    }

    void StopPump() { _pump?.Cancel(); _pump = null; }

    async Task Drain(TimeSpan max)
    {
        var until = DateTime.UtcNow + max;
        while (DateTime.UtcNow < until && Math.Sqrt(_backX * _backX + _backY * _backY) >= 0.3) await Task.Delay(10);
    }

    /// The largest report whose movement doesn't overshoot.
    (int Units, double Pts) Pick(double wantPts)
    {
        (int, double) best = (0, 0);
        foreach (var (u, p) in Table)
        {
            double pp = p * SpeedFactor;
            if (pp <= wantPts + 0.05) best = (u, pp); else break;
        }
        return best;
    }

    static double Clamp(double v) => Math.Clamp(v, 0, 1);
}
