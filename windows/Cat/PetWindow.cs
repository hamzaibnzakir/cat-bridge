using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace DynamicIsland;

/// <summary>
/// The desktop cat. Lives on top of the taskbar, wanders, sits and naps.
/// Never steals focus, and clicks pass straight through it unless you rest the cursor on it first.
/// </summary>
public sealed class PetWindow : Window, Stage.IActor
{
    enum State { Sit, Walk, Sleep, Dangle, Fall, Land, Crouch, Stretch, Groom }

    // Window layout (DIPs): the cat's 120×100 box sits at (CatX0, CatY0); its ground line is local y = 92.
    const double WinW = 270, WinH = 210, CatX0 = 75, CatY0 = 104, GroundLocal = 92;
    double GroundInWindow => CatY0 + GroundLocal; // 196
    double CatCenterInWindow => CatX0 + 60;

    readonly AppSettings _s;
    readonly PetCanvas _canvas;
    readonly Border _bubble;
    readonly StackPanel _bubbleBody;
    readonly DispatcherTimer _frame = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly DispatcherTimer _bubbleTimer = new();
    IntPtr _hwnd;
    bool _clickThrough = true;

    State _state = State.Sit;
    DateTime _last = DateTime.Now, _stateUntil = DateTime.Now.AddSeconds(4), _lastSecond = DateTime.Now;
    readonly Stage.Mover _m = new();
    double _dir = 1, _speed = 60, _targetX, _dwell, _heartTimer, _jumpVx, _jumpVy, _fleeDir;
    bool _leaping;
    Point _lastCursor;
    DateTime _cursorStill = DateTime.Now, _nextPounce = DateTime.Now.AddSeconds(30);
    readonly Queue<(DateTime t, Point p)> _dragTrail = new();
    bool _dragging, _pressed, _menuOpen, _dragHover, _sleepByIdle, _fsHidden;
    Point _pressAt;
    DateTime _napUntil = DateTime.MinValue, _moodUntil = DateTime.MinValue;
    FaceMood _moodOverride = FaceMood.Awake;
    double _activeSeconds, _idleSleepStartedSec;

    public event Action<string>? Command;          // focus25 | playpause | island | ringphone
    public event Action<string[]>? FilesDropped;

