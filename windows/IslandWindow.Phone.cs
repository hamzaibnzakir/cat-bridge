using System;
using System.Threading.Tasks;
using DynamicIsland.Bridge;
using DynamicIsland.Phone;

namespace DynamicIsland;

/// <summary>
/// Control my iPhone: this PC is a Bluetooth keyboard and mouse for the phone (PhoneHid), and the phone shares its
/// screen over Cat Bridge, shown in the iPhone window (PhoneWindow). Ctrl+Alt+P opens the window.
/// </summary>
public partial class IslandWindow
{
    PhoneHid? _phoneHid;
    PhoneTouch? _phoneTouch;
    (int W, int H, double Scale) _phoneScreen;

    public PhoneHid PhoneHid
    {
        get
        {
            if (_phoneHid == null)
            {
                _phoneHid = new PhoneHid { Log = App.Note };
                _phoneTouch = new PhoneTouch(_phoneHid) { SpeedFactor = Math.Clamp(_s.PhoneDragScale, 0.3, 3) };
                _phoneHid.Changed += () => Dispatcher.BeginInvoke(() => PhoneControlChanged?.Invoke());
            }
            return _phoneHid;
        }
    }

    public PhoneTouch PhoneTouch { get { _ = PhoneHid; return _phoneTouch!; } }

    /// For Cat Center's status rows.
    public event Action? PhoneControlChanged;

    /// Called at start-up: Bluetooth control comes back on if it was on.
    void StartPhoneControlIfWanted()
    {
        if (_s.PhoneControl) _ = StartPhoneControl();
    }

    public async Task StartPhoneControl()
    {
        if (!_s.PhoneControl) { _s.PhoneControl = true; _s.Save(); }
        await PhoneHid.StartAsync();
        if (PhoneHid.State == PhoneHid.Status.Unsupported)
            ShowNotice("Can't control the iPhone from this PC", PhoneHid.Problem ?? "Bluetooth can't act as a keyboard here.");
    }

    public async Task StopPhoneControl()
    {
        _s.PhoneControl = false; _s.Save();
        if (_phoneHid != null) await _phoneHid.StopAsync();
    }

    public void SetPhoneDragScale(double v)
    {
        _s.PhoneDragScale = v; _s.Save();
        if (_phoneTouch != null) _phoneTouch.SpeedFactor = v;
    }

    public void OpenPhoneWindow()
    {
        var w = PhoneWindow.Show(PhoneHid, PhoneTouch, () => _ = StartPhoneControl());
        if (_phoneScreen.W > 0) { w.SetPhoneSize(Math.Min(_phoneScreen.W, _phoneScreen.H) / _phoneScreen.Scale, Math.Max(_phoneScreen.W, _phoneScreen.H) / _phoneScreen.Scale); w.Started(); }
        if (PhoneHid.State == PhoneHid.Status.Off && _s.PhoneControl) _ = StartPhoneControl();
    }

    // ───────── the phone's screen, from the bridge (background threads) ─────────

    int _phoneFrames;

    void IBridgeHost.PhoneScreenStarted(int width, int height, double scale)
    {
        _phoneScreen = (width, height, scale);
        _phoneFrames = 0;
        App.Note($"iPhone screen sharing started: {width}x{height} px, @{scale}x");
        Dispatcher.BeginInvoke(() =>
        {
            // the touch maths works in the phone's points, portrait
            double w = Math.Min(width, height) / scale, h = Math.Max(width, height) / scale;
            PhoneTouch.WidthPts = w; PhoneTouch.HeightPts = h;
            if (PhoneWindow.Current == null && _s.PhoneWindowAutoOpen) OpenPhoneWindow();
            PhoneWindow.Current?.SetPhoneSize(w, h);
            PhoneWindow.Current?.Started();
        });
    }

    void IBridgeHost.PhoneScreenFrame(byte[] jpeg, int orientation)
    {
        if (System.Threading.Interlocked.Increment(ref _phoneFrames) == 1) App.Note($"iPhone screen: first picture ({jpeg.Length / 1024} KB, orientation {orientation})");
        PhoneWindow.Current?.Frame(jpeg, orientation);
    }

    void IBridgeHost.PhoneScreenStopped()
    {
        App.Note($"iPhone screen sharing stopped after {_phoneFrames} pictures");
        _phoneScreen = default;
        PhoneWindow.Current?.Stopped();
    }
}
