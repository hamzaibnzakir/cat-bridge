using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DynamicIsland;

/// <summary>
/// The Liquid Glass look for Windows itself, done by Cat Bridge alone (nothing else to install, no admin rights):
/// dark mode, transparency effects, a liquid-glass wallpaper and an accent colour taken from it. Remembers what was
/// there so Undo puts it all back. (Glass on every app window is GlassWindows; the glass taskbar is GlassDock.)
/// </summary>
public static class GlassTheme
{
    public static readonly (string Id, string Name)[] Wallpapers = { ("Aurora", "Aurora"), ("Ocean", "Ocean"), ("Ember", "Ember") };

    static string ThemeDir => Path.Combine(AppContext.BaseDirectory, "Theme");
    static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland");
    static string LookBackupPath => Path.Combine(DataDir, "glass-look-backup.json");

    public static string WallpaperFile(string id) => Path.Combine(ThemeDir, "Wallpapers", $"LiquidGlass-{id}.jpg");
    public static string ThumbFile(string id) => Path.Combine(ThemeDir, "Wallpapers", $"thumb-{id.ToLowerInvariant()}.jpg");

    public static int WindowsBuild => Environment.OSVersion.Version.Build;
    public static bool IsWindows11 => WindowsBuild >= 22000;

    // ───────── Windows look (no admin needed) ─────────

    const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string Dwm = @"Software\Microsoft\Windows\DWM";
    const string Desktop = @"Control Panel\Desktop";

    sealed class LookBackup
    {
        public int? AppsUseLightTheme { get; set; }
        public int? SystemUsesLightTheme { get; set; }
        public int? EnableTransparency { get; set; }
        public int? ColorPrevalence { get; set; }
        public int? DwmColorPrevalence { get; set; }
        public int? AutoColorization { get; set; }
        public string? Wallpaper { get; set; }
        public string? WallpaperStyle { get; set; }
        public string? TileWallpaper { get; set; }
    }

    public static bool LookApplied => File.Exists(LookBackupPath);

    /// Dark mode, transparency, the wallpaper, and an accent colour picked from it. Remembers what was there.
    public static void ApplyLook(string wallpaperId)
    {
        Directory.CreateDirectory(DataDir);
        if (!File.Exists(LookBackupPath))
        {
            var b = new LookBackup
            {
                AppsUseLightTheme = ReadInt(Personalize, "AppsUseLightTheme"),
                SystemUsesLightTheme = ReadInt(Personalize, "SystemUsesLightTheme"),
                EnableTransparency = ReadInt(Personalize, "EnableTransparency"),
                ColorPrevalence = ReadInt(Personalize, "ColorPrevalence"),
                DwmColorPrevalence = ReadInt(Dwm, "ColorPrevalence"),
                AutoColorization = ReadInt(Desktop, "AutoColorization"),
                Wallpaper = CurrentWallpaper(),
                WallpaperStyle = ReadString(Desktop, "WallpaperStyle"),
                TileWallpaper = ReadString(Desktop, "TileWallpaper"),
            };
            File.WriteAllText(LookBackupPath, JsonSerializer.Serialize(b));
        }

        WriteInt(Personalize, "AppsUseLightTheme", 0);
        WriteInt(Personalize, "SystemUsesLightTheme", 0);
        WriteInt(Personalize, "EnableTransparency", 1);
        WriteInt(Personalize, "ColorPrevalence", 0);
        WriteInt(Dwm, "ColorPrevalence", 0);
        WriteInt(Desktop, "AutoColorization", 1);

        // a copy in our data folder, so the wallpaper survives app updates and uninstalls
        var src = WallpaperFile(wallpaperId);
        var dst = Path.Combine(DataDir, "Wallpapers", Path.GetFileName(src));
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        File.Copy(src, dst, overwrite: true);
        SetWallpaper(dst, "10", "0");
        Broadcast();
    }

    public static void UndoLook()
    {
        if (!File.Exists(LookBackupPath)) return;
        var b = JsonSerializer.Deserialize<LookBackup>(File.ReadAllText(LookBackupPath)) ?? new LookBackup();
        RestoreInt(Personalize, "AppsUseLightTheme", b.AppsUseLightTheme);
        RestoreInt(Personalize, "SystemUsesLightTheme", b.SystemUsesLightTheme);
        RestoreInt(Personalize, "EnableTransparency", b.EnableTransparency);
        RestoreInt(Personalize, "ColorPrevalence", b.ColorPrevalence);
        RestoreInt(Dwm, "ColorPrevalence", b.DwmColorPrevalence);
        RestoreInt(Desktop, "AutoColorization", b.AutoColorization);
        if (b.Wallpaper != null && (b.Wallpaper.Length == 0 || File.Exists(b.Wallpaper)))
            SetWallpaper(b.Wallpaper, b.WallpaperStyle ?? "10", b.TileWallpaper ?? "0");
        File.Delete(LookBackupPath);
        Broadcast();
    }

    /// Windows turns transparency off while Energy saver / Battery saver is on.
    public static bool EnergySaverOn()
    {
        try { return GetSystemPowerStatus(out var s) && s.SystemStatusFlag == 1; }
        catch { return false; }
    }

    static void SetWallpaper(string path, string style, string tile)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Desktop))
        {
            k.SetValue("WallpaperStyle", style, RegistryValueKind.String);
            k.SetValue("TileWallpaper", tile, RegistryValueKind.String);
        }
        if (!SystemParametersInfo(0x0014 /*SPI_SETDESKWALLPAPER*/, 0, path, 0x01 | 0x02))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows didn't accept the wallpaper.");
    }

    static string CurrentWallpaper()
    {
        var sb = new StringBuilder(1024);
        return SystemParametersInfo(0x0073 /*SPI_GETDESKWALLPAPER*/, (uint)sb.Capacity, sb, 0) ? sb.ToString() : "";
    }

    static void Broadcast()
    {
        foreach (var area in new[] { "ImmersiveColorSet", "WindowsThemeElement" })
            SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, area, 0x0002, 3000, out _);
    }

    static int? ReadInt(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) is int v ? v : null;
    }

    static string? ReadString(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) as string;
    }

    static void WriteInt(string key, string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    static void RestoreInt(string key, string name, int? value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key);
        if (value is int v) k.SetValue(name, v, RegistryValueKind.DWord);
        else k.DeleteValue(name, throwOnMissingValue: false);
    }

    // ───────── Win32 ─────────

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, string vParam, uint winIni);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, StringBuilder vParam, uint winIni);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
}