    public PetWindow(AppSettings s)
    {
        _s = s;
        CatFace.CurrentPalette = CatArt.Palette(s.PetColor);
        Title = "Dynamic Island cat";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = WinW; Height = WinH;
        AllowDrop = true;

        _canvas = new PetCanvas { Width = 120, Height = 100, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(CatX0, CatY0, 0, 0) };
        _canvas.Palette = CatArt.Palette(s.PetColor);

        _bubbleBody = new StackPanel();
        _bubble = new Border
        {
            Background = Glass.Wanted ? Glass.Frost() : new SolidColorBrush(Color.FromRgb(0xFF, 0xF8, 0xF0)),
            BorderBrush = Glass.Wanted ? Glass.Rim(0x90) : null,
            BorderThickness = new Thickness(Glass.Wanted ? 1 : 0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(11, 8, 11, 8),
            MaxWidth = 250,
            Child = _bubbleBody,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.25, Direction = 270 },
        };
        var tail = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L14,0 L7,8 Z"),
            Fill = Glass.Wanted ? new SolidColorBrush(Color.FromArgb(0xE6, 0xF1, 0xF2, 0xF8)) : _bubble.Background,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, -1, 0, 0),
        };
        var bubbleWrap = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, WinH - CatY0 - 8),
            Visibility = Visibility.Collapsed,
            Opacity = 0,
        };
        bubbleWrap.Children.Add(_bubble);
        bubbleWrap.Children.Add(tail);
        _bubbleWrap = bubbleWrap;

        var root = new Grid();
        root.Children.Add(_canvas);
        root.Children.Add(bubbleWrap);
        Content = root;

        _frame.Tick += (_, _) => Frame();
        _bubbleTimer.Tick += (_, _) => { _bubbleTimer.Stop(); HideBubble(); };

        _canvas.MouseLeftButtonDown += Canvas_Down;
        _canvas.MouseMove += Canvas_Move;
        _canvas.MouseLeftButtonUp += Canvas_Up;
        DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { _dragHover = true; Mood(FaceMood.Surprised, 2); e.Effects = DragDropEffects.Copy; } else e.Effects = DragDropEffects.None; e.Handled = true; };
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        DragLeave += (_, _) => _dragHover = false;
        Drop += (_, e) =>
        {
            _dragHover = false;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                FilesDropped?.Invoke(files);
                Mood(FaceMood.Happy, 2.5); Hop(260);
                Say(files.Length == 1 ? "Saved to the shelf" : $"Saved {files.Length} files to the shelf", 3);
            }
            e.Handled = true;
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            var ex = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
            ex = (ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | WS_EX_TRANSPARENT) & ~Native.WS_EX_APPWINDOW;
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        };
        _m.Landed += OnLanded;
        _m.LostFooting += () => { if (_state != State.Dangle) { _leaping = false; Mood(FaceMood.Surprised, 1.5); Enter(State.Fall, 9999); } };
        Loaded += (_, _) =>
        {
            Stage.Ledges.Retain();
            Stage.Cast.Join(this);
            var wa = SystemParameters.WorkArea;
            _m.X = wa.Left + wa.Width * 0.72;
            _m.Stand(Stage.Ledges.Ground);
            _targetX = _m.X;
            Place();
            _frame.Start();
        };
        Closed += (_, _) =>
        {
            _frame.Stop();
            Stage.Cast.Leave(this);
            Stage.Ledges.Release();
        };
    }

    readonly StackPanel _bubbleWrap;

    // ───────── public API ─────────

    public void ApplyPalette(string color)
    {
        _canvas.Palette = CatArt.Palette(color);
        CatFace.CurrentPalette = _canvas.Palette;
    }

    public void Say(string text, double seconds = 4)
    {
        if (_napUntil > DateTime.Now) return; // napping = do not disturb
        _menuOpen = false;
        _bubbleBody.Children.Clear();
        _bubbleBody.Children.Add(BubbleText(text));
        ShowBubble(seconds);
    }

    public void React(string kind)
    {
        switch (kind)
        {
            case "alert": Mood(FaceMood.Surprised, 1.6); Hop(220); break;
            case "happy": Mood(FaceMood.Happy, 2.5); Hop(300); break;
            case "tired": if (_state is State.Sit or State.Walk) Enter(State.Sleep, 25); break;
        }
    }

    // ───────── the cat among the heroes ─────────

    public string Id => "cat";
    public string DisplayName => "Cat";
    public bool IsHero => false;
    public Point Feet => _m.Feet;
    public Rect Body => CatRect();
    public bool Available => false; // the cat watches; it doesn't spar
    public void Engage(Stage.IActor foe) { }
    public void Disengage(bool won) { }
    public bool TakeHit(Stage.IActor from, double power, string kind) => false;

    /// Something went bang nearby: jump, then scarper the other way.
    public void Startle(Point from)
    {
        if (_state is State.Dangle || _napUntil > DateTime.Now) return;
        Mood(FaceMood.Surprised, 2.2);
        _fleeDir = _m.X >= from.X ? 1 : -1;
        Hop(340);
    }

    // ───────── frame loop ─────────

    void Frame()
    {
        // a drawing or physics hiccup must never take the whole app down
        try { FrameCore(); }
        catch (Exception ex) { App.Note("cat frame: " + ex.Message); }
    }

    void FrameCore()
    {
        var now = DateTime.Now;
        double dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.05);
        _last = now;
        _canvas.T += dt;

        if ((now - _lastSecond).TotalSeconds >= 1) { _lastSecond = now; EverySecond(); }

        var cur = CursorDip();
        if ((cur - _lastCursor).Length > 3) { _lastCursor = cur; _cursorStill = now; }
        var rect = CatRect();
        bool inside = rect.Contains(cur);

        if (!_dragging)
        {
            _dwell = inside && !_menuOpen ? _dwell + dt : 0;
            bool interactive = _menuOpen || _dragHover || _pressed || _dwell >= 0.25;
            SetClickThrough(!interactive);
            double targetOpacity = inside && !interactive ? 0.35 : 1;
            Opacity += (targetOpacity - Opacity) * Math.Min(1, dt * 12);

            // look toward the cursor when it's near, otherwise toward any commotion
            double dx = cur.X - (Left + CatCenterInWindow);
            double dist = Math.Sqrt(dx * dx + Math.Pow(cur.Y - (Top + CatY0 + 40), 2));
            double wantLook = 0;
            if (dist < 260) wantLook = Math.Clamp(dx / 140, -1, 1);
            else if (Stage.Cast.Hotspot is Point hot) wantLook = Math.Clamp((hot.X - _m.X) / 200, -1, 1);
            wantLook *= _canvas.FacingRight ? 1 : -1;
            _canvas.LookOverride += (wantLook - _canvas.LookOverride) * Math.Min(1, dt * 6);

            // purr hearts while being "petted" (cursor resting on it)
            if (_dwell >= 0.25 && !_menuOpen && _state != State.Sleep)
            {
                _heartTimer -= dt;
                if (_heartTimer <= 0) { _canvas.SpawnHeart(); _heartTimer = 0.55; }
            }
        }

        Step(now, dt, cur);
        _canvas.Mood = CurrentMood(now);
        _canvas.Wiggle = _state == State.Crouch;
        _canvas.Grounded = _m.Grounded || _state == State.Dangle;
        _canvas.Advance(dt, _state == State.Walk, _state == State.Sleep);
        Place();
        _canvas.InvalidateVisual();

        _frame.Interval = TimeSpan.FromMilliseconds(_state switch
        {
            State.Walk or State.Dangle or State.Fall or State.Land or State.Crouch => 16,
            State.Sleep when !inside => 90,
            _ => 33,
        });
    }

    void Step(DateTime now, double dt, Point cur)
    {
        switch (_state)
        {
            case State.Walk:
            {
                double step = _dir * _speed * dt;
                bool arrived = (_dir > 0 && _m.X + step >= _targetX) || (_dir < 0 && _m.X + step <= _targetX);
                if (arrived) { _m.Walk(_targetX - _m.X, 4); Enter(State.Sit, Random.Shared.Next(2, 6)); }
                else if (!_m.Walk(step, 16))
                {
                    // the end of a window or card: hop across to another, or sit and look over the edge
                    if (Random.Shared.NextDouble() < 0.55 && TryJump()) break;
                    Enter(State.Sit, Random.Shared.Next(3, 7));
                }
                break;
            }
            case State.Sit:
            case State.Stretch:
            case State.Groom:
                if (now >= _stateUntil && !_menuOpen && _dwell < 0.25) { if (_state == State.Sit) Decide(); else Enter(State.Sit, 3); }
                break;
            case State.Sleep:
                if (_napUntil > now) break;
                if (_sleepByIdle) break; // woken in EverySecond when input resumes
                if (now >= _stateUntil) Enter(State.Sit, 3);
                break;
            case State.Crouch:
                if (now >= _stateUntil)
                {
                    _m.Launch(_jumpVx, _jumpVy);
                    _leaping = true;
                    _canvas.FacingRight = _jumpVx >= 0;
                    Enter(State.Fall, 9999);
                }
                return;
            case State.Dangle:
                Left = cur.X - CatCenterInWindow;
                Top = cur.Y - (CatY0 + 6);
                _m.X = Left + CatCenterInWindow;
                _m.Y = Top + GroundInWindow;
                _dragTrail.Enqueue((now, cur));
                while (_dragTrail.Count > 0 && (now - _dragTrail.Peek().t).TotalMilliseconds > 90) _dragTrail.Dequeue();
                return;
            case State.Fall:
                // stretch out on the way up, paws down on the way down
                _canvas.Pose = _leaping ? (_m.Vy < 120 ? PetPose.Leap : PetPose.Stand) : PetPose.Dangle;
                break;
            case State.Land:
                if (now >= _stateUntil) Enter(State.Sit, Random.Shared.Next(3, 6));
                break;
        }
        _m.Step(dt);
    }

    void OnLanded(double impact)
    {
        _leaping = false;
        if (_state is State.Fall or State.Land || impact > 400) Enter(State.Land, impact > 900 ? 0.32 : 0.2);
        if (_fleeDir != 0 && _m.On != null)
        {
            double to = Math.Clamp(_m.X + _fleeDir * 240, _m.On.X0 + 24, _m.On.X1 - 24);
            _fleeDir = 0;
            if (Math.Abs(to - _m.X) > 30) StartWalk(to, 260);
        }
    }

    void StartWalk(double to, double speed)
    {
        _targetX = to;
        _dir = Math.Sign(_targetX - _m.X);
        if (_dir == 0) { Enter(State.Sit, 2); return; }
        _speed = speed;
        _canvas.FacingRight = _dir > 0;
        Enter(State.Walk, 60);
    }

    /// Hop over to another window, card or the floor, if one is in reach.
    bool TryJump()
    {
        if (!_s.CharactersOnWindows && _m.On?.Kind == Stage.LedgeKind.Ground) return false;
        var pick = Stage.Ledges.PickTarget(_m.On, _m.X, _m.Y, 460, 300);
        if (pick == null) return false;
        var (l, tx) = pick.Value;
        if (!Stage.Ledges.PlanJump(_m.X, _m.Y, tx, l.Y, _m.Gravity, 1100, out _jumpVx, out _jumpVy)) return false;
        _canvas.FacingRight = tx > _m.X;
        Enter(State.Crouch, 0.45);
        return true;
    }

    /// The cursor's been sitting still just above: pounce on it.
    bool TryPounce(Point cur)
    {
        if (_m.On == null || DateTime.Now < _nextPounce) return false;
        double dx = cur.X - _m.X, up = _m.Y - cur.Y;
        if (Math.Abs(dx) < 50 || Math.Abs(dx) > 260 || up < 40 || up > 190) return false;
        double tx = Math.Clamp(cur.X, _m.On.X0 + 20, _m.On.X1 - 20);
        double arc = Math.Max(0, up - 34 - Math.Abs(tx - _m.X) * 0.12);
        if (!Stage.Ledges.PlanJump(_m.X, _m.Y, tx, _m.Y, _m.Gravity, 1100, out _jumpVx, out _jumpVy, arc)) return false;
        _nextPounce = DateTime.Now.AddSeconds(45);
        _canvas.FacingRight = dx > 0;
        Mood(FaceMood.Surprised, 1.2);
        Enter(State.Crouch, 0.9);
        return true;
    }

    void Decide()
    {
        var now = DateTime.Now;
        if (_napUntil > now) { Enter(State.Sleep, 9999); return; }
        double roll = Random.Shared.NextDouble();
        var l = _m.On ?? Stage.Ledges.Ground;
        if (roll < 0.40)
        {
            double dist = Random.Shared.Next(80, 420) * (Random.Shared.Next(2) == 0 ? -1 : 1);
            double to = Math.Clamp(_m.X + dist, l.X0 + 30, l.X1 - 30);
            if (Math.Abs(to - _m.X) < 30) { Enter(State.Sit, 3); return; }
            StartWalk(to, Random.Shared.Next(85, 135));
        }
        else if (roll < 0.56 && _s.CharactersOnWindows && TryJump()) { }
        else if (roll < 0.64) Enter(State.Stretch, 1.8);
        else if (roll < 0.71) Enter(State.Groom, 3.2);
        else if (roll < 0.86) Enter(State.Sleep, Random.Shared.Next(15, 45));
        else Enter(State.Sit, Random.Shared.Next(2, 6));
    }

    void Enter(State st, double seconds)
    {
        _state = st;
        _stateUntil = DateTime.Now.AddSeconds(seconds);
        _canvas.Pose = st switch
        {
            State.Walk => PetPose.Stand,
            State.Sleep => PetPose.Loaf,
            State.Dangle => PetPose.Dangle,
            State.Fall => _leaping ? PetPose.Leap : PetPose.Dangle,
            State.Land => PetPose.Squash,
            State.Crouch => PetPose.Crouch,
            State.Stretch => PetPose.Stretch,
            State.Groom => PetPose.Groom,
            _ => PetPose.Sit,
        };
        if (st != State.Sleep) _sleepByIdle = false;
    }

    void EverySecond()
    {
        KeepOnTop();

        // hide during full-screen games / videos / presentations
        Native.SHQueryUserNotificationState(out int qs);
        bool fs = qs is 2 or 3 or 4;
        if (fs != _fsHidden) { _fsHidden = fs; Visibility = fs ? Visibility.Hidden : Visibility.Visible; }

        double idle = UserIdleSeconds();

        // nap when you step away, wake up when you're back
        if (idle > 90 && _state == State.Sit) { Enter(State.Sleep, 99999); _sleepByIdle = true; _idleSleepStartedSec = idle; }
        if (_sleepByIdle && idle < 2)
        {
            double awayMin = _activeAwaySeconds / 60;
            Enter(State.Sit, 4);
            Mood(FaceMood.Happy, 2);
            if (awayMin >= 10) Say($"Welcome back! You were away {Math.Round(awayMin)} min.", 5);
        }
        _activeAwaySeconds = idle;

        // a still cursor just above is irresistible
        if (_state == State.Sit && !_menuOpen && (DateTime.Now - _cursorStill).TotalSeconds > 1.2 && Random.Shared.NextDouble() < 0.35)
            TryPounce(_lastCursor);

        // stretch reminder after a long unbroken stretch of work
        if (idle < 60) _activeSeconds += 1;
        else if (idle > 300) _activeSeconds = 0;
        if (_s.BreakReminderMinutes > 0 && _activeSeconds >= _s.BreakReminderMinutes * 60)
        {
            _activeSeconds = 0;
            Mood(FaceMood.Happy, 3); Hop(320);
            Say($"You've been at it for {_s.BreakReminderMinutes} minutes. Time to stretch and grab some water?", 12);
        }
    }
    double _activeAwaySeconds;

    FaceMood CurrentMood(DateTime now)
    {
        if (now < _moodUntil) return _moodOverride;
        return _state switch
        {
            State.Sleep => FaceMood.Sleep,
            State.Dangle or State.Fall when !_leaping => FaceMood.Surprised,
            State.Groom or State.Stretch => FaceMood.Content,
            _ when _dwell >= 0.25 => FaceMood.Content,
            _ => FaceMood.Awake,
        };
    }

    void Mood(FaceMood m, double seconds) { _moodOverride = m; _moodUntil = DateTime.Now.AddSeconds(seconds); }

    void Hop(double v)
    {
        if (_state is State.Dangle or State.Fall or State.Crouch || !_m.Grounded) return;
        if (_state == State.Sleep && !_sleepByIdle) Enter(State.Sit, 4);
        if (_state == State.Walk) Enter(State.Sit, 3);
        _m.Launch(0, -v);
    }

    // ───────── mouse ─────────

    void Canvas_Down(object sender, MouseButtonEventArgs e)
    {
        _pressed = true;
        _pressAt = CursorDip();
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    void Canvas_Move(object sender, MouseEventArgs e)
    {
        if (!_pressed || _dragging) return;
        var p = CursorDip();
        if (Math.Abs(p.X - _pressAt.X) + Math.Abs(p.Y - _pressAt.Y) < 6) return;
        _dragging = true;
        CloseMenu();
        _m.TakeOff();
        _dragTrail.Clear();
        Enter(State.Dangle, 9999);
    }

    void Canvas_Up(object sender, MouseButtonEventArgs e)
    {
        _canvas.ReleaseMouseCapture();
        bool wasDrag = _dragging;
        _pressed = _dragging = false;
        e.Handled = true;
        if (wasDrag)
        {
            // let go: it keeps the speed you threw it with
            Vector v = default;
            if (_dragTrail.Count >= 2)
            {
                var a = _dragTrail.Peek();
                var b = System.Linq.Enumerable.Last(_dragTrail);
                v = (b.p - a.p) / Math.Max(0.016, (b.t - a.t).TotalSeconds);
            }
            _leaping = false;
            _m.Launch(Math.Clamp(v.X, -1200, 1200), Math.Clamp(v.Y, -1200, 800));
            Enter(State.Fall, 9999);
            return;
        }
        if (_menuOpen) CloseMenu(); else OpenMenu();
    }

    // ───────── bubbles ─────────

    void OpenMenu()
    {
        _menuOpen = true;
        if (_state == State.Sleep) Enter(State.Sit, 6);
        _bubbleBody.Children.Clear();
        _bubbleBody.Children.Add(BubbleText(_napUntil > DateTime.Now ? "Zzz… want me up?" : "Meow? What can I do?"));
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), MaxWidth = 230 };
        row.Children.Add(BubbleButton("Focus 25 min", () => Command?.Invoke("focus25")));
        row.Children.Add(BubbleButton("Play / pause", () => Command?.Invoke("playpause")));
        row.Children.Add(BubbleButton("Open island", () => Command?.Invoke("island")));
        row.Children.Add(BubbleButton("Find my iPhone", () => Command?.Invoke("ringphone")));
        row.Children.Add(_napUntil > DateTime.Now
            ? BubbleButton("Wake up", () => { _napUntil = DateTime.MinValue; Enter(State.Sit, 3); Mood(FaceMood.Happy, 2); })
            : BubbleButton("Nap 30 min", () => { _napUntil = DateTime.Now.AddMinutes(30); Enter(State.Sleep, 99999); }));
        _bubbleBody.Children.Add(row);
        ShowBubble(8);
    }

    void CloseMenu() { if (_menuOpen) { _menuOpen = false; HideBubble(); } }

    void ShowBubble(double seconds)
    {
        _bubbleWrap.Visibility = Visibility.Visible;
        _bubbleWrap.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        _bubbleTimer.Stop(); _bubbleTimer.Interval = TimeSpan.FromSeconds(seconds); _bubbleTimer.Start();
    }

    void HideBubble()
    {
        _menuOpen = false;
        var a = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        a.Completed += (_, _) => { if (_bubbleWrap.Opacity < 0.05) _bubbleWrap.Visibility = Visibility.Collapsed; };
        _bubbleWrap.BeginAnimation(OpacityProperty, a);
    }

    static readonly Brush InkBrush = Fz(Color.FromRgb(0x4A, 0x34, 0x26));
    static readonly Brush ChipBrush = Fz(Color.FromRgb(0xF3, 0xE4, 0xD3));
    static Brush Fz(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    static TextBlock BubbleText(string t) => new()
    {
        Text = t, FontSize = 12.5, Foreground = InkBrush, TextWrapping = TextWrapping.Wrap, MaxWidth = 228,
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontWeight = FontWeights.SemiBold,
    };

    Button BubbleButton(string label, Action act)
    {
        var b = new Button
        {
            Content = label, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(0, 4, 5, 0),
            Template = ChipTemplate(),
        };
        b.Click += (_, e) => { e.Handled = true; HideBubble(); act(); };
        return b;
    }

    static ControlTemplate? _chipTemplate;
    static ControlTemplate ChipTemplate()
    {
        if (_chipTemplate != null) return _chipTemplate;
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, ChipBrush);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.PaddingProperty, new Thickness(9, 4, 9, 4));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(TextElement.FontSizeProperty, 11.5);
        cp.SetValue(TextElement.ForegroundProperty, InkBrush);
        cp.SetValue(TextElement.FontWeightProperty, FontWeights.SemiBold);
        border.AppendChild(cp);
        return _chipTemplate = new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    // ───────── helpers ─────────

    void Place()
    {
        if (_state == State.Dangle) return;
        Left = Math.Round(_m.X - CatCenterInWindow);
        Top = Math.Round(_m.Y - GroundInWindow);
    }

    Rect CatRect() => new(Left + CatX0 + 14, Top + CatY0 + 6, 92, 88);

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

