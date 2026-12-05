using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DynamicIsland.Stage;

namespace DynamicIsland.Heroes;

/// <summary>
/// One hero on the desktop. Stands on the taskbar line, window tops and the cards of the page you're reading,
/// gets around with its own power (flying, super speed, portals, huge leaps), shows off, and now and then spars
/// with another hero. Click-through unless you rest the cursor on it; drag it to throw it.
/// </summary>
public sealed class HeroWindow : Window, IActor, IFighter
{
    const double WinW = 300, WinH = 300, OX = 150, OY = 252;
    enum Mode { Ground, Air, Fly, Held, Gone }

    readonly AppSettings _s;
    readonly HeroLook _look;
    readonly HeroCanvas _canvas;
    readonly Mover _m = new();
    readonly DispatcherTimer _frame = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    readonly List<(DateTime at, Action act)> _todo = new();
    readonly Random _rnd = new();
    IntPtr _hwnd;
    bool _clickThrough = true, _fsHidden;

    Mode _mode = Mode.Air;
    DateTime _last = DateTime.Now, _lastSecond = DateTime.Now, _nextDecide = DateTime.Now.AddSeconds(2), _poseUntil, _busyUntil;
    string? _poseOverride;

    // walking
    bool _walking;
    double _walkTo, _walkSpeed;
    Action? _walkDone;

    // flying, zooming and routes
    readonly Queue<(Point p, Ledge? land, double speed, bool zoom)> _route = new();
    Point _flyTo;
    double _flySpeed, _curSpeed, _ghostTimer;
    Ledge? _flyLand;
    bool _zooming, _arrived = true;
    List<Point>? _zoomPath;
    Action? _routeDone, _landDone;
    bool _smashOnLand;

    bool _edgeSit, _asleep;

    // the cursor
    double _dwell;
    bool _pressed, _dragging, _menuOpen;
    Point _pressAt;
    readonly Queue<(DateTime t, Point p)> _dragTrail = new();

    // sparring
    IActor? _foe;
    bool _leader;
    DateTime _fightEnds, _nextMove;
    public int HitsTaken { get; private set; }

    readonly Border _bubble;
    readonly StackPanel _bubbleBody;
    readonly StackPanel _bubbleWrap;
    readonly DispatcherTimer _bubbleTimer = new();

    public event Action<string>? SendHome;

