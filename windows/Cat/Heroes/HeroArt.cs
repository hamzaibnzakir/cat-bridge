using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Stage;

namespace DynamicIsland.Heroes;

/// <summary>The four original heroes. (Our own characters, inspired by classic power sets.)</summary>
public enum HeroKind { Jet, Zip, Warden, Boulder }

/// <summary>
/// A pose for the stick-figure rig, in degrees. Leg/arm angles are measured from "straight down along the body",
/// positive = toward where the hero faces. Knees bend backward, elbows forward.
/// </summary>
public struct Rig
{
    public double Lean, Head, LHip, LKnee, RHip, RKnee, LSh, LEl, RSh, REl;

    public Rig(double lean, double head, double lHip, double lKnee, double rHip, double rKnee, double lSh, double lEl, double rSh, double rEl)
    {
        Lean = lean; Head = head; LHip = lHip; LKnee = lKnee; RHip = rHip; RKnee = rKnee; LSh = lSh; LEl = lEl; RSh = rSh; REl = rEl;
    }

    public static Rig Lerp(Rig a, Rig b, double t)
    {
        double L(double x, double y) => x + (y - x) * t;
        return new Rig(L(a.Lean, b.Lean), L(a.Head, b.Head), L(a.LHip, b.LHip), L(a.LKnee, b.LKnee), L(a.RHip, b.RHip), L(a.RKnee, b.RKnee),
            L(a.LSh, b.LSh), L(a.LEl, b.LEl), L(a.RSh, b.RSh), L(a.REl, b.REl));
    }
}

/// <summary>What a hero looks like: proportions and colours.</summary>
public sealed class HeroLook
{
    public HeroKind Kind;
    public string Id = "", Name = "", Title = "", Blurb = "";
    public double Thigh, Shin, Torso, ShoulderW, HipW, HeadR, Upper, Fore, Limb;
    public Color Suit, SuitDark, Trim, Skin, Power, Outline, Boot, Glove, Legs;

    public double LegLen => Thigh + Shin;
    public double Height => LegLen + Torso + HeadR * 2;

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly HeroLook[] All =
    {
        new()
        {
            Kind = HeroKind.Jet, Id = "jet", Name = "Jet", Title = "Armoured flyer",
            Blurb = "Flies on boot thrusters, fires palm beams and micro-missiles.",
            Thigh = 15, Shin = 15, Torso = 24, ShoulderW = 17, HipW = 12, HeadR = 8.6, Upper = 13, Fore = 13, Limb = 6.6,
            Suit = C("#4A5566"), SuitDark = C("#2A313D"), Trim = C("#C9D3DF"), Skin = C("#C9D3DF"), Power = C("#3DE8FF"),
            Outline = C("#12161D"), Boot = C("#8E9BAE"), Glove = C("#8E9BAE"), Legs = C("#4A5566"),
        },
        new()
        {
            Kind = HeroKind.Zip, Id = "zip", Name = "Zip", Title = "Speedster",
            Blurb = "Runs faster than you can see, throws lightning and leaves afterimages.",
            Thigh = 15, Shin = 16, Torso = 22, ShoulderW = 14, HipW = 10, HeadR = 8, Upper = 12, Fore = 12, Limb = 5.6,
            Suit = C("#7444FF"), SuitDark = C("#4B24C9"), Trim = C("#FFFFFF"), Skin = C("#F0C6A4"), Power = C("#5CF4FF"),
            Outline = C("#160C33"), Boot = C("#E8F7FF"), Glove = C("#E8F7FF"), Legs = C("#7444FF"),
        },
        new()
        {
            Kind = HeroKind.Warden, Id = "warden", Name = "Warden", Title = "Mystic",
            Blurb = "Levitates, opens portals, casts arcane bolts and raises shields.",
            Thigh = 15, Shin = 15, Torso = 24, ShoulderW = 15, HipW = 12, HeadR = 8.6, Upper = 13, Fore = 13, Limb = 6,
            Suit = C("#3D2163"), SuitDark = C("#22113D"), Trim = C("#F2C14E"), Skin = C("#E5B993"), Power = C("#48F5B4"),
            Outline = C("#0E0718"), Boot = C("#241635"), Glove = C("#F2C14E"), Legs = C("#2B1846"),
        },
        new()
        {
            Kind = HeroKind.Boulder, Id = "boulder", Name = "Boulder", Title = "Strongman",
            Blurb = "Super strength: ground-pound shockwaves, huge leaps and thrown rocks.",
            Thigh = 14, Shin = 14, Torso = 27, ShoulderW = 26, HipW = 16, HeadR = 9, Upper = 15, Fore = 15, Limb = 9.6,
            Suit = C("#8E949E"), SuitDark = C("#61666F"), Trim = C("#FF8A3D"), Skin = C("#8E949E"), Power = C("#FF8A3D"),
            Outline = C("#24262B"), Boot = C("#6E737C"), Glove = C("#9DA3AC"), Legs = C("#2E3F69"),
        },
    };

    public static HeroLook For(string id) => Array.Find(All, l => l.Id == id) ?? All[0];
}