/// <summary>Body pose, all in the cat's local 120×100 box (facing right, ground at y = 92).</summary>
public struct PetPose
{
    public double BodyX, BodyY, BodyRx, BodyRy, HeadX, HeadY, HeadR;
    public double FrontX1, FrontX2, FrontTop, FrontLen, BackX1, BackX2, BackTop, BackLen, LegW;
    public double TailBX, TailBY, TailCX, TailCY, TailTX, TailTY, TailFront, Look;
    /// Body tilt (degrees, front down) and leg reach (degrees: front legs forward, back legs back).
    public double Tilt, LegTilt;

    public static readonly PetPose Stand = new()
    {
        BodyX = 54, BodyY = 66, BodyRx = 30, BodyRy = 16, HeadX = 87, HeadY = 45, HeadR = 18,
        FrontX1 = 70, FrontX2 = 78, FrontTop = 70, FrontLen = 21, BackX1 = 31, BackX2 = 39, BackTop = 70, BackLen = 21, LegW = 8,
        TailBX = 27, TailBY = 60, TailCX = 6, TailCY = 56, TailTX = 12, TailTY = 32, TailFront = 0, Look = 0.55,
    };
    public static readonly PetPose Sit = new()
    {
        BodyX = 58, BodyY = 70, BodyRx = 21, BodyRy = 21, HeadX = 60, HeadY = 39, HeadR = 19,
        FrontX1 = 52, FrontX2 = 63, FrontTop = 72, FrontLen = 19, BackX1 = 39, BackX2 = 76, BackTop = 82, BackLen = 9, LegW = 8,
        TailBX = 40, TailBY = 84, TailCX = 32, TailCY = 99, TailTX = 84, TailTY = 95, TailFront = 0.4, Look = 0,
    };
    public static readonly PetPose Loaf = new()
    {
        BodyX = 57, BodyY = 79, BodyRx = 33, BodyRy = 13, HeadX = 83, HeadY = 71, HeadR = 17,
        FrontX1 = 74, FrontX2 = 80, FrontTop = 88, FrontLen = 1, BackX1 = 34, BackX2 = 40, BackTop = 88, BackLen = 1, LegW = 8,
        TailBX = 27, TailBY = 82, TailCX = 42, TailCY = 98, TailTX = 74, TailTY = 94, TailFront = 1, Look = 0.25,
    };
    public static readonly PetPose Dangle = new()
    {
        BodyX = 60, BodyY = 60, BodyRx = 14, BodyRy = 22, HeadX = 60, HeadY = 26, HeadR = 19,
        FrontX1 = 53, FrontX2 = 67, FrontTop = 70, FrontLen = 17, BackX1 = 51, BackX2 = 69, BackTop = 74, BackLen = 20, LegW = 7,
        TailBX = 60, TailBY = 80, TailCX = 66, TailCY = 92, TailTX = 58, TailTY = 99, TailFront = 0, Look = 0,
    };
    public static readonly PetPose Squash = new()
    {
        BodyX = 58, BodyY = 76, BodyRx = 27, BodyRy = 16, HeadX = 60, HeadY = 50, HeadR = 19,
        FrontX1 = 50, FrontX2 = 66, FrontTop = 80, FrontLen = 11, BackX1 = 38, BackX2 = 78, BackTop = 84, BackLen = 7, LegW = 8,
        TailBX = 40, TailBY = 86, TailCX = 56, TailCY = 99, TailTX = 89, TailTY = 89, TailFront = 1, Look = 0,
    };

