using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace DynamicIsland;

/// <summary>
/// Cat Bridge's own liquid glass: real frosted backdrops from Windows where it can draw them (Windows 11 22H2 and
/// later, with transparency effects on), plus glass brushes for cards, rims and highlights. Falls back to solid
/// colours cleanly anywhere glass can't work.
/// </summary>
public static class Glass
{
    static bool _wanted = true;
    static bool? _supported;

    /// The user's choice (Cat Center → Liquid Glass). Set at start-up from settings.
    public static bool Wanted { get => _wanted; set { _wanted = value; } }

    /// Windows can draw a real frosted backdrop behind our windows (checked once; Recheck() after changes).
    public static bool Supported => _supported ??= Environment.OSVersion.Version.Build >= 22621 && TransparencyOn();

    /// Look again (after Windows' transparency switch or the Liquid Glass setup changed).
    public static void Recheck() => _supported = null;

    /// Glass is on: wanted and possible.
    public static bool On => Wanted && Supported;

    /// Windows' own "Transparency effects" switch (Settings → Personalisation → Colours).
    public static bool TransparencyOn()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("EnableTransparency") is not int v || v != 0;
        }
        catch { return true; }
    }

    public enum Backdrop { None = 1, Mica = 2, Acrylic = 3, Tabbed = 4 }

    /// <summary>
    /// Gives a normal (non-layered) window a real frosted backdrop. Call from SourceInitialized; the window's
    /// Background must be transparent (or translucent) for it to show. Returns false where Windows can't do it.
    /// </summary>
    public static bool ApplyBackdrop(Window w, Backdrop kind = Backdrop.Acrylic)
    {
        try
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return false;
            if (!On) return false;
            var src = HwndSource.FromHwnd(h);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(h, ref m);
            int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4);
            int type = (int)kind;
            return DwmSetWindowAttribute(h, 38, ref type, 4) == 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// A blur that stays on even when the window is never active (Windows draws its normal backdrops flat on
    /// inactive windows). For always-there surfaces like the dock. Call after ApplyBackdrop(w, Backdrop.None).
    /// tint is ARGB.
    /// </summary>
    public static bool AlwaysBlur(Window w, uint tintArgb)
    {
        try
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero || !On) return false;
            // the accent colour is ABGR
            uint a = tintArgb >> 24, r = (tintArgb >> 16) & 0xFF, g = (tintArgb >> 8) & 0xFF, b = tintArgb & 0xFF;
            var accent = new ACCENT_POLICY { AccentState = 4 /*ACCENT_ENABLE_ACRYLICBLURBEHIND*/, AccentFlags = 2, GradientColor = (a << 24) | (b << 16) | (g << 8) | r };
            int size = Marshal.SizeOf(accent);
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WINCOMPATTRDATA { Attribute = 19 /*WCA_ACCENT_POLICY*/, Data = ptr, SizeOfData = size };
                return SetWindowCompositionAttribute(h, ref data) != 0;
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { return false; }
    }

    // ───────── brushes ─────────

    static Brush Freeze(Brush b) { b.Freeze(); return b; }

    /// A pane of glass: a little white light, brighter at the top.
    public static Brush Pane(byte top = 0x1C, byte bottom = 0x0C) => Freeze(new LinearGradientBrush(
        Color.FromArgb(top, 0xFF, 0xFF, 0xFF), Color.FromArgb(bottom, 0xFF, 0xFF, 0xFF), new Point(0, 0), new Point(0, 1)));

    /// The bright refracting edge of glass: light catches the top-left, fades along the sides, glints again
    /// at the bottom-right.
    public static Brush Rim(byte strength = 0x66) => Freeze(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(strength, 0xFF, 0xFF, 0xFF), 0),
        new(Color.FromArgb((byte)(strength / 4), 0xFF, 0xFF, 0xFF), 0.35),
        new(Color.FromArgb((byte)(strength / 6), 0xFF, 0xFF, 0xFF), 0.7),
        new(Color.FromArgb((byte)(strength / 2), 0xFF, 0xFF, 0xFF), 1),
    }, new Point(0, 0), new Point(1, 1)));

    /// A thin specular line along the top edge of a pane (fades out at both ends).
    public static Brush Highlight(byte strength = 0x70) => Freeze(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0),
        new(Color.FromArgb(strength, 0xFF, 0xFF, 0xFF), 0.3),
        new(Color.FromArgb((byte)(strength / 2), 0xFF, 0xFF, 0xFF), 0.7),
        new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 1),
    }, new Point(0, 0), new Point(1, 0)));

    /// Dark smoked glass for popups that sit over anything (readable over bright and busy backgrounds).
    public static Brush Smoke(byte alpha = 0xD0) => Freeze(new LinearGradientBrush(
        Color.FromArgb(alpha, 0x26, 0x27, 0x2E), Color.FromArgb((byte)Math.Min(255, alpha + 0x14), 0x12, 0x12, 0x16), new Point(0, 0), new Point(0, 1)));

    /// Popup background: smoked glass when liquid glass is wanted, otherwise the given solid colour.
    public static Brush PopupFill(Color solid, byte alpha = 0xE8) => Wanted ? Smoke(alpha) : Freeze(new SolidColorBrush(solid));

    /// Popup border: a glass rim when liquid glass is wanted, otherwise the given solid colour.
    public static Brush PopupEdge(Color solid) => Wanted ? Rim(0x60) : Freeze(new SolidColorBrush(solid));

    /// Light frosted glass (the cat's speech bubble).
    public static Brush Frost() => Freeze(new LinearGradientBrush(
        Color.FromArgb(0xF6, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xE6, 0xF1, 0xF2, 0xF8), new Point(0, 0), new Point(0, 1)));

    // ───────── Win32 ─────────

    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct ACCENT_POLICY { public int AccentState, AccentFlags; public uint GradientColor; public int AnimationId; }
    [StructLayout(LayoutKind.Sequential)] struct WINCOMPATTRDATA { public int Attribute; public IntPtr Data; public int SizeOfData; }
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WINCOMPATTRDATA d);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