/// <summary>Named poses. Some are animated by a phase (walk/run cycles, swinging legs).</summary>
public static class Poses
{
    public static Rig Get(string name, double ph, HeroKind k)
    {
        double s = Math.Sin(ph), c = Math.Cos(ph);
        switch (name)
        {
            case "walk":
                return new Rig(5, 0, 26 * s, 12 + 30 * Math.Max(0, c), -26 * s, 12 + 30 * Math.Max(0, -c), -24 * s, 18, 24 * s, 18);
            case "run":
            {
                double lean = k == HeroKind.Zip ? 30 : k == HeroKind.Boulder ? 12 : 18;
                return new Rig(lean, -lean * 0.4, 52 * s, 24 + 70 * Math.Max(0, c), -52 * s, 24 + 70 * Math.Max(0, -c), -58 * s, 85, 58 * s, 85);
            }
            case "crouch": return new Rig(14, -6, 50, 100, 38, 90, 20, 60, 30, 60);
            case "air": return new Rig(4, 0, 46, 85, 14, 46, 135, 15, 118, 25);
            case "fall": return new Rig(-8, 6, 22 + 8 * s, 30, -12 - 8 * s, 22, 160 + 12 * s, 20, 150 - 12 * s, 25);
            case "fly": return new Rig(74, -60, -6, 8, 6, 16, 22, 12, 172, 0);
            case "hover": return new Rig(3, 0, 4, 10 + 4 * s, -4, 6, 26, 42, 24, 42);
            case "beam": return new Rig(-4, 2, -18, 8, 22, 12, 72, 34, 90, 0);
            case "missiles": return new Rig(-6, -4, -14, 6, 16, 10, 128, 10, 128, 10);
            case "windup": return new Rig(-8, 0, -18, 10, 24, 22, 58, 70, -40, 100);
            case "punch": return new Rig(16, -4, -28, 10, 38, 44, 36, 110, 92, 0);
            case "kick": return new Rig(-14, 8, -10, 10, 92, 0, 50, 80, -20, 60);
            case "cast": return new Rig(0, -2, -12, 6, 14, 8, 80, 12, 96, 4);
            case "raise": return new Rig(-4, -10, -10, 6, 10, 6, 152, 18, 160, 14);
            case "meditate": return new Rig(0, 0, 84, 152, 78, 150, 30, 62, 34, 60);
            case "smash-up": return new Rig(-10, -10, -20, 16, 24, 24, 176, 30, 172, 30);
            case "smash": return new Rig(32, 10, 40, 92, 30, 82, 70, 0, 66, 0);
            case "throw-up": return new Rig(-12, -6, -22, 10, 26, 24, 40, 60, 170, 40);
            case "throw": return new Rig(18, 0, -26, 10, 36, 40, 10, 40, 100, 0);
            case "hit": return new Rig(-24, -16, 16, 22, -16, 12, 124, 30, 140, 34);
            case "dizzy": return new Rig(-10, -10 + 10 * s, 100, 20, 94, 24, -32, 20, -26, 24);
            case "edge": return new Rig(-2, 0, 82, 78 + 16 * s, 76, 86 - 16 * s, -14, 26, -8, 30);
            case "sit": return new Rig(-4, 0, 84, 92, 80, 88, 20, 40, 26, 40);
            case "sleep": return new Rig(24, 24, 118, 10, 114, 6, 30, 40, 34, 44);
            case "victory": return new Rig(-4, -8, -14, 6, 14, 6, 34, 112, 172, 0);
            case "wave": return new Rig(0, -4, -6, 4, 6, 4, -10, 14, 150 + 18 * s, 30);
            case "held": return new Rig(0, 6, 8 + 10 * s, 16, -8 - 10 * s, 20, 168, 10, 160, 18);
            case "flex": return new Rig(0, -6, -14, 6, 14, 6, 90, 120, 90, 120);
            case "land": return new Rig(10, 4, 44, 90, 36, 84, 40, 40, 50, 40);
            case "dodge": return new Rig(-30, -10, -30, 30, 20, 40, 40, 80, 60, 80);
            case "block": return new Rig(-6, -8, -18, 12, 20, 16, 110, 60, 120, 50);
            default: // idle
                return k == HeroKind.Boulder
                    ? new Rig(2, 0, -8, 6, 10, 6, 14, 26, 18, 24)
                    : new Rig(2, 0, -5, 4, 7, 4, -8, 16, 10, 14);
        }
    }

    /// Poses where the hips rest on the ledge instead of the feet.
    public static bool Seated(string name) => name is "edge" or "sit" or "sleep" or "dizzy";
}

/// <summary>
/// Draws one hero each frame: the rig, costume details, powers (thrusters, glows, sparks, aura), afterimages and
/// little particles. Local origin is the hero's feet; the hero faces right unless flipped.
/// </summary>
public sealed class HeroCanvas : FrameworkElement
{
    public readonly HeroLook Look;
    public string Pose = "idle";
    public double PoseSpeed = 14;
    public double Phase, T;
    public bool FacingRight = true, Grounded = true;
    /// Feet position inside this element.
    public Point Origin;
    /// Power flags for this frame.
    public bool Thrust, Charge, Aura, Sparks, Flash;
    public double Speed; // px/s, for capes and streaks
    public double Opacity01 = 1, Squash = 1;