    public static readonly PetPose Crouch = new()
    {
        BodyX = 54, BodyY = 77, BodyRx = 31, BodyRy = 13, HeadX = 89, HeadY = 60, HeadR = 18,
        FrontX1 = 72, FrontX2 = 79, FrontTop = 79, FrontLen = 12, BackX1 = 31, BackX2 = 38, BackTop = 79, BackLen = 12, LegW = 8,
        TailBX = 26, TailBY = 74, TailCX = 10, TailCY = 80, TailTX = 2, TailTY = 68, TailFront = 0, Look = 0.6, Tilt = 4,
    };
    public static readonly PetPose Leap = new()
    {
        BodyX = 56, BodyY = 60, BodyRx = 34, BodyRy = 13, HeadX = 92, HeadY = 47, HeadR = 17,
        FrontX1 = 76, FrontX2 = 83, FrontTop = 62, FrontLen = 18, BackX1 = 28, BackX2 = 35, BackTop = 62, BackLen = 18, LegW = 8,
        TailBX = 24, TailBY = 58, TailCX = 6, TailCY = 52, TailTX = 0, TailTY = 40, TailFront = 0, Look = 0.6, Tilt = -6, LegTilt = 42,
    };
    public static readonly PetPose Stretch = new()
    {
        BodyX = 54, BodyY = 68, BodyRx = 32, BodyRy = 14, HeadX = 92, HeadY = 66, HeadR = 17,
        FrontX1 = 82, FrontX2 = 89, FrontTop = 80, FrontLen = 11, BackX1 = 28, BackX2 = 35, BackTop = 66, BackLen = 25, LegW = 8,
        TailBX = 25, TailBY = 60, TailCX = 12, TailCY = 38, TailTX = 22, TailTY = 16, TailFront = 0, Look = 0.55, Tilt = 16, LegTilt = 18,
    };
    public static readonly PetPose Groom = new()
    {
        BodyX = 58, BodyY = 70, BodyRx = 21, BodyRy = 21, HeadX = 62, HeadY = 40, HeadR = 19,
        FrontX1 = 52, FrontX2 = 70, FrontTop = 52, FrontLen = 14, BackX1 = 39, BackX2 = 76, BackTop = 82, BackLen = 9, LegW = 8,
        TailBX = 40, TailBY = 84, TailCX = 32, TailCY = 99, TailTX = 84, TailTY = 95, TailFront = 0.4, Look = 0.05,
    };

