using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace DynamicIsland;

/// <summary>
/// Liquid glass on every app window, done by Cat Bridge itself (no add-ons): Windows 11 draws a frosted backdrop
/// (Acrylic or Mica) behind each window's title bar and frame, rounds its corners, and gives it a light glass edge.
/// It asks Windows for these through the same public settings apps use for themselves (DwmSetWindowAttribute),
/// so nothing is injected into other programs. New windows get it as they open. Off puts every window back.
/// </summary>
public static class GlassWindows
{
    public enum Material { Acrylic = 3, Mica = 2, MicaAlt = 4 }

    static bool _on;
    static Material _material = Material.Acrylic;
    static bool _darkTitles = true;
    static uint _edge = 0x00A09890; // COLORREF (0x00BBGGRR): a soft light edge
    static readonly HashSet<IntPtr> _done = new();
    static DispatcherTimer? _sweep;
    static IntPtr _hookShow, _hookFg;
    static WinEventProc? _proc; // kept alive while hooked
    static readonly uint Self = (uint)Environment.ProcessId;

    public static bool On => _on;
    /// How many windows have the look right now (for Cat Center).
    public static int Count { get { lock (_done) return _done.Count; } }
    /// The last thing Windows said no to, if anything (for the log and Cat Center).
    public static string? LastError { get; private set; }
    /// What happened per window, newest last (for the log and checks).
    public static readonly List<string> Journal = new();

    public static bool Supported => Environment.OSVersion.Version.Build >= 22621;

    /// Turns the look on (or updates it) with these choices.
    public static void Start(Material material, bool darkTitles, uint edgeColorRef)
    {
        if (!Supported) return;
        bool changed = _on && (material != _material || darkTitles != _darkTitles || edgeColorRef != _edge);
        _material = material; _darkTitles = darkTitles; _edge = edgeColorRef;
        if (changed) lock (_done) _done.Clear();
        if (!_on)
        {
            _on = true;
            _proc = OnEvent;
            _hookShow = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            _hookFg = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            // a slow sweep catches anything the events missed (and forgets closed windows)
            _sweep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _sweep.Tick += (_, _) => Sweep();
            _sweep.Start();
        }
        Sweep();
    }

    /// Puts every window back the way the app had it.
    public static void Stop()
    {
        if (!_on) return;
        _on = false;
        _sweep?.Stop(); _sweep = null;
        if (_hookShow != IntPtr.Zero) UnhookWinEvent(_hookShow);
        if (_hookFg != IntPtr.Zero) UnhookWinEvent(_hookFg);
        _hookShow = _hookFg = IntPtr.Zero;
        List<IntPtr> list;
        lock (_done) { list = new List<IntPtr>(_done); _done.Clear(); }
        foreach (var h in list) Reset(h);
    }

    static void OnEvent(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || h == IntPtr.Zero) return; // OBJID_WINDOW only
        try { Apply(h); } catch { }
    }

    static void Sweep()
    {
        if (!_on) return;
        var seen = new HashSet<IntPtr>();
        EnumWindows((h, _) => { seen.Add(h); try { Apply(h); } catch { } return true; }, IntPtr.Zero);
        lock (_done) _done.RemoveWhere(h => !seen.Contains(h) || !IsWindow(h));
    }

    /// A normal app window: top-level, visible, has a title bar, and isn't ours or part of the shell.
    static bool Eligible(IntPtr h)
    {
        if (!IsWindowVisible(h) || GetAncestor(h, 2 /*GA_ROOT*/) != h) return false;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == Self || pid == 0) return false;
        long st = GetWindowLongPtr(h, -16).ToInt64(), ex = GetWindowLongPtr(h, -20).ToInt64();
        if ((st & 0x00C00000) != 0x00C00000) return false;       // WS_CAPTION
        if ((st & 0x40000000) != 0) return false;                // WS_CHILD
        if ((ex & 0x80) != 0) return false;                      // WS_EX_TOOLWINDOW
        var cls = Class(h);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow") return false;
        return true;
    }

    static void Apply(IntPtr h)
    {
        if (!_on) return;
        lock (_done) if (_done.Contains(h)) return;
        if (!Eligible(h)) return;
        int hr = 0;
        if (_darkTitles) { int dark = 1; hr |= DwmSetWindowAttribute(h, 20, ref dark, 4); }
        int round = 2; hr |= DwmSetWindowAttribute(h, 33, ref round, 4);
        int edge = unchecked((int)_edge); hr |= DwmSetWindowAttribute(h, 34, ref edge, 4);
        int backdrop = (int)_material; int bhr = DwmSetWindowAttribute(h, 38, ref backdrop, 4);
        if (bhr != 0 || hr != 0) LastError = $"0x{(bhr != 0 ? bhr : hr):X8} on \"{Class(h)}\"";
        lock (Journal) { Journal.Add($"{Class(h)} hr=0x{hr:X8} backdrop=0x{bhr:X8}"); if (Journal.Count > 200) Journal.RemoveAt(0); }
        lock (_done) _done.Add(h);
    }

    static void Reset(IntPtr h)
    {
        if (!IsWindow(h)) return;
        int auto = 0; DwmSetWindowAttribute(h, 38, ref auto, 4);              // DWMSBT_AUTO: whatever the app chose
        int corner = 0; DwmSetWindowAttribute(h, 33, ref corner, 4);          // DWMWCP_DEFAULT
        int edge = unchecked((int)0xFFFFFFFF); DwmSetWindowAttribute(h, 34, ref edge, 4); // DWMWA_COLOR_DEFAULT
        if (_darkTitles) { int dark = SystemDark() ? 1 : 0; DwmSetWindowAttribute(h, 20, ref dark, 4); }
    }

    static bool SystemDark()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    /// A COLORREF for a WPF colour.
    public static uint ColorRef(System.Windows.Media.Color c) => (uint)(c.R | (c.G << 8) | (c.B << 16));

    // ───────── Win32 ─────────

    const uint EVENT_OBJECT_SHOW = 0x8002, EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    static string Class(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }
}