    Rig _cur;
    readonly List<(Vector offset, Rig rig, bool right, double age)> _ghosts = new();
    readonly List<Particle> _parts = new();
    readonly Random _rnd = new();

    struct Particle { public double X, Y, Vx, Vy, Age, Life, Size; public Color C; public char Kind; }

    public HeroCanvas(HeroLook look)
    {
        Look = look;
        _cur = Poses.Get("idle", 0, look.Kind);
        IsHitTestVisible = true;
    }

    /// Leave an afterimage at the hero's current spot (offset is where it was relative to now, in screen DIPs).
    public void AddGhost(Vector offset) => _ghosts.Add((offset, _cur, FacingRight, 0));
    public void ShiftGhosts(Vector by)
    {
        for (int i = 0; i < _ghosts.Count; i++) { var g = _ghosts[i]; g.offset -= by; _ghosts[i] = g; }
    }

    public void Burst(char kind, int n, Color c, double spread = 1)
    {
        for (int i = 0; i < n; i++)
        {
            double a = _rnd.NextDouble() * Math.PI * 2, v = (40 + _rnd.NextDouble() * 120) * spread;
            _parts.Add(new Particle
            {
                X = 0, Y = -Look.Height * 0.5, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v - 60, Life = 0.6 + _rnd.NextDouble() * 0.5,
                Size = 1.5 + _rnd.NextDouble() * 2.5, C = c, Kind = kind,
            });
        }
    }

    public void Dust(int n)
    {
        for (int i = 0; i < n; i++)
            _parts.Add(new Particle { X = _rnd.Next(-12, 12), Y = -2, Vx = _rnd.Next(-120, 120), Vy = _rnd.Next(-70, -20), Life = 0.5 + _rnd.NextDouble() * 0.3, Size = 3 + _rnd.NextDouble() * 4, C = Color.FromRgb(0xC9, 0xB8, 0xA0), Kind = 'd' });
    }

    public void Zzz() => _parts.Add(new Particle { X = 10, Y = -Look.Height * 0.8, Vx = 14, Vy = -22, Life = 1.8, Size = 10, C = Color.FromRgb(0xA9, 0xB8, 0xF0), Kind = 'z' });
    public void Note(char kind, Color c) => _parts.Add(new Particle { X = 0, Y = -Look.Height - 6, Vx = _rnd.Next(-20, 20), Vy = -30, Life = 1.2, Size = 7, C = c, Kind = kind });
    public void Stars() { for (int i = 0; i < 3; i++) _parts.Add(new Particle { X = 0, Y = -Look.Height - 2, Vx = 0, Vy = 0, Age = i * 0.7, Life = 99, Size = 3.5, C = Colors.Gold, Kind = 's' }); }
    public void ClearStars() => _parts.RemoveAll(p => p.Kind == 's');

    public void Advance(double dt)
    {
        T += dt;
        var target = Poses.Get(Pose, Phase, Look.Kind);
        _cur = Rig.Lerp(_cur, target, 1 - Math.Exp(-dt * PoseSpeed));
        for (int i = _ghosts.Count - 1; i >= 0; i--)
        {
            var g = _ghosts[i];
            g.age += dt;
            if (g.age > 0.32) _ghosts.RemoveAt(i); else _ghosts[i] = g;
        }
        for (int i = _parts.Count - 1; i >= 0; i--)
        {
            var p = _parts[i];
            p.Age += dt;
            if (p.Age > p.Life) { _parts.RemoveAt(i); continue; }
            if (p.Kind == 's') { _parts[i] = p; continue; }
            p.X += p.Vx * dt; p.Y += p.Vy * dt;
            if (p.Kind is 'd' or 'k') p.Vy += 300 * dt;
            p.Vx *= Math.Exp(-dt * 2);
            _parts[i] = p;
        }
        // sparks crackle around a speedster in motion
        if (Sparks && _rnd.NextDouble() < dt * 22)
            _parts.Add(new Particle { X = _rnd.Next(-16, 16), Y = -_rnd.Next(6, (int)Look.Height), Vx = -Speed * 0.1, Vy = 0, Life = 0.16, Size = 7, C = Look.Power, Kind = 'l' });
    }

    // ───────── drawing ─────────