    public static PetPose Lerp(PetPose a, PetPose b, double t)
    {
        double L(double x, double y) => x + (y - x) * t;
        return new PetPose
        {
            BodyX = L(a.BodyX, b.BodyX), BodyY = L(a.BodyY, b.BodyY), BodyRx = L(a.BodyRx, b.BodyRx), BodyRy = L(a.BodyRy, b.BodyRy),
            HeadX = L(a.HeadX, b.HeadX), HeadY = L(a.HeadY, b.HeadY), HeadR = L(a.HeadR, b.HeadR),
            FrontX1 = L(a.FrontX1, b.FrontX1), FrontX2 = L(a.FrontX2, b.FrontX2), FrontTop = L(a.FrontTop, b.FrontTop), FrontLen = L(a.FrontLen, b.FrontLen),
            BackX1 = L(a.BackX1, b.BackX1), BackX2 = L(a.BackX2, b.BackX2), BackTop = L(a.BackTop, b.BackTop), BackLen = L(a.BackLen, b.BackLen), LegW = L(a.LegW, b.LegW),
            TailBX = L(a.TailBX, b.TailBX), TailBY = L(a.TailBY, b.TailBY), TailCX = L(a.TailCX, b.TailCX), TailCY = L(a.TailCY, b.TailCY),
            TailTX = L(a.TailTX, b.TailTX), TailTY = L(a.TailTY, b.TailTY), TailFront = L(a.TailFront, b.TailFront), Look = L(a.Look, b.Look),
            Tilt = L(a.Tilt, b.Tilt), LegTilt = L(a.LegTilt, b.LegTilt),
        };
    }
}

