using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static DynamicIsland.Center.Ui;

namespace DynamicIsland.Phone;

/// <summary>
/// Your iPhone on the laptop: its screen (shared from the Cat Bridge app), and the mouse and keyboard to use it.
/// Move the mouse to move the phone's pointer, click to tap, drag to swipe, scroll the wheel to scroll, right-click
/// for a long press. While this window is in front, typing goes to the phone (Ctrl and the Windows key are ⌘).
/// </summary>
public sealed class PhoneWindow : Window
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    static PhoneWindow? _open;
    readonly PhoneHid _hid;
    readonly PhoneTouch _touch;
    readonly Action _startBluetooth;
    readonly Image _screen = new() { Stretch = Stretch.Fill };
    // The phone's screen in its own points (portrait), scaled to fit the window. It always takes the mouse, so you
    // can control the phone even before its screen is shared (watch the pointer on the phone itself).
    readonly Grid _phone = new() { Width = 393, Height = 852, Background = Brushes.Black };
    readonly Border _hit = new() { Background = Brushes.Transparent, Cursor = Cursors.Hand };
    readonly Border _frame;
    readonly StackPanel _empty;
    readonly TextBlock _btText = T("", 12.5, Dim, wrap: false), _scrText = T("", 12.5, Dim, wrap: false);
    readonly Border _btAction;
    readonly RotateTransform _rotate = new();
    readonly HashSet<byte> _held = new();
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Queue<DateTime> _frameTimes = new();
    DateTime _lastFrame = DateTime.MinValue;
    bool _pressing;
    volatile bool _decoding;

    public static PhoneWindow Show(PhoneHid hid, PhoneTouch touch, Action startBluetooth)
    {
        if (_open == null) { _open = new PhoneWindow(hid, touch, startBluetooth); _open.Show(); }
        else { if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal; _open.Activate(); }
        return _open;
    }

    public static PhoneWindow? Current => _open;

    PhoneWindow(PhoneHid hid, PhoneTouch touch, Action startBluetooth)
    {
        _hid = hid; _touch = touch; _startBluetooth = startBluetooth;
        Title = "iPhone · Cat Bridge";
        Width = 430; Height = 900; MinWidth = 300; MinHeight = 480;
        Background = Bg;
        FontFamily = Font;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - Width - 24; Top = Math.Max(wa.Top + 12, wa.Bottom - Height - 12);
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(_screen, BitmapScalingMode.HighQuality);

        // ── status bar
        _btAction = Button("Start", () => _startBluetooth(), primary: true);
        var status = new Grid { Margin = new Thickness(16, 12, 16, 8) };
        status.ColumnDefinitions.Add(new ColumnDefinition());
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lines = new StackPanel();
        lines.Children.Add(_btText);
        lines.Children.Add(_scrText);
        status.Children.Add(lines);
        Grid.SetColumn(_btAction, 1);
        status.Children.Add(_btAction);

        // ── the phone
        _phone.LayoutTransform = _rotate;
        _phone.Children.Add(_screen);
        _phone.Children.Add(_hit);
        _empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(28), IsHitTestVisible = false };
        _empty.Children.Add(Icon("", 34, Accent).Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.Margin = new Thickness(0, 0, 0, 14); }));
        _empty.Children.Add(T("Share your iPhone's screen", 17, Text, FontWeights.SemiBold).Also(t => t.TextAlignment = TextAlignment.Center));
        _empty.Children.Add(T("Open Cat Bridge on the iPhone → Laptop → Share screen with laptop. Or in Control Center, hold Screen Recording and choose Cat Bridge.",
            13, Dim, m: new Thickness(0, 8, 0, 0)).Also(t => t.TextAlignment = TextAlignment.Center));
        _empty.Children.Add(T("You can control the phone without it: move the mouse over this area and watch the pointer on your iPhone, then click to tap.", 12, Faint, m: new Thickness(0, 14, 0, 0)).Also(t => t.TextAlignment = TextAlignment.Center));
        var inner = new Grid { ClipToBounds = true, Background = Brushes.Black };
        inner.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _phone });
        inner.Children.Add(_empty);
        _frame = new Border
        {
            Background = Brushes.Black, CornerRadius = new CornerRadius(34), Padding = new Thickness(10),
            BorderBrush = Edge, BorderThickness = new Thickness(1.5), Margin = new Thickness(16, 4, 16, 10),
            Child = new Border { CornerRadius = new CornerRadius(26), ClipToBounds = true, Child = inner },
        };

        // ── buttons
        var bar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(10, 0, 10, 14) };
        void Add(string glyph, string tip, Func<Task> act) => bar.Children.Add(IconButton(glyph, tip, act));
        Add("", "Home", () => _hid.Consumer(PhoneHid.ConsumerKey.Home));
        Add("", "App switcher (swipe up and hold)", () => _touch.Swipe(0.5, 0.995, 0.5, 0.62, holdEndMs: 450));
        Add("", "Notifications (swipe down from the top left)", () => _touch.Swipe(0.25, 0.002, 0.25, 0.7));
        Add("", "Control Center (swipe down from the top right)", () => _touch.Swipe(0.88, 0.002, 0.88, 0.6));
        Add("", "Spotlight search", () => _hid.Consumer(PhoneHid.ConsumerKey.Spotlight));
        Add("", "Siri", () => _hid.Consumer(PhoneHid.ConsumerKey.Siri));
        Add("", "Show or hide the on-screen keyboard", () => _hid.Consumer(PhoneHid.ConsumerKey.KeyboardToggle));
        Add("", "Type the laptop's clipboard on the phone", PasteClipboard);
        Add("", "Volume down", () => _hid.Consumer(PhoneHid.ConsumerKey.VolumeDown));
        Add("", "Volume up", () => _hid.Consumer(PhoneHid.ConsumerKey.VolumeUp));
        Add("", "Play / pause", () => _hid.Consumer(PhoneHid.ConsumerKey.PlayPause));

        var root = new DockPanel();
        DockPanel.SetDock(status, Dock.Top);
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(status);
        root.Children.Add(bar);
        root.Children.Add(_frame);
        Content = root;

        // ── mouse
        _hit.MouseMove += (_, e) =>
        {
            var (fx, fy) = Spot(e);
            if (_pressing) _touch.DragTo(fx, fy); else _ = _touch.Hover(fx, fy);
        };
        _hit.MouseLeftButtonDown += async (_, e) =>
        {
            e.Handled = true;
            _hit.CaptureMouse();
            _pressing = true;
            var (fx, fy) = Spot(e);
            await _touch.Press(fx, fy);
        };
        _hit.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            _hit.ReleaseMouseCapture();
            if (!_pressing) return;
            _pressing = false;
            var (fx, fy) = Spot(e);
            _touch.DragTo(fx, fy);
            await _touch.Release();
        };
        _hit.MouseRightButtonUp += async (_, e) => { e.Handled = true; var (fx, fy) = Spot(e); await _touch.LongPress(fx, fy); };
        MouseWheel += async (_, e) => { e.Handled = true; await _touch.Wheel(e.Delta); };

        // ── keyboard: the real key state goes to the phone while this window is in front
        PreviewKeyDown += async (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) != 0) return; // Alt+F4 still closes the window
            e.Handled = true;
            if (HidKeys.IsModifier(key)) { await _hid.KeyState(HidKeys.Modifiers(), _held.ToList()); return; }
            var u = HidKeys.ForKey(key);
            if (u == 0) return;
            _held.Add(u);
            await _hid.KeyState(HidKeys.Modifiers(), _held.ToList());
        };
        PreviewKeyUp += async (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            var u = HidKeys.ForKey(key);
            if (u != 0) _held.Remove(u);
            await _hid.KeyState(HidKeys.Modifiers(), _held.ToList());
        };
        Deactivated += async (_, _) => { if (_held.Count > 0) { _held.Clear(); await _hid.KeyState(0, Array.Empty<byte>()); } };

        _hid.Changed += OnHidChanged;
        _tick.Tick += (_, _) => UpdateStatus();
        _tick.Start();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            // WPF has no event for sideways scrolling (touchpad two-finger swipes left/right): catch WM_MOUSEHWHEEL
            HwndSource.FromHwnd(h)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                const int WM_MOUSEHWHEEL = 0x020E;
                if (msg == WM_MOUSEHWHEEL)
                {
                    int delta = unchecked((short)((long)wParam >> 16));
                    _ = _touch.WheelSideways(delta);
                    handled = true;
                }
                return IntPtr.Zero;
            });
            int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4);
            int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
            // liquid glass: a real frosted backdrop behind the whole window, title bar included
            if (!DynamicIsland.Glass.ApplyBackdrop(this)) { Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x10)); int caption = 0x00100E0E; DwmSetWindowAttribute(h, 35, ref caption, 4); }
        };
        Closed += (_, _) => { _hid.Changed -= OnHidChanged; _tick.Stop(); _open = null; };
        UpdateStatus();
    }

    void OnHidChanged() => Dispatcher.BeginInvoke(UpdateStatus);

    /// Where the pointer is on the phone screen, as fractions of its natural (portrait) orientation.
    /// GetPosition is relative to the image before its rotation, so this is already in the phone's own coordinates.
    (double, double) Spot(MouseEventArgs e)
    {
        var p = e.GetPosition(_hit);
        double w = Math.Max(1, _hit.ActualWidth), h = Math.Max(1, _hit.ActualHeight);
        return (Math.Clamp(p.X / w, 0, 1), Math.Clamp(p.Y / h, 0, 1));
    }

    Border IconButton(string glyph, string tip, Func<Task> act)
    {
        var b = new Border
        {
            Width = 40, Height = 40, Margin = new Thickness(3), CornerRadius = new CornerRadius(12), Background = Card,
            BorderBrush = Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = tip,
            Child = Icon(glyph, 16, Text).Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }),
        };
        b.MouseEnter += (_, _) => b.Background = CardHi;
        b.MouseLeave += (_, _) => b.Background = Card;
        b.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            if (!_hid.Ready) { UpdateStatus(true); return; }
            try { await act(); } catch { }
        };
        return b;
    }

    async Task PasteClipboard()
    {
        string text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
        if (text.Length == 0) return;
        if (text.Length > 2000) text = text[..2000];
        await _hid.Type(text);
    }

    void UpdateStatus(bool nudge = false)
    {
        string bt; Brush color; bool showAction = false; string action = "Start";
        switch (_hid.State)
        {
            case PhoneHid.Status.Connected: bt = $"● Controlling {_hid.PhoneName}"; color = Green; break;
            case PhoneHid.Status.Waiting: bt = "● Waiting for the iPhone. Pair it in iPhone Settings → Bluetooth"; color = Yellow; break;
            case PhoneHid.Status.Starting: bt = "● Starting Bluetooth…"; color = Yellow; break;
            case PhoneHid.Status.Unsupported: bt = "● " + (_hid.Problem ?? "Bluetooth can't do this"); color = Red; break;
            case PhoneHid.Status.Failed: bt = "● " + (_hid.Problem ?? "Bluetooth stopped"); color = Red; showAction = true; action = "Try again"; break;
            default: bt = "● Control is off"; color = Dim; showAction = true; break;
        }
        _btText.Text = bt; _btText.Foreground = color;
        _btText.ToolTip = bt;
        _btAction.Visibility = showAction ? Visibility.Visible : Visibility.Collapsed;
        if (_btAction.Child is TextBlock tb) tb.Text = action;
        else if (_btAction.Child is Panel p && p.Children.OfType<TextBlock>().LastOrDefault() is { } t2) t2.Text = action;

        while (_frameTimes.Count > 0 && DateTime.UtcNow - _frameTimes.Peek() > TimeSpan.FromSeconds(2)) _frameTimes.Dequeue();
        bool live = DateTime.UtcNow - _lastFrame < TimeSpan.FromSeconds(4);
        _scrText.Text = live ? $"Screen: live · {_frameTimes.Count / 2.0:0} fps" : _screen.Source == null ? "Screen: not shared" : "Screen: paused (the iPhone stopped sharing)";
        _empty.Visibility = _screen.Source == null ? Visibility.Visible : Visibility.Collapsed;
        _screen.Opacity = live ? 1 : 0.45;
        if (nudge && !_hid.Ready) { _btText.Foreground = Red; }
    }

    // ───────── frames from the iPhone (any thread) ─────────

    /// The phone's screen size in points (portrait), so the picture and the mouse area have its exact shape.
    public void SetPhoneSize(double widthPts, double heightPts) => Dispatcher.BeginInvoke(() =>
    {
        if (widthPts < 200 || heightPts < 300) return;
        _phone.Width = widthPts; _phone.Height = heightPts;
    });

    public void Started() => Dispatcher.BeginInvoke(() => { _lastFrame = DateTime.UtcNow; UpdateStatus(); });

    public void Stopped() => Dispatcher.BeginInvoke(() => { _lastFrame = DateTime.MinValue; UpdateStatus(); });

    public void Frame(byte[] jpeg, int orientation)
    {
        if (_decoding) return; // a newer frame will follow; never queue old ones
        _decoding = true;
        Task.Run(() =>
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = new MemoryStream(jpeg);
                img.EndInit();
                img.Freeze();
                Dispatcher.BeginInvoke(() =>
                {
                    _screen.Source = img;
                    // CGImagePropertyOrientation: 1 upright, 3 upside down, 6 turned right, 8 turned left
                    _rotate.Angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
                    _lastFrame = DateTime.UtcNow;
                    _frameTimes.Enqueue(_lastFrame);
                    if (_empty.Visibility == Visibility.Visible) UpdateStatus();
                });
            }
            catch { }
            finally { _decoding = false; }
        });
    }
}