    protected override void OnRender(DrawingContext dc)
    {
        var L = Look;
        // ground shadow
        if (Grounded)
            dc.DrawEllipse(Fx.B(Color.FromArgb(70, 0, 0, 0)), null, new Point(Origin.X, Origin.Y + 1), L.HipW * 1.3, 3.4);

        // afterimages
        foreach (var g in _ghosts)
        {
            double a = 0.42 * (1 - g.age / 0.32);
            Figure(dc, new Point(Origin.X + g.offset.X, Origin.Y + g.offset.Y), g.rig, g.right, L.Power, a);
        }

        if (Aura)
        {
            // a turning rune circle under a mystic
            var c = new Point(Origin.X, Origin.Y + 2);
            dc.DrawEllipse(Fx.B(L.Power, 0.1), Fx.Pen(L.Power, 1.6, 0.8), c, 26, 6);
            for (int i = 0; i < 10; i++)
            {
                double a0 = T * 1.6 + i * Math.PI / 5;
                dc.DrawLine(Fx.Pen(L.Trim, 1.4, 0.8), new Point(c.X + Math.Cos(a0) * 21, c.Y + Math.Sin(a0) * 4.6), new Point(c.X + Math.Cos(a0 + 0.3) * 21, c.Y + Math.Sin(a0 + 0.3) * 4.6));
            }
        }

        Figure(dc, Origin, _cur, FacingRight, null, Opacity01);

        foreach (var p in _parts)
        {
            double a = Math.Max(0, 1 - p.Age / p.Life);
            var at = new Point(Origin.X + p.X * (FacingRight ? 1 : -1), Origin.Y + p.Y);
            switch (p.Kind)
            {
                case 'z':
                {
                    var ft = new FormattedText("z", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, p.Size + p.Age * 5, Fx.B(p.C, a), 1.25);
                    dc.DrawText(ft, at);
                    break;
                }
                case 's':
                {
                    double ang = T * 4 + p.Age * 2.1;
                    var sp = new Point(Origin.X + Math.Cos(ang) * 13, Origin.Y + p.Y + Math.Sin(ang) * 3.5);
                    DrawStar(dc, sp, p.Size, p.C);
                    break;
                }
                case 'l':
                {
                    var pts = new[] { at, new Point(at.X + 3, at.Y + 3), new Point(at.X - 1, at.Y + 5), new Point(at.X + 4, at.Y + 9) };
                    for (int i = 1; i < pts.Length; i++) dc.DrawLine(Fx.Pen(p.C, 1.5, a), pts[i - 1], pts[i]);
                    break;
                }
                case 'h': CatArt.DrawHeart(dc, at, 4.5, p.C, a); break;
                case '!':
                {
                    var ft = new FormattedText("!", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, 15, Fx.B(p.C, a), 1.25);
                    dc.DrawText(ft, new Point(at.X - 3, at.Y - 8));
                    break;
                }
                case '♪':
                {
                    var ft = new FormattedText("♪", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, 13, Fx.B(p.C, a), 1.25);
                    dc.DrawText(ft, at);
                    break;
                }
                default:
                    dc.DrawEllipse(Fx.B(p.C, a * (p.Kind == 'd' ? 0.6 : 0.9)), null, at, p.Size * (p.Kind == 'd' ? 1 + p.Age : 1), p.Size * (p.Kind == 'd' ? 1 + p.Age : 1));
                    break;
            }
        }
    }

    static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    static Vector Dir(double deg) { double r = deg * Math.PI / 180; return new Vector(Math.Sin(r), Math.Cos(r)); }

    /// The whole hero. ghost = draw as a flat tinted silhouette (afterimage).
    void Figure(DrawingContext dc, Point origin, Rig r, bool right, Color? ghost, double alpha)
    {
        if (alpha <= 0.01) return;
        var L = Look;
        dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
        if (!right) dc.PushTransform(new ScaleTransform(-1, 1));
        if (Squash != 1 && ghost == null) dc.PushTransform(new ScaleTransform(1 / Squash, Squash));
        if (alpha < 1) dc.PushOpacity(alpha);

        Color Col(Color c) => ghost ?? c;
        Color Dark(Color c) => ghost ?? Fx.Mix(c, Colors.Black, 0.28);
        var outline = ghost ?? L.Outline;

        // joints
        double lean = r.Lean;
        var up = new Vector(Math.Sin(lean * Math.PI / 180), -Math.Cos(lean * Math.PI / 180));
        var nrm = new Vector(-up.Y, up.X); // forward across the chest
        var lHip = Dir(r.LHip - lean); var lShin = Dir(r.LHip - r.LKnee - lean);
        var rHip = Dir(r.RHip - lean); var rShin = Dir(r.RHip - r.RKnee - lean);
        double pelvisY;
        bool seated = Poses.Seated(Pose) && ghost == null;
        if (seated) pelvisY = -L.Limb * 0.55;
        else if (Grounded) pelvisY = -Math.Max(L.Thigh * lHip.Y + L.Shin * lShin.Y, L.Thigh * rHip.Y + L.Shin * rShin.Y) - 1;
        else pelvisY = -L.LegLen * 0.96;
        var pelvis = new Point(0, pelvisY);
        var neck = pelvis + up * L.Torso;
        var shoulder = neck - up * L.Torso * 0.12;
        var head = neck + RotUp(lean + r.Head) * L.HeadR * 1.02;

        Point lKnee = pelvis - nrm * L.HipW * 0.12 + lHip * L.Thigh, lFoot = lKnee + lShin * L.Shin;
        Point rKnee = pelvis + nrm * L.HipW * 0.12 + rHip * L.Thigh, rFoot = rKnee + rShin * L.Shin;
        var lUp = Dir(r.LSh - lean); var lFo = Dir(r.LSh + r.LEl - lean);
        var rUp = Dir(r.RSh - lean); var rFo = Dir(r.RSh + r.REl - lean);
        Point lSh = shoulder - nrm * L.ShoulderW * 0.18, rSh = shoulder + nrm * L.ShoulderW * 0.18;
        Point lEl = lSh + lUp * L.Upper, lHand = lEl + lFo * L.Fore;
        Point rEl = rSh + rUp * L.Upper, rHand = rEl + rFo * L.Fore;

        // cape behind everything
        if (L.Kind == HeroKind.Warden)
        {
            double flutter = Math.Sin(T * 5) * 3 + Math.Min(26, Speed * 0.04);
            var top1 = neck - nrm * L.ShoulderW * 0.42;
            var top2 = neck + nrm * L.ShoulderW * 0.2;
            var bottom = pelvis - up * L.LegLen * 0.82 - nrm * (10 + flutter);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(top2, true, true);
                ctx.LineTo(top1, true, true);
                ctx.QuadraticBezierTo(top1 - nrm * (8 + flutter * 0.6) - up * L.Torso * 0.5, bottom, true, true);
                ctx.QuadraticBezierTo(bottom + nrm * 10 + up * 3, pelvis - up * L.LegLen * 0.7 + nrm * 4, true, true);
            }
            dc.DrawGeometry(Fx.B(Col(Fx.Mix(L.Suit, Colors.Black, 0.45))), Fx.Pen(outline, 1.4, 1), g);
        }