/// <summary>Draws the cat each frame, easing smoothly between poses.</summary>
public sealed class PetCanvas : FrameworkElement
{
    public CatPalette Palette = CatArt.Palette("ginger");
    public PetPose Pose = PetPose.Sit;
    public FaceMood Mood = FaceMood.Awake;
    public bool FacingRight = true, Wiggle, Grounded = true;
    public double T, LookOverride;
    public double BaseLook => _cur.Look;

    PetPose _cur = PetPose.Sit;
    double _walkPhase, _eye = 1;
    DateTime _nextBlink = DateTime.Now.AddSeconds(3);
    readonly List<(double x, double y, double age, bool heart)> _particles = new();
    double _zTimer;

    public void SpawnHeart() => _particles.Add((60 + Random.Shared.Next(-14, 14), _cur.HeadY - _cur.HeadR, 0, true));

    public void Advance(double dt, bool walking, bool sleeping)
    {
        _cur = PetPose.Lerp(_cur, Pose, 1 - Math.Exp(-dt * 15));
        if (walking) _walkPhase += dt * 15; else _walkPhase = 0;

        var now = DateTime.Now;
        double since = (now - _nextBlink).TotalMilliseconds;
        if (since >= 0 && since < 150) _eye = Math.Abs(since - 75) / 75.0;
        else if (since >= 150) { _eye = 1; _nextBlink = now.AddMilliseconds(Random.Shared.Next(2500, 6500)); }

        if (sleeping) { _zTimer -= dt; if (_zTimer <= 0) { _particles.Add((_cur.HeadX + 10, _cur.HeadY - _cur.HeadR, 0, false)); _zTimer = 1.3; } }
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.age += dt;
            if (p.age > 1.6) _particles.RemoveAt(i);
            else _particles[i] = (p.x + (p.heart ? Math.Sin(p.age * 6) * 0.3 : 0.25), p.y - dt * 18, p.age, p.heart);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var p = Palette;
        var q = _cur;
        double breathe = 1 + 0.025 * Math.Sin(T * 2.4);
        double bob = _walkPhase > 0 ? -Math.Abs(Math.Sin(_walkPhase)) * 1.6 : 0;
        double swing = _walkPhase > 0 ? Math.Sin(_walkPhase) * 24 : 0;
        double tailSway = Math.Sin(T * 1.7) * 5 + (Wiggle ? Math.Sin(T * 22) * 6 : 0);
        double wig = Wiggle ? Math.Sin(T * 22) * 1.6 : 0; // the butt wiggle before a pounce

        var outline = Pen(p.Outline, 1.6);
        var furB = CatArt.Shade(p);
        var darkB = CatArt.B(p.FurDark);

        // soft contact shadow (only when standing on something)
        if (Grounded) dc.DrawEllipse(ShadowBrush, null, new Point(q.BodyX, 93), q.BodyRx * 1.2, 4.5);

        bool flip = !FacingRight && q.Look > 0.15;
        if (flip) dc.PushTransform(new ScaleTransform(-1, 1, 60, 0));

        void Tail()
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(q.TailBX, q.TailBY + bob), false, false);
                ctx.QuadraticBezierTo(new Point(q.TailCX, q.TailCY + bob), new Point(q.TailTX + tailSway, q.TailTY + bob), true, true);
            }
            dc.DrawGeometry(null, Pen(p.Outline, 9.2), g);
            dc.DrawGeometry(null, Pen(p.Fur, 6.4), g);
            // darker tip
            var tip = new Point(q.TailTX + tailSway, q.TailTY + bob);
            dc.DrawEllipse(CatArt.B(p.FurDark), null, tip, 3.1, 3.1);
        }

        void Leg(double x, double top, double len, double angle, bool far)
        {
            if (len < 2) return;
            dc.PushTransform(new RotateTransform(angle, x, top + bob));
            var r = new Rect(x - q.LegW / 2, top + bob, q.LegW, len);
            dc.DrawRoundedRectangle(far ? darkB : furB, outline, r, q.LegW / 2, q.LegW / 2);
            dc.DrawEllipse(CatArt.B(p.Belly), null, new Point(x, top + bob + len - 2.5), q.LegW * 0.38, 2.2);
            dc.Pop();
        }

        bool frontFacing = q.Look < 0.2; // sitting / dangling: both front paws are in front of the body
        if (q.TailFront < 0.5) Tail();
        Leg(q.BackX1 + wig, q.BackTop, q.BackLen, -swing + q.LegTilt, true);
        if (!frontFacing) Leg(q.FrontX1, q.FrontTop, q.FrontLen, swing - q.LegTilt, true);

        // body
        var bc = new Point(q.BodyX + wig * 0.5, q.BodyY + bob);
        if (q.Tilt != 0) dc.PushTransform(new RotateTransform(q.Tilt, bc.X, bc.Y));
        dc.DrawEllipse(furB, outline, bc, q.BodyRx, q.BodyRy * breathe);
        dc.DrawEllipse(CatArt.B(p.Belly), null, new Point(bc.X + q.BodyRx * 0.12, bc.Y + q.BodyRy * 0.42), q.BodyRx * 0.55, q.BodyRy * 0.42);
        var stripe = Pen(p.FurDark, 2.2);
        for (int i = -1; i <= 1; i++)
        {
            double sx = bc.X + i * q.BodyRx * 0.32 - q.BodyRx * 0.1;
            dc.DrawLine(stripe, new Point(sx, bc.Y - q.BodyRy * 0.92), new Point(sx + 2, bc.Y - q.BodyRy * 0.55));
        }
        // rim light along the back
        var rim = new StreamGeometry();
        using (var ctx = rim.Open())
        {
            ctx.BeginFigure(new Point(bc.X - q.BodyRx * 0.7, bc.Y - q.BodyRy * 0.55), false, false);
            ctx.QuadraticBezierTo(new Point(bc.X, bc.Y - q.BodyRy * 1.18), new Point(bc.X + q.BodyRx * 0.6, bc.Y - q.BodyRy * 0.62), true, true);
        }
        dc.DrawGeometry(null, RimPen, rim);
        if (q.Tilt != 0) dc.Pop();

        Leg(q.BackX2 + wig, q.BackTop, q.BackLen, swing + q.LegTilt, false);
        if (frontFacing) Leg(q.FrontX1, q.FrontTop, q.FrontLen, swing - q.LegTilt, false);
        Leg(q.FrontX2, q.FrontTop, q.FrontLen, -swing - q.LegTilt, false);
        if (q.TailFront >= 0.5) Tail();

        double look = Math.Clamp(q.Look + LookOverride * 0.5, -1, 1);
        CatArt.DrawFace(dc, new Point(q.HeadX, q.HeadY + bob), q.HeadR, p, Mood, _eye, look, 0, whiskers: true);

        if (flip) dc.Pop();

        foreach (var pt in _particles)
        {
            double a = Math.Max(0, 1 - pt.age / 1.6);
            if (pt.heart) CatArt.DrawHeart(dc, new Point(pt.x, pt.y), 4.5, Color.FromRgb(0xFF, 0x7A, 0x99), a);
            else
            {
                var ft = new FormattedText("z", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 10 + pt.age * 4,
                    CatArt.B(Color.FromRgb(0x8A, 0x9B, 0xD8), a), 1.25);
                dc.DrawText(ft, new Point(pt.x, pt.y));
            }
        }
    }

    static readonly Brush ShadowBrush = MakeShadow();
    static Brush MakeShadow()
    {
        var b = new RadialGradientBrush(Color.FromArgb(70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
        b.Freeze();
        return b;
    }
    static readonly Pen RimPen = MakeRim();
    static Pen MakeRim()
    {
        var p = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    static readonly Dictionary<(Color, double), Pen> Pens = new();
    static Pen Pen(Color c, double w)
    {
        if (Pens.TryGetValue((c, w), out var pen)) return pen;
        pen = new Pen(CatArt.B(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return Pens[(c, w)] = pen;
    }
}