    public HeroWindow(AppSettings s, HeroLook look)
    {
        _s = s;
        _look = look;
        Title = "Dynamic Island " + look.Name;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = WinW; Height = WinH;

        _canvas = new HeroCanvas(look) { Width = WinW, Height = WinH, Origin = new Point(OX, OY) };

        _bubbleBody = new StackPanel();
        _bubble = new Border
        {
            Background = Glass.Wanted ? Glass.Smoke(0xE6) : new SolidColorBrush(Color.FromArgb(0xF0, 0x16, 0x18, 0x20)),
            BorderBrush = Glass.Wanted ? Glass.Rim(0x70) : new SolidColorBrush(Color.FromArgb(0x66, look.Power.R, look.Power.G, look.Power.B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(11, 8, 11, 9),
            MaxWidth = 250,
            Child = _bubbleBody,
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.4, Direction = 270 },
        };
        _bubbleWrap = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, WinH - OY + look.Height + 10),
            Visibility = Visibility.Collapsed,
            Opacity = 0,
        };
        _bubbleWrap.Children.Add(_bubble);
        _bubbleWrap.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L14,0 L7,8 Z"), Fill = Glass.Wanted ? new SolidColorBrush(Color.FromArgb(0xFA, 0x12, 0x12, 0x16)) : _bubble.Background, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -1, 0, 0),
        });

        var root = new Grid();
        root.Children.Add(_canvas);
        root.Children.Add(_bubbleWrap);
        Content = root;

        _frame.Tick += (_, _) => Frame();
        _bubbleTimer.Tick += (_, _) => { _bubbleTimer.Stop(); HideBubble(); };
        _canvas.MouseLeftButtonDown += Down;
        _canvas.MouseMove += Move;
        _canvas.MouseLeftButtonUp += Up;

        _m.Landed += OnLanded;
        _m.LostFooting += () => { _mode = Mode.Air; _walking = false; _edgeSit = false; };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
            ex = (ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | WS_EX_TRANSPARENT) & ~Native.WS_EX_APPWINDOW;
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        };
        Loaded += (_, _) =>
        {
            Ledges.Retain();
            Cast.Join(this);
            Arrive();
            Place();
            _frame.Start();
        };
        Closed += (_, _) =>
        {
            _frame.Stop();
            Cast.Leave(this);
            Ledges.Release();
        };
    }

    // ───────── IActor ─────────

    public string Id => _look.Id;
    public string DisplayName => _look.Name;
    public bool IsHero => true;
    public Point Feet => _m.Feet;
    public bool Grounded => _mode == Mode.Ground;
    public IActor? Foe => _foe;
    public HeroKind Kind => _look.Kind;

    public Rect Body
    {
        get
        {
            double h = _look.Height, lift = _mode == Mode.Ground ? 0 : _look.LegLen * 0.05;
            if (_canvas.Pose is "fly") return new Rect(_m.X - h * 0.5, _m.Y - _look.LegLen - 14, h, 30);
            if (Poses.Seated(_canvas.Pose)) h *= 0.72;
            return new Rect(_m.X - _look.ShoulderW * 0.8 - 6, _m.Y - h - lift - 2, _look.ShoulderW * 1.6 + 12, h + 4);
        }
    }

    Point Centre => new(Body.X + Body.Width / 2, Body.Y + Body.Height * 0.42);
    Point Hand => new(_m.X + Face * (_look.Upper + _look.Fore) * 0.8, Body.Y + Body.Height * 0.36);
    double Face => _canvas.FacingRight ? 1 : -1;
    bool Busy => DateTime.Now < _busyUntil;

    public bool Available => _foe == null && !_menuOpen && !_asleep && !Busy && _mode is not (Mode.Held or Mode.Gone) && Visibility == Visibility.Visible && _route.Count == 0 && _arrived;

    public void Say(string text, double seconds = 3)
    {
        _menuOpen = false;
        _bubbleBody.Children.Clear();
        _bubbleBody.Children.Add(BubbleText(text));
        ShowBubble(seconds);
    }

    public void Startle(Point from)
    {
        if (_mode != Mode.Ground || Busy || _foe != null) return;
        _canvas.Note('!', _look.Power);
        Hop(330);
    }

    // ───────── arrival ─────────

    void Arrive()
    {
        var wa = SystemParameters.WorkArea;
        _m.X = wa.Left + wa.Width * (0.15 + _rnd.NextDouble() * 0.7);
        _canvas.FacingRight = _rnd.Next(2) == 0;
        switch (_look.Kind)
        {
            case HeroKind.Jet:
            {
                // swoop in from above the screen
                _m.Y = wa.Top - 20;
                _m.TakeOff();
                _mode = Mode.Fly;
                var l = Ledges.Below(_m.X, wa.Top + 100);
                FlyTo(new Point(_m.X + 40, l.Y), l, 700, () => Say("Jet online.", 2.5));
                break;
            }
            case HeroKind.Warden:
            {
                _m.Y = wa.Top + 160;
                _mode = Mode.Gone;
                _canvas.Opacity01 = 0;
                var l = Ledges.Below(_m.X, wa.Top + 100);
                var at = new Point(_m.X, l.Y);
                Fx.Portal(at, _look.Power, 1.0);
                After(0.4, () => { _m.X = at.X; _m.Stand(l); _mode = Mode.Ground; _canvas.Opacity01 = 1; Pose("raise", 0.7); });
                After(1.2, () => Say("The Warden watches.", 2.5));
                break;
            }
            case HeroKind.Zip:
            {
                var l = Ledges.Ground;
                _m.X = _canvas.FacingRight ? wa.Left + 30 : wa.Right - 30;
                _m.Stand(l);
                _mode = Mode.Ground;
                var dest = new Point(wa.Left + wa.Width * (0.2 + _rnd.NextDouble() * 0.6), l.Y);
                Zoom(dest, l, () => Say("Zip's here!", 2.5));
                break;
            }
            default:
            {
                // drops in with a thud
                _m.Y = wa.Top + 40;
                _m.Launch(0, 0);
                _mode = Mode.Air;
                _smashOnLand = true;
                _landDone = () => Say("Boulder, reporting!", 2.5);
                break;
            }
        }
    }

    // ───────── frame ─────────

    void Frame()
    {
        // a drawing or physics hiccup must never take the whole app down
        try { FrameCore(); }
        catch (Exception ex) { App.Note("hero frame: " + ex.Message); }
    }

    void FrameCore()
    {
        var now = DateTime.Now;
        double dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.05);
        _last = now;
        if ((now - _lastSecond).TotalSeconds >= 1) { _lastSecond = now; EverySecond(); }

        for (int i = 0; i < _todo.Count; i++)
        {
            if (_todo[i].at > now) continue;
            var a = _todo[i].act;
            _todo.RemoveAt(i--);
            try { a(); } catch (Exception ex) { App.Note("hero: " + ex.Message); }
        }

        var cur = CursorDip();
        bool inside = Body.Contains(cur);
        if (!_dragging)
        {
            _dwell = inside && !_menuOpen ? _dwell + dt : 0;
            bool interactive = _menuOpen || _pressed || _dwell >= 0.25;
            SetClickThrough(!interactive);
            double targetOpacity = inside && !interactive ? 0.4 : 1;
            Opacity += (targetOpacity - Opacity) * Math.Min(1, dt * 12);
        }

        double x0 = _m.X, y0 = _m.Y;
        switch (_mode)
        {
            case Mode.Ground:
                if (_walking)
                {
                    double step = Math.Sign(_walkTo - _m.X) * _walkSpeed * dt;
                    if (Math.Abs(_walkTo - _m.X) <= Math.Abs(step) || !_m.Walk(step)) StopWalking();
                    else _canvas.FacingRight = step > 0;
                }
                _m.Step(dt);
                break;
            case Mode.Air:
                _m.Step(dt);
                if (Math.Abs(_m.Vx) > 30) _canvas.FacingRight = _m.Vx > 0;
                break;
            case Mode.Fly:
                StepFlight(dt);
                break;
            case Mode.Held:
                _m.X = cur.X;
                _m.Y = cur.Y + _look.Height * 0.62;
                _dragTrail.Enqueue((now, cur));
                while (_dragTrail.Count > 0 && (now - _dragTrail.Peek().t).TotalMilliseconds > 90) _dragTrail.Dequeue();
                break;
        }

        // keep afterimages where they were on screen
        var moved = new Vector(_m.X - x0, _m.Y - y0);
        if (moved.LengthSquared > 0) _canvas.ShiftGhosts(moved);
        _curSpeed = moved.Length / Math.Max(dt, 0.001);
        if (_look.Kind == HeroKind.Zip && _curSpeed > 450)
        {
            _ghostTimer -= dt;
            if (_ghostTimer <= 0) { _canvas.AddGhost(new Vector(0, 0)); _ghostTimer = 0.03; }
            _zoomPath?.Add(new Point(_m.X, _m.Y - _look.LegLen * 0.6));
        }

        if (_foe != null) FightTick(now);
        else if (now >= _nextDecide && Available && _mode == Mode.Ground && !_walking) Decide();

        // facing the cursor when it comes close and nothing else is going on
        if (_foe == null && !_walking && _mode == Mode.Ground && !_edgeSit && !Busy && Math.Abs(cur.X - _m.X) < 220 && Math.Abs(cur.Y - Centre.Y) < 160 && Math.Abs(cur.X - _m.X) > 8)
            _canvas.FacingRight = cur.X > _m.X;

        UpdateLook(now, dt);
        Place();
        _canvas.InvalidateVisual();

        bool lively = _mode != Mode.Ground || _walking || Busy || _foe != null || _todo.Count > 0 || inside || _menuOpen;
        _frame.Interval = TimeSpan.FromMilliseconds(lively ? 16 : _asleep ? 90 : 33);
    }

    void UpdateLook(DateTime now, double dt)
    {
        string pose = now < _poseUntil && _poseOverride != null ? _poseOverride : BasePose();
        _canvas.Pose = pose;
        _canvas.Phase += dt * pose switch
        {
            "walk" => _walkSpeed / 9,
            "run" => Math.Max(14, Math.Min(40, _curSpeed / 18)),
            "fall" or "held" => 10,
            "edge" => 2.6,
            "dizzy" => 3,
            "wave" => 9,
            "hover" => 6,
            _ => 1,
        };
        _canvas.Grounded = _mode == Mode.Ground;
        _canvas.Speed = _curSpeed;
        _canvas.Thrust = _look.Kind == HeroKind.Jet && _mode == Mode.Fly;
        _canvas.Aura = _look.Kind == HeroKind.Warden && (_mode == Mode.Fly || pose is "cast" or "raise" or "meditate");
        _canvas.Sparks = _look.Kind == HeroKind.Zip && (_curSpeed > 250 || pose is "throw-up" or "throw");
        _canvas.Charge = pose is "beam" or "cast" or "raise" or "throw-up" || (_look.Kind == HeroKind.Jet && pose == "missiles");
        // a gentle bob while hovering
        double bob = _mode == Mode.Fly && _curSpeed < 80 ? Math.Sin(_canvas.T * 2.6) * 3 : 0;
        _canvas.Origin = new Point(OX, OY + bob);
        _canvas.Advance(dt);
    }

    string BasePose()
    {
        if (_asleep) return _look.Kind == HeroKind.Warden ? "meditate" : "sleep";
        switch (_mode)
        {
            case Mode.Ground:
                if (_walking) return _walkSpeed > 240 ? "run" : "walk";
                if (_edgeSit) return "edge";
                return "idle";
            case Mode.Air: return _m.Vy < 0 ? "air" : "fall";
            case Mode.Fly:
                if (_zooming) return "run";
                if (_look.Kind == HeroKind.Warden) return "meditate";
                if (_look.Kind == HeroKind.Jet) return _curSpeed > 240 ? "fly" : "hover";
                return "fall";
            case Mode.Held: return "held";
            default: return "idle";
        }
    }

    void Place()
    {
        Left = Math.Round(_m.X - OX);
        Top = Math.Round(_m.Y - OY);
    }

    // ───────── getting around ─────────

    void WalkTo(double x, double speed, Action? done = null)
    {
        if (_m.On != null) x = Math.Clamp(x, _m.On.X0 + 16, _m.On.X1 - 16);
        _walkTo = x; _walkSpeed = speed; _walking = true; _walkDone = done; _edgeSit = false;
    }

    void StopWalking()
    {
        _walking = false;
        var d = _walkDone; _walkDone = null;
        d?.Invoke();
    }

    void FlyTo(Point p, Ledge? land, double speed, Action? done = null)
    {
        _route.Clear();
        _route.Enqueue((p, land, speed, false));
        _routeDone = done;
        NextLeg();
    }

    void Zoom(Point p, Ledge? land, Action? done = null)
    {
        _route.Clear();
        // run up and over instead of in a straight line when the target is much higher or lower
        if (Math.Abs(p.Y - _m.Y) > 80)
        {
            var mid = new Point((p.X + _m.X) / 2, Math.Min(p.Y, _m.Y) - 50);
            _route.Enqueue((mid, null, 2600, true));
        }
        _route.Enqueue((p, land, 2600, true));
        _routeDone = done;
        _zoomPath = new List<Point> { new(_m.X, _m.Y - _look.LegLen * 0.6) };
        NextLeg();
    }

    void NextLeg()
    {
        if (_route.Count == 0) return;
        var leg = _route.Dequeue();
        _flyTo = leg.p; _flyLand = leg.land; _flySpeed = leg.speed; _zooming = leg.zoom;
        _walking = false; _edgeSit = false; _arrived = false;
        _m.TakeOff();
        _mode = Mode.Fly;
    }

    void StepFlight(double dt)
    {
        if (_arrived) return;
        var d = new Vector(_flyTo.X - _m.X, _flyTo.Y - _m.Y);
        double dist = d.Length;
        if (dist < 3)
        {
            _m.X = _flyTo.X; _m.Y = _flyTo.Y;
            if (_route.Count > 0) { NextLeg(); return; }
            _arrived = true;
            _zooming = false;
            if (_zoomPath != null) { _zoomPath.Add(new Point(_m.X, _m.Y - _look.LegLen * 0.6)); if (_zoomPath.Count > 2) Fx.Trail(Thin(_zoomPath), _look.Power); _zoomPath = null; }
            if (_flyLand != null)
            {
                var l = Ledges.Landing(_m.X, _m.Y - 6, _m.Y + 6) ?? (Math.Abs(_m.Y - Ledges.Ground.Y) < 6 ? Ledges.Ground : null);
                if (l != null) { _m.Stand(l); _mode = Mode.Ground; Pose("land", 0.15); }
                else { _mode = Mode.Air; _m.Launch(0, 0); }
            }
            var done = _routeDone; _routeDone = null;
            done?.Invoke();
            return;
        }
        double sp = _zooming ? _flySpeed : Math.Min(_flySpeed, dist * 3.2 + 50);
        double step = Math.Min(dist, sp * dt);
        _m.X += d.X / dist * step;
        _m.Y += d.Y / dist * step;
        if (Math.Abs(d.X) > 4) _canvas.FacingRight = d.X > 0;
    }

    static List<Point> Thin(List<Point> pts)
    {
        var res = new List<Point> { pts[0] };
        foreach (var p in pts) if ((p - res[^1]).Length > 22) res.Add(p);
        if (res[^1] != pts[^1]) res.Add(pts[^1]);
        return res;
    }

    void Hover()
    {
        // stop where we are and float
        _route.Clear();
        _flyTo = _m.Feet; _arrived = true; _zooming = false; _flyLand = null;
        _m.TakeOff();
        _mode = Mode.Fly;
    }

    void Jump(Point p, Ledge land, double arc, Action? done = null, bool smash = false)
    {
        if (!Ledges.PlanJump(_m.X, _m.Y, p.X, p.Y, _m.Gravity, 1400, out double vx, out double vy, arc))
        {
            done?.Invoke();
            return;
        }
        _walking = false; _edgeSit = false;
        Pose("crouch", 0.2);
        BusyFor(0.25);
        After(0.18, () =>
        {
            if (_mode != Mode.Ground) return;
            _m.Launch(vx, vy);
            _mode = Mode.Air;
            _canvas.FacingRight = vx >= 0;
            _smashOnLand = smash;
            _landDone = done;
            if (smash) Pose("smash-up", 5);
        });
    }

    void Hop(double v)
    {
        if (_mode != Mode.Ground) return;
        _walking = false;
        _m.Launch(0, -v);
        _mode = Mode.Air;
    }

    void Teleport(Point p, Ledge? land, Action? done = null)
    {
        _walking = false; _edgeSit = false;
        BusyFor(1.2);
        Pose("raise", 0.4);
        Fx.Portal(_m.Feet, _look.Power, 0.9);
        After(0.35, () => { _mode = Mode.Gone; _canvas.Opacity01 = 0; });
        After(0.6, () => Fx.Portal(p, _look.Power, 0.9));
        After(0.85, () =>
        {
            _m.X = p.X; _m.Y = p.Y;
            if (land != null) { _m.Stand(land); _mode = Mode.Ground; }
            else Hover();
            _canvas.Opacity01 = 1;
            _canvas.Burst('o', 10, _look.Power);
            done?.Invoke();
        });
    }

    void OnLanded(double impact)
    {
        _mode = Mode.Ground;
        if (impact > 650) { _canvas.Dust(impact > 1100 ? 10 : 5); Pose("land", 0.16); }
        if (_smashOnLand)
        {
            _smashOnLand = false;
            Pose("smash", 0.5);
            _canvas.Dust(14);
            Fx.Shock(_m.Feet, 170, _look.Power);
            Fx.Pow(new Point(_m.X, _m.Y - 40), "KRAK!", _look.Power);
            Cast.Rumble(_m.Feet, 190, this);
            Cast.MarkAction(_m.Feet);
        }
        var d = _landDone; _landDone = null;
        d?.Invoke();
    }

    /// Somewhere else to be: a different window, card or the floor.
    void Relocate(Action? done = null)
    {
        var pick = Ledges.PickTarget(_m.On, _m.X, _m.Y, _look.Kind == HeroKind.Boulder ? 560 : 1500, _look.Kind == HeroKind.Boulder ? 360 : 2000);
        if (pick == null) { WalkTo(_m.X + _rnd.Next(-300, 300), 90, done); return; }
        var (l, tx) = pick.Value;
        var dest = new Point(tx, l.Y);
        switch (_look.Kind)
        {
            case HeroKind.Jet: FlyTo(dest, l, 560, done); break;
            case HeroKind.Zip: Zoom(dest, l, done); break;
            case HeroKind.Warden:
                if (_rnd.NextDouble() < 0.5) Teleport(dest, l, done);
                else FlyTo(dest, l, 170, done);
                break;
            default:
                if (_mode == Mode.Ground) Jump(dest, l, 50, done, smash: Math.Abs(dest.Y - _m.Y) > 120 || _rnd.NextDouble() < 0.3);
                break;
        }
    }

    // ───────── deciding what to do ─────────

    void Decide()
    {
        _nextDecide = DateTime.Now.AddSeconds(2.5 + _rnd.NextDouble() * 5);
        double roll = _rnd.NextDouble();
        var ledge = _m.On;

        if (roll < 0.3)
        {
            // stroll
            double speed = _look.Kind == HeroKind.Zip && _rnd.NextDouble() < 0.4 ? 650 : _look.Kind == HeroKind.Boulder ? 55 : 80;
            WalkTo(_m.X + _rnd.Next(-260, 260), speed);
        }
        else if (roll < 0.42 && ledge != null && ledge.Kind != LedgeKind.Ground && ledge.Width > 90)
        {
            // sit on the edge with legs dangling
            bool right = Math.Abs(ledge.X1 - _m.X) < Math.Abs(_m.X - ledge.X0);
            double x = right ? ledge.X1 - 17 : ledge.X0 + 17;
            WalkTo(x, 80, () => { _canvas.FacingRight = right; _edgeSit = true; _nextDecide = DateTime.Now.AddSeconds(6 + _rnd.NextDouble() * 10); });
        }
        else if (roll < 0.7) Relocate();
        else if (roll < 0.78) ShowOff();
        else if (roll < 0.84) Greet();
        else _edgeSit = _edgeSit && ledge != null;
    }

    void Greet()
    {
        var friend = Cast.Actors.Where(a => a != this && Math.Abs(a.Feet.X - _m.X) < 600).OrderBy(_ => _rnd.Next()).FirstOrDefault();
        if (friend == null) return;
        _canvas.FacingRight = friend.Feet.X > _m.X;
        Pose("wave", 1.4);
        if (!friend.IsHero) After(0.3, () => _canvas.Burst('h', 1, Color.FromRgb(0xFF, 0x7A, 0x99), 0.2));
    }

    /// A little demonstration of what this hero can do.
    public void ShowOff()
    {
        if (_mode is Mode.Held or Mode.Gone) return;
        _edgeSit = false; _walking = false;
        var wa = SystemParameters.WorkArea;
        switch (_look.Kind)
        {
            case HeroKind.Jet:
            {
                // a quick loop, then a beam into the sky
                var c = new Point(_m.X, Math.Max(wa.Top + 140, _m.Y - 160));
                _route.Clear();
                for (int i = 0; i <= 8; i++)
                {
                    double a = Math.PI / 2 + i * Math.PI / 4 * Face;
                    _route.Enqueue((new Point(c.X + Math.Cos(a) * 80, c.Y + Math.Sin(a) * 60), null, 760, false));
                }
                _routeDone = () =>
                {
                    Pose("beam", 0.8);
                    BusyFor(0.9);
                    After(0.25, () => Fx.Beam(Hand, new Point(Hand.X + Face * 260, Hand.Y - 150), _look.Power, 0.5));
                    After(1.0, () => Relocate());
                };
                NextLeg();
                break;
            }
            case HeroKind.Zip:
            {
                // laps along the ledge
                var l = _m.On ?? Ledges.Ground;
                double a = Math.Max(l.X0 + 20, _m.X - 380), b = Math.Min(l.X1 - 20, _m.X + 380);
                _route.Clear();
                _route.Enqueue((new Point(b, l.Y), null, 2400, true));
                _route.Enqueue((new Point(a, l.Y), null, 2400, true));
                _route.Enqueue((new Point(b, l.Y), null, 2400, true));
                _route.Enqueue((new Point((a + b) / 2, l.Y), l, 2400, true));
                _zoomPath = new List<Point> { new(_m.X, _m.Y - _look.LegLen * 0.6) };
                _routeDone = () => { Pose("victory", 1.0); Say(_rnd.Next(2) == 0 ? "Did you see that? No? Exactly." : "Laps done. Bored now.", 2.5); };
                NextLeg();
                break;
            }
            case HeroKind.Warden:
            {
                Pose("raise", 1.4);
                BusyFor(1.6);
                After(0.3, () => Fx.Shield(Centre, 40, _look.Power, 1.1));
                After(0.6, () => _canvas.Burst('o', 14, _look.Power, 0.6));
                After(1.6, () => Relocate());
                break;
            }
            default:
            {
                Pose("flex", 0.9);
                BusyFor(1.2);
                After(0.9, () =>
                {
                    if (_mode != Mode.Ground) return;
                    Pose("smash-up", 5);
                    _m.Launch(0, -820);
                    _mode = Mode.Air;
                    _smashOnLand = true;
                });
                break;
            }
        }
    }

    // ───────── sparring ─────────

    public void Engage(IActor foe)
    {
        if (_foe != null) return;
        CloseMenu();
        _asleep = false; _edgeSit = false; _walking = false;
        _foe = foe;
        _leader = string.CompareOrdinal(Id, foe.Id) < 0;
        HitsTaken = 0;
        _fightEnds = DateTime.Now.AddSeconds(13 + _rnd.NextDouble() * 6);
        _nextMove = DateTime.Now.AddSeconds(1.2 + _rnd.NextDouble() * 1.2);
        _canvas.FacingRight = foe.Feet.X > _m.X;
        if (_leader || _rnd.NextDouble() < 0.5) Say(Line("start"), 2.2);
    }

    public void Disengage(bool won)
    {
        if (_foe == null) return;
        _foe = null;
        _route.Clear();
        _todo.Clear();
        _poseUntil = DateTime.MinValue;
        if (won)
        {
            Pose("victory", 2.4);
            BusyFor(2.6);
            After(0.3, () => { _canvas.Note('♪', _look.Power); Say(Line("win"), 2.6); });
            After(2.8, () => { if (_mode == Mode.Fly && _look.Kind == HeroKind.Jet) Relocate(); });
        }
        else
        {
            if (_mode == Mode.Fly) { _mode = Mode.Air; _m.Launch(0, 0); }
            Pose("dizzy", 3.4);
            BusyFor(3.6);
            _canvas.Stars();
            After(0.6, () => Say(Line("lose"), 2.4));
            After(3.4, () => _canvas.ClearStars());
        }
        _nextDecide = DateTime.Now.AddSeconds(5);
    }

    void FightTick(DateTime now)
    {
        var foe = _foe!;
        // the other one vanished (sent home, full-screen app) or the referee forgot: call it a day
        if ((foe is HeroWindow h && h.Visibility != Visibility.Visible) || now > _fightEnds.AddSeconds(8))
        {
            foe.Disengage(false);
            Disengage(true);
            return;
        }
        if (_mode is Mode.Held) return;

        if (_leader && now >= _fightEnds && !Busy)
        {
            int theirs = (foe as HeroWindow)?.HitsTaken ?? 0;
            bool won = HitsTaken < theirs || (HitsTaken == theirs && _rnd.Next(2) == 0);
            foe.Disengage(!won);
            Disengage(won);
            return;
        }
        if (Busy || _mode == Mode.Gone || !_arrived && _mode == Mode.Fly) return;
        if (_mode == Mode.Air) return;
        _canvas.FacingRight = foe.Feet.X > _m.X;
        Cast.MarkAction(new Point((foe.Feet.X + _m.X) / 2, Math.Min(foe.Feet.Y, _m.Y)), 3);

        // get into range
        double dx = foe.Feet.X - _m.X, side = dx > 0 ? -1 : 1;
        var wa = SystemParameters.WorkArea;
        switch (_look.Kind)
        {
            case HeroKind.Jet:
            {
                var want = new Point(Math.Clamp(foe.Feet.X + side * 230, wa.Left + 60, wa.Right - 60), Math.Max(wa.Top + 110, foe.Feet.Y - 120));
                if ((want - _m.Feet).Length > 70 && now < _nextMove) { FlyTo(want, null, 620); return; }
                break;
            }
            case HeroKind.Warden:
            {
                if (_mode == Mode.Ground && Math.Abs(dx) > 520)
                {
                    var want = new Point(Math.Clamp(foe.Feet.X + side * 260, wa.Left + 60, wa.Right - 60), Math.Max(wa.Top + 110, foe.Feet.Y - 50));
                    FlyTo(want, null, 260);
                    return;
                }
                break;
            }
            case HeroKind.Zip:
            {
                if (Math.Abs(dx) > 480 && _mode == Mode.Ground)
                {
                    var l = Ledges.Below(foe.Feet.X + side * 200, foe.Feet.Y - 2);
                    var x = Math.Clamp(foe.Feet.X + side * 200, l.X0 + 20, l.X1 - 20);
                    Zoom(new Point(x, l.Y), l);
                    return;
                }
                break;
            }
        }

        if (now < _nextMove) return;
        _nextMove = now.AddSeconds(1.7 + _rnd.NextDouble() * 1.3);
        Attack(foe);
    }

    void Attack(IActor foe)
    {
        var target = CentreOf(foe);
        switch (_look.Kind)
        {
            case HeroKind.Jet:
                if (_mode == Mode.Ground) { Hover(); _flyTo = new Point(_m.X, _m.Y - 90); _arrived = false; _flySpeed = 500; }
                if (_rnd.NextDouble() < 0.55)
                {
                    Pose("beam", 0.9); BusyFor(1.0);
                    After(0.3, () => { Fx.Beam(Hand, CentreOf(foe), _look.Power, 0.55); });
                    After(0.42, () => Land(foe, 1, "beam", "ZAP!"));
                }
                else
                {
                    Pose("missiles", 0.7); BusyFor(0.9);
                    After(0.25, () => Fx.Missiles(new Point(_m.X, Body.Y + 10), CentreOf(foe), _look.Power, () => Land(foe, 1, "boom", "BOOM!")));
                }
                break;

            case HeroKind.Zip:
                if (foe is HeroWindow h && h.Grounded && _rnd.NextDouble() < 0.6)
                {
                    // flurry: zoom in, a blur of punches, zoom out
                    double side = _m.X < foe.Feet.X ? -1 : 1;
                    var l = Ledges.Below(foe.Feet.X + side * 30, foe.Feet.Y - 2);
                    var spot = new Point(Math.Clamp(foe.Feet.X + side * 30, l.X0 + 10, l.X1 - 10), l.Y);
                    BusyFor(1.8);
                    Zoom(spot, l, () =>
                    {
                        _canvas.FacingRight = foe.Feet.X > _m.X;
                        for (int i = 0; i < 4; i++)
                        {
                            int k = i;
                            After(k * 0.12, () => { Pose(k % 2 == 0 ? "punch" : "kick", 0.12); _canvas.AddGhost(new Vector(-Face * 4, 0)); });
                        }
                        After(0.3, () => Land(foe, 1, "flurry", "WHAM!"));
                        After(0.6, () =>
                        {
                            var back = Ledges.Below(_m.X + side * 220, _m.Y - 2);
                            Zoom(new Point(Math.Clamp(_m.X + side * 220, back.X0 + 20, back.X1 - 20), back.Y), back);
                        });
                    });
                }
                else
                {
                    Pose("throw-up", 0.35); BusyFor(0.9);
                    After(0.35, () => { Pose("throw", 0.4); Fx.Bolt(Hand, CentreOf(foe), _look.Power); });
                    After(0.45, () => Land(foe, 1, "zap", "ZAP!"));
                }
                break;

            case HeroKind.Warden:
                if (_rnd.NextDouble() < 0.3 && foe is HeroWindow fh && fh.Grounded)
                {
                    // step through a portal and strike up close
                    double side = _rnd.Next(2) == 0 ? -1 : 1;
                    var l = Ledges.Below(foe.Feet.X + side * 70, foe.Feet.Y - 2);
                    var spot = new Point(Math.Clamp(foe.Feet.X + side * 70, l.X0 + 10, l.X1 - 10), l.Y);
                    Teleport(spot, l, () =>
                    {
                        _canvas.FacingRight = foe.Feet.X > _m.X;
                        Pose("cast", 0.6); BusyFor(0.7);
                        After(0.15, () => Fx.Orb(Hand, CentreOf(foe), _look.Power, 900, () => Land(foe, 1, "hex", "FWOOM!")));
                    });
                }
                else
                {
                    Pose("cast", 1.0); BusyFor(1.1);
                    After(0.25, () => Fx.Orb(Hand, CentreOf(foe), _look.Power, 640, () => Land(foe, 1, "hex", "KZZT!")));
                    After(0.55, () => Fx.Orb(Hand, CentreOf(foe), Fx.Mix(_look.Power, Colors.Gold, 0.5), 640, () => Land(foe, 0.5, "hex", null)));
                }
                break;

            default:
                if (foe is HeroWindow g && g.Grounded && _mode == Mode.Ground && _rnd.NextDouble() < 0.55)
                {
                    // leap and pound the ground next to them
                    double side = _m.X < foe.Feet.X ? -1 : 1;
                    var l = Ledges.Below(foe.Feet.X + side * 50, foe.Feet.Y - 2);
                    var spot = new Point(Math.Clamp(foe.Feet.X + side * 50, l.X0 + 14, l.X1 - 14), l.Y);
                    if (Ledges.PlanJump(_m.X, _m.Y, spot.X, spot.Y, _m.Gravity, 1400, out _, out _, 80))
                    {
                        BusyFor(2.2);
                        Jump(spot, l, 80, () =>
                        {
                            if (Math.Abs(foe.Feet.X - _m.X) < 170 && Math.Abs(foe.Feet.Y - _m.Y) < 30) Land(foe, 1.2, "quake", null);
                        }, smash: true);
                        break;
                    }
                }
                Pose("throw-up", 0.45); BusyFor(1.0);
                After(0.45, () => { Pose("throw", 0.4); Fx.Rock(Hand, CentreOf(foe), () => Land(foe, 1, "rock", "BONK!")); });
                break;
        }
    }

    static Point CentreOf(IActor a) { var b = a.Body; return new Point(b.X + b.Width / 2, b.Y + b.Height * 0.42); }

    void Land(IActor foe, double power, string kind, string? word)
    {
        if (_foe != foe && kind != "quake") return;
        bool hit = foe.TakeHit(this, power, kind);
        if (hit && word != null) Fx.Pow(CentreOf(foe), word, _look.Power);
    }

    public bool TakeHit(IActor from, double power, string kind)
    {
        if (_mode is Mode.Gone or Mode.Held) return false;
        double r = _rnd.NextDouble();
        // each hero's way of not getting hit
        switch (_look.Kind)
        {
            case HeroKind.Warden when r < 0.4:
                Pose("block", 0.5);
                Fx.Shield(Centre, 34, _look.Power, 0.6);
                return false;
            case HeroKind.Zip when r < 0.45 && _mode == Mode.Ground:
            {
                Pose("dodge", 0.35);
                _canvas.AddGhost(new Vector(0, 0));
                double away = _m.X < from.Feet.X ? -1 : 1;
                _m.Walk(away * 46, 10);
                Fx.Pow(new Point(_m.X, _m.Y - _look.Height - 8), "MISS", _look.Power);
                return false;
            }
            case HeroKind.Boulder when r < 0.28:
                Pose("block", 0.5);
                _canvas.Burst('o', 6, Colors.White, 0.5);
                return false;
        }

        HitsTaken++;
        _canvas.Flash = true;
        After(0.1, () => _canvas.Flash = false);
        Pose("hit", 0.5);
        BusyFor(0.6);
        _canvas.Burst('o', 8, Colors.White, 0.8);
        double dir = _m.X < from.Feet.X ? -1 : 1;
        if (_mode == Mode.Ground) { _walking = false; _edgeSit = false; _m.Launch(dir * 260 * power, -360 * power); _mode = Mode.Air; }
        else if (_mode == Mode.Fly) { _route.Clear(); _flyTo = new Point(_m.X + dir * 60, _m.Y - 10); _arrived = false; _flySpeed = 700; _flyLand = null; }
        Cast.MarkAction(_m.Feet);
        return true;
    }

    // ───────── every second ─────────

    void EverySecond()
    {
        KeepOnTop();
        Native.SHQueryUserNotificationState(out int qs);
        bool fs = qs is 2 or 3 or 4;
        if (fs != _fsHidden) { _fsHidden = fs; Visibility = fs ? Visibility.Hidden : Visibility.Visible; }

        double idle = UserIdleSeconds();
        if (!_asleep && idle > 90 && _foe == null && !Busy)
        {
            if (_mode == Mode.Fly && _look.Kind == HeroKind.Jet) { var l = Ledges.Below(_m.X, _m.Y); FlyTo(new Point(_m.X, l.Y), l, 300); }
            else if (_mode == Mode.Ground) { _asleep = true; _walking = false; _edgeSit = false; }
        }
        if (_asleep)
        {
            if (idle < 2 || _mode != Mode.Ground) { _asleep = false; Pose("wave", 1.2); }
            else if (_rnd.NextDouble() < 0.7) _canvas.Zzz();
        }

        // a hovering flyer comes down to rest after a while
        if (_foe == null && _mode == Mode.Fly && _arrived && !Busy && _rnd.NextDouble() < 0.12) Relocate();
        // fell somewhere odd (off every ledge): drop to whatever's below
        if (_mode == Mode.Ground && _m.On == null) { _mode = Mode.Air; _m.Launch(0, 0); }
    }

    // ───────── mouse ─────────

    void Down(object sender, MouseButtonEventArgs e)
    {
        if (!Body.Contains(CursorDip())) return;
        _pressed = true;
        _pressAt = CursorDip();
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    void Move(object sender, MouseEventArgs e)
    {
        if (!_pressed || _dragging) return;
        var p = CursorDip();
        if (Math.Abs(p.X - _pressAt.X) + Math.Abs(p.Y - _pressAt.Y) < 6) return;
        _dragging = true;
        CloseMenu();
        _route.Clear(); _todo.Clear(); _walking = false; _edgeSit = false; _asleep = false; _arrived = true; _zooming = false;
        _m.TakeOff();
        _mode = Mode.Held;
        _dragTrail.Clear();
    }

    void Up(object sender, MouseButtonEventArgs e)
    {
        _canvas.ReleaseMouseCapture();
        bool wasDrag = _dragging;
        bool wasPressed = _pressed;
        _pressed = _dragging = false;
        e.Handled = true;
        if (wasDrag)
        {
            // throw with the speed of the last bit of the drag
            Vector v = default;
            if (_dragTrail.Count >= 2)
            {
                var a = _dragTrail.Peek();
                var b = _dragTrail.Last();
                double secs = Math.Max(0.016, (b.t - a.t).TotalSeconds);
                v = (b.p - a.p) / secs;
            }
            v = new Vector(Math.Clamp(v.X, -1400, 1400), Math.Clamp(v.Y, -1400, 900));
            if (_look.Kind is HeroKind.Jet or HeroKind.Warden)
            {
                Hover();
                if (v.Length > 300) { _flyTo = new Point(_m.X + v.X * 0.15, _m.Y + v.Y * 0.15); _arrived = false; _flySpeed = 600; _flyLand = null; }
                After(1.5, () => { if (_mode == Mode.Fly && _foe == null) Relocate(); });
            }
            else { _m.Launch(v.X, v.Y); _mode = Mode.Air; }
            if (v.Length > 900) Say(_look.Kind switch
            {
                HeroKind.Zip => "Wheee! Again!",
                HeroKind.Boulder => "Put me down gently next time.",
                HeroKind.Jet => "Stabilisers engaged.",
                _ => "Most undignified.",
            }, 2);
            return;
        }
        if (!wasPressed) return;
        if (_menuOpen) CloseMenu(); else OpenMenu();
    }

    // ───────── bubbles ─────────

    void OpenMenu()
    {
        _menuOpen = true;
        _asleep = false;
        _bubbleBody.Children.Clear();
        var title = new TextBlock
        {
            Text = _look.Name.ToUpperInvariant() + "  ·  " + _look.Title, FontSize = 10.5, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(_look.Power), Margin = new Thickness(0, 0, 0, 3),
        };
        _bubbleBody.Children.Add(title);
        _bubbleBody.Children.Add(BubbleText(Line("menu")));
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), MaxWidth = 230 };
        row.Children.Add(Chip("Show me your powers", ShowOff));
        foreach (var other in Cast.Heroes.Where(a => a != this && a.Available).Take(3).ToList())
            row.Children.Add(Chip("Spar with " + other.DisplayName, () => { if (!Cast.StartMatch(this, other)) Say("They're busy right now.", 2); }));
        row.Children.Add(Chip("Go somewhere else", () => Relocate()));
        row.Children.Add(Chip("Send home", () => SendHome?.Invoke(Id)));
        _bubbleBody.Children.Add(row);
        ShowBubble(8);
    }

    void CloseMenu() { if (_menuOpen) { _menuOpen = false; HideBubble(); } }

    void ShowBubble(double seconds)
    {
        _bubbleWrap.Visibility = Visibility.Visible;
        _bubbleWrap.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        _bubbleTimer.Stop(); _bubbleTimer.Interval = TimeSpan.FromSeconds(seconds); _bubbleTimer.Start();
    }

    void HideBubble()
    {
        _menuOpen = false;
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        a.Completed += (_, _) => { if (_bubbleWrap.Opacity < 0.05) _bubbleWrap.Visibility = Visibility.Collapsed; };
        _bubbleWrap.BeginAnimation(OpacityProperty, a);
    }

    static TextBlock BubbleText(string t) => new()
    {
        Text = t, FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxWidth = 228,
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontWeight = FontWeights.SemiBold,
    };

    Button Chip(string label, Action act)
    {
        var bg = new SolidColorBrush(Color.FromArgb(0x30, _look.Power.R, _look.Power.G, _look.Power.B));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, bg);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.PaddingProperty, new Thickness(9, 4, 9, 4));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(TextElement.FontSizeProperty, 11.5);
        cp.SetValue(TextElement.ForegroundProperty, Brushes.White);
        cp.SetValue(TextElement.FontWeightProperty, FontWeights.SemiBold);
        border.AppendChild(cp);
        var b = new Button { Content = label, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(0, 4, 5, 0), Template = new ControlTemplate(typeof(Button)) { VisualTree = border } };
        b.Click += (_, e) => { e.Handled = true; HideBubble(); act(); };
        return b;
    }

    string Line(string when)
    {
        string[] lines = (_look.Kind, when) switch
        {
            (HeroKind.Jet, "start") => new[] { "Systems hot. Let's dance.", "Target locked. Nothing personal." },
            (HeroKind.Jet, "win") => new[] { "Flawless. Mostly.", "Armour: 1. You: 0." },
            (HeroKind.Jet, "lose") => new[] { "Recalibrating…", "Note to self: more armour." },
            (HeroKind.Jet, _) => new[] { "Thrusters warm. What's the mission?", "Need air support?" },
            (HeroKind.Zip, "start") => new[] { "Blink and you'll miss it!", "Catch me if you can!" },
            (HeroKind.Zip, "win") => new[] { "Too fast, too fun!", "Was that a fight? It went by quick." },
            (HeroKind.Zip, "lose") => new[] { "Okay, that one stung.", "I let you have that one." },
            (HeroKind.Zip, _) => new[] { "Hi hi hi! What are we doing?", "I've already been everywhere twice." },
            (HeroKind.Warden, "start") => new[] { "The runes favour me today.", "Shields up, friend." },
            (HeroKind.Warden, "win") => new[] { "As foreseen.", "Magic always finds a way." },
            (HeroKind.Warden, "lose") => new[] { "A minor miscalculation.", "The stars were… misaligned." },
            (HeroKind.Warden, _) => new[] { "Speak, and the Warden listens.", "A portal is only a door with ambition." },
            (HeroKind.Boulder, "start") => new[] { "Time to rock.", "Hold still. This is the fun part." },
            (HeroKind.Boulder, "win") => new[] { "Rock beats everything.", "Solid win." },
            (HeroKind.Boulder, "lose") => new[] { "Ow. My pebbles.", "I'm fine. I'm a rock." },
            _ => new[] { "Need something lifted?", "Strong and friendly. Mostly friendly." },
        };
        return lines[_rnd.Next(lines.Length)];
    }

    // ───────── helpers ─────────

    void Pose(string name, double seconds) { _poseOverride = name; _poseUntil = DateTime.Now.AddSeconds(seconds); }
    void BusyFor(double seconds) { var t = DateTime.Now.AddSeconds(seconds); if (t > _busyUntil) _busyUntil = t; }
    void After(double seconds, Action a) => _todo.Add((DateTime.Now.AddSeconds(seconds), a));

    Point CursorDip()
    {
        GetCursorPos(out var p);
        var dpi = VisualTreeHelper.GetDpi(this);
        return new Point(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY);
    }

    void SetClickThrough(bool on)
    {
        if (_hwnd == IntPtr.Zero || on == _clickThrough) return;
        _clickThrough = on;
        var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
        ex = on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    void KeepOnTop()
    {
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    const long WS_EX_TRANSPARENT = 0x20;
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

    static double UserIdleSeconds()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return 0;
        return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
    }
}