        // far limbs (darker)
        Limb(dc, pelvis - nrm * L.HipW * 0.12, lKnee, lFoot, L.Limb, Dark(L.Legs), Dark(L.Boot), outline, ghost);
        Foot(dc, lFoot, lShin, Dark(L.Boot), outline);
        Limb(dc, lSh, lEl, lHand, L.Limb * 0.9, Dark(L.Suit), Dark(L.Glove), outline, ghost);
        Hand(dc, lHand, Dark(L.Glove), outline);

        // robe skirt for the mystic, shorts for the strongman
        if (L.Kind == HeroKind.Warden && ghost == null)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(pelvis + nrm * L.HipW * 0.6 + up * 3, true, true);
                ctx.LineTo(pelvis - nrm * L.HipW * 0.6 + up * 3, true, true);
                ctx.LineTo(Mid(pelvis, lKnee) - nrm * 5 + (lKnee - pelvis) * 0.45, true, true);
                ctx.LineTo(Mid(pelvis, rKnee) + nrm * 5 + (rKnee - pelvis) * 0.45, true, true);
            }
            dc.DrawGeometry(Fx.B(L.Suit), Fx.Pen(outline, 1.3, 1), g);
        }

        // near leg
        Limb(dc, pelvis + nrm * L.HipW * 0.12, rKnee, rFoot, L.Limb, Col(L.Legs), Col(L.Boot), outline, ghost);
        Foot(dc, rFoot, rShin, Col(L.Boot), outline);

        // torso
        Torso(dc, pelvis, neck, up, nrm, ghost, outline);

        // head
        Head(dc, head, lean + r.Head, ghost, outline);

        // near arm
        Limb(dc, rSh, rEl, rHand, L.Limb * 0.95, Col(L.Suit), Col(L.Glove), outline, ghost);
        Hand(dc, rHand, Col(L.Glove), outline);

        if (ghost == null)
        {
            if (Charge)
            {
                double pulse = 1 + 0.25 * Math.Sin(T * 30);
                Fx.Glow(dc, rHand, L.Power, 9 * pulse, 1);
                if (L.Kind is HeroKind.Warden or HeroKind.Zip) Fx.Glow(dc, lHand, L.Power, 7 * pulse, 0.9);
            }
            if (Thrust)
            {
                Flame(dc, lFoot, lShin, 0.85);
                Flame(dc, rFoot, rShin, 1);
                if (Pose == "hover") { Flame(dc, lHand, lFo, 0.5); Flame(dc, rHand, rFo, 0.55); }
            }
            if (Flash) dc.DrawEllipse(Fx.B(Colors.White, 0.55), null, new Point(0, -L.Height * 0.5), L.Height * 0.42, L.Height * 0.55);
        }

        if (alpha < 1) dc.Pop();
        if (Squash != 1 && ghost == null) dc.Pop();
        if (!right) dc.Pop();
        dc.Pop();
    }

    static Vector RotUp(double deg) { double r = deg * Math.PI / 180; return new Vector(Math.Sin(r), -Math.Cos(r)); }
    static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    void Limb(DrawingContext dc, Point a, Point b, Point c, double w, Color col, Color end, Color outline, Color? ghost)
    {
        var o = Fx.Pen(outline, w + 2.6, 1);
        dc.DrawLine(o, a, b); dc.DrawLine(o, b, c);
        var f = Fx.Pen(col, w, 1);
        dc.DrawLine(f, a, b); dc.DrawLine(f, b, c);
        if (ghost == null)
        {
            // boot / glove on the lower half
            var mid = new Point(b.X + (c.X - b.X) * 0.45, b.Y + (c.Y - b.Y) * 0.45);
            dc.DrawLine(Fx.Pen(end, w, 1), mid, c);
            // a soft highlight along the limb
            dc.DrawLine(Fx.Pen(Colors.White, w * 0.28, 0.16), new Point(a.X - 0.6, a.Y), new Point(b.X - 0.6, b.Y));
        }
    }

    void Hand(DrawingContext dc, Point p, Color c, Color outline)
    {
        double s = Look.Limb * (Look.Kind == HeroKind.Boulder ? 0.75 : 0.62);
        dc.DrawEllipse(Fx.B(c), Fx.Pen(outline, 1.3, 1), p, s, s);
    }

    void Foot(DrawingContext dc, Point ankle, Vector shin, Color c, Color outline)
    {
        var fwd = new Vector(shin.Y, -shin.X);
        var toe = ankle + fwd * Look.Limb * 1.15 + shin * 1.2;
        dc.DrawLine(Fx.Pen(outline, Look.Limb + 2.4, 1), ankle, toe);
        dc.DrawLine(Fx.Pen(c, Look.Limb, 1), ankle, toe);
    }

    void Flame(DrawingContext dc, Point at, Vector dir, double k)
    {
        double len = (13 + _rnd.NextDouble() * 7) * k;
        var tip = at + dir * len;
        var n = new Vector(-dir.Y, dir.X) * 3.6 * k;
        Fx.Glow(dc, at + dir * 4, Look.Power, 11 * k, 0.8);
        var outer = new StreamGeometry();
        using (var ctx = outer.Open()) { ctx.BeginFigure(at + n * 1.3, true, true); ctx.LineTo(tip, true, true); ctx.LineTo(at - n * 1.3, true, true); }
        outer.Freeze();
        dc.DrawGeometry(Fx.B(Color.FromRgb(0xFF, 0xA8, 0x3C), 0.75), null, outer);
        var inner = new StreamGeometry();
        using (var ctx = inner.Open()) { ctx.BeginFigure(at + n * 0.6, true, true); ctx.LineTo(at + dir * len * 0.6, true, true); ctx.LineTo(at - n * 0.6, true, true); }
        inner.Freeze();
        dc.DrawGeometry(Fx.B(Colors.White, 0.95), null, inner);
    }

    void Torso(DrawingContext dc, Point pelvis, Point neck, Vector up, Vector nrm, Color? ghost, Color outline)
    {
        var L = Look;
        double sw = L.ShoulderW / 2, hw = L.HipW / 2;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(neck - nrm * sw, true, true);
            ctx.QuadraticBezierTo(neck + up * 3, neck + nrm * sw, true, true);
            ctx.QuadraticBezierTo(Mid(neck, pelvis) + nrm * (sw * 0.85), pelvis + nrm * hw, true, true);
            ctx.LineTo(pelvis - nrm * hw, true, true);
            ctx.QuadraticBezierTo(Mid(neck, pelvis) - nrm * (sw * 0.85), neck - nrm * sw, true, true);
        }
        g.Freeze();
        Brush fill;
        if (ghost is Color gc) fill = Fx.B(gc);
        else
        {
            var lg = new LinearGradientBrush(Fx.Mix(L.Suit, Colors.White, 0.16), L.SuitDark, new Point(0, 0), new Point(1, 1));
            lg.Freeze();
            fill = lg;
        }
        dc.DrawGeometry(fill, Fx.Pen(outline, 1.5, 1), g);
        if (ghost != null) return;

        var chest = pelvis + up * L.Torso * 0.66;
        // belt
        dc.DrawLine(Fx.Pen(L.Kind == HeroKind.Boulder ? L.Legs : L.Trim, 2.4, 0.9), pelvis + up * 3 - nrm * hw * 0.95, pelvis + up * 3 + nrm * hw * 0.95);
        switch (L.Kind)
        {
            case HeroKind.Jet:
            {
                // chest plates and the glowing core
                dc.DrawLine(Fx.Pen(L.Trim, 1.2, 0.5), chest - nrm * sw * 0.8 + up * 2, chest + nrm * sw * 0.8 + up * 2);
                Fx.Glow(dc, chest, L.Power, 8.5 + Math.Sin(T * 3) * 1.2, 0.9);
                dc.DrawGeometry(Fx.B(Colors.White), Fx.Pen(L.Power, 1.2, 1), Hex(chest, 3.2));
                break;
            }
            case HeroKind.Zip:
            {
                // double chevron and side stripes
                for (int i = 0; i < 2; i++)
                {
                    var c = chest + nrm * (i * 3.2 - 2.4);
                    dc.DrawLine(Fx.Pen(L.Power, 1.8, 1), c - up * 3.4, c + nrm * 2.6);
                    dc.DrawLine(Fx.Pen(L.Power, 1.8, 1), c + nrm * 2.6, c + up * 3.4);
                }
                dc.DrawLine(Fx.Pen(L.Trim, 1.2, 0.8), neck - nrm * sw * 0.9, pelvis - nrm * hw * 0.9);
                break;
            }
            case HeroKind.Warden:
            {
                // gold clasp and collar
                dc.DrawLine(Fx.Pen(L.Trim, 1.6, 1), neck - nrm * sw * 0.9, neck + nrm * sw * 0.9);
                var clasp = neck - up * 3;
                dc.DrawEllipse(Fx.B(L.Trim), Fx.Pen(L.Outline, 1, 1), clasp, 3, 3);
                dc.DrawEllipse(Fx.B(L.Power), null, clasp, 1.5, 1.5);
                dc.DrawLine(Fx.Pen(L.Trim, 1, 0.8), clasp, pelvis + up * 4);
                break;
            }
            case HeroKind.Boulder:
            {
                // glowing cracks across the rock
                var crack = Fx.Pen(L.Power, 1.4, 0.75 + 0.25 * Math.Sin(T * 2));
                dc.DrawLine(crack, chest - nrm * sw * 0.6, chest + up * 2);
                dc.DrawLine(crack, chest + up * 2, chest + nrm * sw * 0.5 - up * 3);
                dc.DrawLine(crack, chest - up * 6 - nrm * 2, chest - up * 10 + nrm * 4);
                break;
            }
        }
    }

    void Head(DrawingContext dc, Point c, double angle, Color? ghost, Color outline)
    {
        var L = Look;
        double R = L.HeadR;
        dc.PushTransform(new RotateTransform(angle, c.X, c.Y));
        if (ghost is Color gc)
        {
            dc.DrawEllipse(Fx.B(gc), null, c, R, R);
            dc.Pop();
            return;
        }
        var ol = Fx.Pen(outline, 1.5, 1);
        switch (L.Kind)
        {
            case HeroKind.Jet:
            {
                var helm = new RadialGradientBrush(Fx.Mix(L.Trim, Colors.White, 0.3), L.Suit) { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.45, 0.4) };
                helm.Freeze();
                dc.DrawEllipse(helm, ol, c, R, R * 1.05);
                // faceplate
                var plate = new StreamGeometry();
                using (var ctx = plate.Open())
                {
                    ctx.BeginFigure(new Point(c.X + R * 0.05, c.Y - R * 0.55), true, true);
                    ctx.QuadraticBezierTo(new Point(c.X + R * 1.1, c.Y - R * 0.5), new Point(c.X + R * 0.95, c.Y + R * 0.3), true, true);
                    ctx.QuadraticBezierTo(new Point(c.X + R * 0.7, c.Y + R * 1.0), new Point(c.X + R * 0.1, c.Y + R * 0.95), true, true);
                }
                plate.Freeze();
                dc.DrawGeometry(Fx.B(L.Trim), Fx.Pen(outline, 1.1, 1), plate);
                // visor
                var visor = new Rect(c.X + R * 0.18, c.Y - R * 0.22, R * 0.8, R * 0.26);
                Fx.Glow(dc, new Point(visor.X + visor.Width * 0.6, visor.Y + visor.Height / 2), L.Power, R * 0.9, 0.7);
                dc.DrawRoundedRectangle(Fx.B(Fx.Mix(L.Power, Colors.White, 0.4)), null, visor, R * 0.12, R * 0.12);
                // crest
                dc.DrawLine(Fx.Pen(L.SuitDark, 1.6, 1), new Point(c.X - R * 0.6, c.Y - R * 0.75), new Point(c.X + R * 0.1, c.Y - R * 1.02));
                dc.DrawEllipse(Fx.B(L.SuitDark), null, new Point(c.X - R * 0.25, c.Y + R * 0.05), R * 0.24, R * 0.24);
                break;
            }
            case HeroKind.Zip:
            {
                dc.DrawEllipse(Fx.B(L.Skin), ol, c, R, R);
                // cowl over the top and back
                var cowl = new StreamGeometry();
                using (var ctx = cowl.Open())
                {
                    ctx.BeginFigure(new Point(c.X + R * 0.85, c.Y - R * 0.2), true, true);
                    ctx.ArcTo(new Point(c.X - R * 0.4, c.Y + R * 0.9), new Size(R, R), 0, true, SweepDirection.Counterclockwise, true, true);
                    ctx.LineTo(new Point(c.X - R * 0.05, c.Y + R * 0.2), true, true);
                }
                cowl.Freeze();
                dc.DrawGeometry(Fx.B(L.Suit), Fx.Pen(outline, 1.1, 1), cowl);
                // swept white streaks trailing back
                var hair = Fx.Pen(L.Trim, 1.6, 0.95);
                double sw = Math.Min(6, Speed * 0.008);
                dc.DrawLine(hair, new Point(c.X - R * 0.1, c.Y - R * 0.95), new Point(c.X - R * (1.25 + sw * 0.2), c.Y - R * 0.6));
                dc.DrawLine(hair, new Point(c.X - R * 0.5, c.Y - R * 0.75), new Point(c.X - R * (1.45 + sw * 0.25), c.Y - R * 0.25));
                // goggles
                dc.DrawLine(Fx.Pen(L.SuitDark, 1.6, 1), new Point(c.X - R * 0.7, c.Y - R * 0.2), new Point(c.X + R * 0.5, c.Y - R * 0.1));
                dc.DrawEllipse(Fx.B(L.Power), Fx.Pen(outline, 1.1, 1), new Point(c.X + R * 0.52, c.Y - R * 0.1), R * 0.34, R * 0.24);
                dc.DrawEllipse(Fx.B(Colors.White, 0.85), null, new Point(c.X + R * 0.44, c.Y - R * 0.18), R * 0.09, R * 0.07);
                dc.DrawLine(Fx.Pen(outline, 1, 0.8), new Point(c.X + R * 0.55, c.Y + R * 0.5), new Point(c.X + R * 0.8, c.Y + R * 0.42));
                break;
            }
            case HeroKind.Warden:
            {
                // hood with a peak at the back
                var hood = new StreamGeometry();
                using (var ctx = hood.Open())
                {
                    ctx.BeginFigure(new Point(c.X + R * 1.05, c.Y + R * 0.7), true, true);
                    ctx.QuadraticBezierTo(new Point(c.X + R * 1.2, c.Y - R * 1.1), new Point(c.X - R * 0.2, c.Y - R * 1.2), true, true);
                    ctx.LineTo(new Point(c.X - R * 1.45, c.Y - R * 0.55), true, true);
                    ctx.QuadraticBezierTo(new Point(c.X - R * 1.2, c.Y + R * 0.9), new Point(c.X - R * 0.2, c.Y + R * 1.1), true, true);
                }
                hood.Freeze();
                var hg = new LinearGradientBrush(Fx.Mix(L.Suit, Colors.White, 0.12), L.SuitDark, 90);
                hg.Freeze();
                dc.DrawGeometry(hg, ol, hood);
                // face in shadow, eyes glowing
                dc.DrawEllipse(Fx.B(Color.FromRgb(0x0B, 0x06, 0x12)), Fx.Pen(L.Trim, 1.1, 0.9), new Point(c.X + R * 0.42, c.Y + R * 0.08), R * 0.55, R * 0.72);
                double blink = (T % 4.2) < 0.12 ? 0.2 : 1;
                foreach (double ex in new[] { 0.26, 0.64 })
                {
                    var e = new Point(c.X + R * ex, c.Y - R * 0.02);
                    Fx.Glow(dc, e, L.Power, R * 0.4, 0.8);
                    dc.DrawEllipse(Fx.B(Fx.Mix(L.Power, Colors.White, 0.5)), null, e, R * 0.11, R * 0.11 * blink);
                }
                break;
            }
            case HeroKind.Boulder:
            {
                var rock = new StreamGeometry();
                using (var ctx = rock.Open())
                {
                    ctx.BeginFigure(new Point(c.X - R * 0.9, c.Y - R * 0.6), true, true);
                    ctx.LineTo(new Point(c.X - R * 0.3, c.Y - R * 1.0), true, true);
                    ctx.LineTo(new Point(c.X + R * 0.6, c.Y - R * 0.95), true, true);
                    ctx.LineTo(new Point(c.X + R * 1.05, c.Y - R * 0.35), true, true);
                    ctx.LineTo(new Point(c.X + R * 1.0, c.Y + R * 0.6), true, true);
                    ctx.LineTo(new Point(c.X + R * 0.3, c.Y + R * 1.0), true, true);
                    ctx.LineTo(new Point(c.X - R * 0.7, c.Y + R * 0.85), true, true);
                    ctx.LineTo(new Point(c.X - R * 1.05, c.Y + R * 0.1), true, true);
                }
                rock.Freeze();
                var rg = new RadialGradientBrush(Fx.Mix(L.Suit, Colors.White, 0.2), L.SuitDark) { GradientOrigin = new Point(0.35, 0.3) };
                rg.Freeze();
                dc.DrawGeometry(rg, ol, rock);
                // brow, eyes, a crack
                dc.DrawLine(Fx.Pen(L.SuitDark, 2.6, 1), new Point(c.X + R * 0.05, c.Y - R * 0.3), new Point(c.X + R * 0.95, c.Y - R * 0.25));
                Fx.Glow(dc, new Point(c.X + R * 0.62, c.Y - R * 0.05), L.Power, R * 0.45, 0.8);
                dc.DrawEllipse(Fx.B(Fx.Mix(L.Power, Colors.White, 0.5)), null, new Point(c.X + R * 0.62, c.Y - R * 0.05), R * 0.12, R * 0.1);
                dc.DrawLine(Fx.Pen(L.Power, 1, 0.7), new Point(c.X - R * 0.5, c.Y - R * 0.7), new Point(c.X - R * 0.2, c.Y - R * 0.2));
                dc.DrawLine(Fx.Pen(L.Outline, 1.3, 0.8), new Point(c.X + R * 0.4, c.Y + R * 0.55), new Point(c.X + R * 0.9, c.Y + R * 0.5));
                break;
            }
        }
        dc.Pop();
    }

    static StreamGeometry Hex(Point c, double r)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
            for (int i = 0; i < 6; i++)
            {
                var p = new Point(c.X + Math.Cos(i * Math.PI / 3) * r, c.Y + Math.Sin(i * Math.PI / 3) * r);
                if (i == 0) ctx.BeginFigure(p, true, true); else ctx.LineTo(p, true, true);
            }
        g.Freeze();
        return g;
    }

    static void DrawStar(DrawingContext dc, Point c, double r, Color col)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
            for (int i = 0; i < 10; i++)
            {
                double rr = i % 2 == 0 ? r : r * 0.45, a = i * Math.PI / 5 - Math.PI / 2;
                var p = new Point(c.X + Math.Cos(a) * rr, c.Y + Math.Sin(a) * rr);
                if (i == 0) ctx.BeginFigure(p, true, true); else ctx.LineTo(p, true, true);
            }
        g.Freeze();
        dc.DrawGeometry(Fx.B(col), null, g);
    }
}
