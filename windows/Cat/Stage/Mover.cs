using System;
using System.Windows;

namespace DynamicIsland.Stage;

/// <summary>
/// Where a character's feet are and how they move: standing on a ledge (riding along when its window moves),
/// or in the air under gravity until it lands on the first ledge it falls onto. Fliers just set X/Y themselves.
/// </summary>
public sealed class Mover
{
    public double X, Y, Vx, Vy;
    public double Gravity = 2600;
    public Ledge? On { get; private set; }
    double _relX;

    public bool Grounded => On != null;

    /// Fired when it lands, with the speed it hit at.
    public event Action<double>? Landed;
    /// Fired when the ledge it stood on vanished (window closed, page scrolled).
    public event Action? LostFooting;

    public void Stand(Ledge l)
    {
        On = l;
        Y = l.Y;
        Vx = Vy = 0;
        X = Math.Clamp(X, l.X0 + 2, l.X1 - 2);
        _relX = l.Kind == LedgeKind.Ground ? X : X - l.OriginX;
    }

    public void Launch(double vx, double vy)
    {
        On = null;
        Vx = vx; Vy = vy;
    }

    /// Lift off for controlled flight (no gravity: the owner moves X/Y).
    public void TakeOff() { On = null; Vx = Vy = 0; }

    /// Walk along the ledge. Returns false (and doesn't move) if that would step off it.
    public bool Walk(double dx, double margin = 14)
    {
        if (On == null) { X += dx; return true; }
        double nx = X + dx;
        if (!On.Contains(nx, margin)) return false;
        X = nx;
        _relX += dx;
        return true;
    }

    /// Gravity, landing, and riding moving windows. Call every frame unless flying.
    public void Step(double dt)
    {
        var wa = SystemParameters.WorkArea;
        if (On != null)
        {
            var l = Ledges.Track(On, _relX, out double nx);
            if (l == null)
            {
                On = null; Vx = 0; Vy = 0;
                LostFooting?.Invoke();
            }
            else
            {
                On = l;
                X = nx;
                Y = l.Y;
            }
            return;
        }

        double y0 = Y;
        Vy += Gravity * dt;
        Vy = Math.Min(Vy, 2400);
        X += Vx * dt;
        Y += Vy * dt;
        if (X < wa.Left + 20) { X = wa.Left + 20; Vx = Math.Abs(Vx) * 0.5; }
        if (X > wa.Right - 20) { X = wa.Right - 20; Vx = -Math.Abs(Vx) * 0.5; }
        if (Y < wa.Top + 40 && Vy < 0) { Y = wa.Top + 40; Vy = 0; }
        if (Vy > 0)
        {
            var land = Ledges.Landing(X, y0, Y) ?? (Y >= Ledges.Ground.Y ? Ledges.Ground : null);
            if (land != null)
            {
                double impact = Vy;
                Stand(land);
                Landed?.Invoke(impact);
            }
        }
    }

    /// Put it straight onto whatever is under a point (used after flying or teleporting).
    public void SettleAt(double x, double y)
    {
        X = x;
        var l = Ledges.Below(x, y);
        if (Math.Abs(l.Y - y) < 3) Stand(l);
        else { Y = y; Launch(0, 0); }
    }

    public Point Feet => new(X, Y);
}
