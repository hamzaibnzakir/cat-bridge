using System;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Threading;
using System.Windows.Forms;

namespace DynamicIsland.FaceId;

/// <summary>
/// Uses the screen to light your face in the dark, like a selfie "front flash": a white ring around the edges of the
/// main screen at full brightness, with the middle left open so the sign-in tile stays visible and clickable.
/// A webcam has no infrared light (Windows Hello cameras do), so this is what makes face unlock work at night.
/// Safe to call from any thread; Off() restores the screen's brightness.
/// </summary>
public sealed class ScreenLight : IDisposable
{
    readonly object _lock = new();
    LightForm? _form;
    Thread? _thread;
    byte? _savedBrightness;

    public bool IsOn { get; private set; }

    public void On(string? message = null)
    {
        lock (_lock)
        {
            if (IsOn) return;
            IsOn = true;
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                try
                {
                    Application.EnableVisualStyles();
                    _form = new LightForm(message ?? "Lighting your face… look at the camera");
                    _form.Shown += (_, _) => ready.Set();
                    Application.Run(_form);
                }
                catch (Exception ex) { FaceLog.Write(ex); }
                finally { ready.Set(); }
            }) { IsBackground = true, Name = "ScreenLight" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait(1500);
            _savedBrightness ??= GetBrightness();
            SetBrightness(100);
        }
    }

    public void Off()
    {
        lock (_lock)
        {
            if (!IsOn) return;
            IsOn = false;
            var f = _form; _form = null;
            try { if (f != null && f.IsHandleCreated) f.BeginInvoke(new Action(f.Close)); } catch { }
            if (_savedBrightness is byte b) SetBrightness(b);
            _savedBrightness = null;
        }
    }

    public void Dispose() => Off();

    // ───────── laptop screen brightness (WMI; no effect on desktop monitors, which is fine) ─────────

    static byte? GetBrightness()
    {
        try
        {
            using var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorBrightness"));
            foreach (ManagementObject o in s.Get()) using (o) return (byte)o["CurrentBrightness"];
        }
        catch (Exception ex) { FaceLog.Write(ex); }
        return null;
    }

    static void SetBrightness(byte level)
    {
        try
        {
            using var c = new ManagementClass(@"root\WMI", "WmiMonitorBrightnessMethods", null);
            foreach (ManagementObject o in c.GetInstances()) using (o) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, level });
        }
        catch (Exception ex) { FaceLog.Write(ex); }
    }

    /// The white ring. It never takes focus and clicks go through it, so typing a password still works.
    sealed class LightForm : Form
    {
        readonly string _message;

        public LightForm(string message)
        {
            _message = message;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            var screen = Screen.PrimaryScreen ?? Screen.AllScreens.First();
            Bounds = screen.Bounds;
            DoubleBuffered = true;

            // a ring: the whole screen minus a hole in the middle where the sign-in tile is
            int edge = (int)(Math.Min(Bounds.Width, Bounds.Height) * 0.22);
            var hole = new Rectangle(edge, edge, Bounds.Width - 2 * edge, Bounds.Height - 2 * edge);
            var region = new Region(new Rectangle(0, 0, Bounds.Width, Bounds.Height));
            region.Exclude(hole);
            Region = region;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var font = new Font("Segoe UI", 14f);
            using var brush = new SolidBrush(Color.FromArgb(150, 150, 150));
            var size = e.Graphics.MeasureString(_message, font);
            e.Graphics.DrawString(_message, font, brush, (Width - size.Width) / 2, Height - size.Height - Math.Min(Width, Height) * 0.08f);
        }
    }
}
