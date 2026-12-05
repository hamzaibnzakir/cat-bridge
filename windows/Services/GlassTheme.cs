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
/// The Liquid Glass look for the whole PC:
/// <list type="bullet">
/// <item>Windows itself (no admin): dark mode, transparency on, a liquid-glass wallpaper, accent colour from the wallpaper.</item>
/// <item>The shell (taskbar, Start, notification centre, File Explorer, Settings, menus, window corners) through
/// community Windhawk mods. Windhawk installs from winget; you install the mods in Windhawk, then one click here
/// picks the Liquid Glass theme in each (elevated script, Theme\Apply-WindhawkGlass.ps1).</item>
/// <item>A matching Chrome theme.</item>
/// </list>
/// Every step can be undone.
/// </summary>
public static class GlassTheme
{
    public sealed record Mod(string Id, string Name, string What, Dictionary<string, object> Settings, bool Essential, bool NeedsDwm = false, int MinBuild = 22000)
    {
        public string ThemeKey => Settings.TryGetValue("theme", out var t) ? t.ToString() ?? "" : "";
    }

    public static readonly Mod[] Mods =
    {
        new("windows-11-taskbar-styler", "Windows 11 Taskbar Styler", "Floating frosted taskbar, glass previews, Alt-Tab and volume pop-ups",
            new() { ["theme"] = "LiquidGlass2" }, true),
        new("windows-11-start-menu-styler", "Windows 11 Start Menu Styler", "Frosted Start menu (needs Windows 11 24H2 or later)",
            new() { ["theme"] = "LiquidGlass2" }, true, MinBuild: 26100),
        new("windows-11-notification-center-styler", "Windows 11 Notification Center Styler", "Glass notification centre and quick settings",
            new() { ["theme"] = "LiquidGlass" }, true),
        new("windows-11-file-explorer-styler", "Windows 11 File Explorer Styler", "Liquid glass File Explorer with blur behind it",
            new() { ["theme"] = "OS26 Liquid Glass", ["backgroundTranslucentEffect"] = "acrylicblur" }, true),
        new("translucent-windows", "Translucent Windows", "Frosted title bars, menus and classic apps (Notepad, Control Panel, dialogs)",
            new(), true),
        new("custom-corner-radius", "Custom Window Corner Radius", "Rounder corners on every window",
            new() { ["radius"] = 14, ["smallRadius"] = 8 }, true, NeedsDwm: true),
        new("windows-11-settings-styler", "Windows 11 Settings Styler", "See-through Settings app",
            new() { ["theme"] = "Translucent_Settings11" }, false),
        new("rounded-selection-rectangle", "Rounded Selection Rectangle", "Soft rounded box when you drag-select files",
            new() { ["CornerRadius"] = 8 }, false),
        new("monitor-rounded-edges", "Monitor Rounded Edges", "Rounds the corners of the screen itself, like an iPhone",
            new() { ["radius"] = 14 }, false),
    };

    public static readonly (string Id, string Name)[] Wallpapers = { ("Aurora", "Aurora"), ("Ocean", "Ocean"), ("Ember", "Ember") };

    static string ThemeDir => Path.Combine(AppContext.BaseDirectory, "Theme");
    static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland");
    static string LookBackupPath => Path.Combine(DataDir, "glass-look-backup.json");

    public static string WallpaperFile(string id) => Path.Combine(ThemeDir, "Wallpapers", $"LiquidGlass-{id}.jpg");
    public static string ThumbFile(string id) => Path.Combine(ThemeDir, "Wallpapers", $"thumb-{id.ToLowerInvariant()}.jpg");
    public static string ChromeThemeSource(string id) => Path.Combine(ThemeDir, "Chrome", $"LiquidGlass-{id}");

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

    // ───────── Windhawk ─────────

    public static string WindhawkExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windhawk", "windhawk.exe");
    public static bool WindhawkInstalled => File.Exists(WindhawkExe);

    public enum ModState { NotInstalled, Installed, Glass }

    /// Where Windhawk keeps its settings (from windhawk.ini; the normal install uses HKLM\SOFTWARE\Windhawk).
    static (RegistryHive hive, string path)? WindhawkRoot()
    {
        string root = @"HKEY_LOCAL_MACHINE\SOFTWARE\Windhawk";
        try
        {
            var ini = Path.Combine(Path.GetDirectoryName(WindhawkExe)!, "windhawk.ini");
            if (File.Exists(ini))
                foreach (var line in File.ReadAllLines(ini))
                {
                    var t = line.Trim();
                    if (t.StartsWith("Portable", StringComparison.OrdinalIgnoreCase) && t.EndsWith("1")) return null;
                    if (t.StartsWith("RegistryKey", StringComparison.OrdinalIgnoreCase) && t.Contains('=')) root = t[(t.IndexOf('=') + 1)..].Trim();
                }
        }
        catch { }
        int slash = root.IndexOf('\\');
        if (slash < 0) return null;
        var hive = root[..slash].ToUpperInvariant() switch
        {
            "HKEY_CURRENT_USER" or "HKCU" => RegistryHive.CurrentUser,
            _ => RegistryHive.LocalMachine,
        };
        return (hive, root[(slash + 1)..]);
    }

    public static ModState State(Mod m)
    {
        try
        {
            var root = WindhawkRoot();
            if (root == null) return ModState.NotInstalled;
            using var baseKey = RegistryKey.OpenBaseKey(root.Value.hive, RegistryView.Registry64);
            using var k = baseKey.OpenSubKey($@"{root.Value.path}\Engine\Mods\{m.Id}");
            if (k?.GetValue("LibraryFileName") is not string lib || lib.Length == 0) return ModState.NotInstalled;
            if (m.Settings.Count == 0) return ModState.Glass;
            using var s = k.OpenSubKey("Settings");
            foreach (var (key, want) in m.Settings)
            {
                var have = s?.GetValue(key);
                if (have == null || !string.Equals(have.ToString(), want.ToString(), StringComparison.Ordinal)) return ModState.Installed;
            }
            return ModState.Glass;
        }
        catch { return ModState.NotInstalled; }
    }

    public static bool WindhawkPortable => WindhawkInstalled && WindhawkRoot() == null;

    /// Installs Windhawk with winget (Windows asks for permission once). Reports progress lines.
    public static async Task<(bool ok, string message)> InstallWindhawk(Action<string>? progress = null)
    {
        if (WindhawkInstalled) return (true, "Windhawk is already installed.");
        try
        {
            var psi = new ProcessStartInfo("winget",
                "install --id RamenSoftware.Windhawk -e --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "Couldn't start winget.");
            p.OutputDataReceived += (_, e) =>
            {
                var line = e.Data?.Trim();
                if (!string.IsNullOrEmpty(line) && line.Any(char.IsLetter)) progress?.Invoke(line);
            };
            p.BeginOutputReadLine();
            var err = p.StandardError.ReadToEndAsync();
            var done = await Task.Run(() => p.WaitForExit((int)TimeSpan.FromMinutes(10).TotalMilliseconds));
            if (!done) { try { p.Kill(true); } catch { } return (false, "The install took too long and was stopped."); }
            await err;
            if (WindhawkInstalled) return (true, "Windhawk is installed.");
            return (false, p.ExitCode == 0 ? "winget finished, but Windhawk isn't there. Try the download from windhawk.net." : $"winget couldn't install it (code {p.ExitCode}). Try the download from windhawk.net.");
        }
        catch (Win32Exception)
        {
            return (false, "winget isn't on this PC. Get Windhawk from windhawk.net instead.");
        }
    }

    public static void OpenWindhawk()
    {
        if (WindhawkInstalled) Process.Start(new ProcessStartInfo(WindhawkExe) { UseShellExecute = true });
        else OpenUrl("https://windhawk.net");
    }

    public static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    /// Picks the Liquid Glass theme in every installed mod from the list (one Windows permission prompt).
    public static Task<(bool ok, string message, string[] applied)> ApplyMods(IEnumerable<Mod> mods)
    {
        var plan = new
        {
            mods = mods.Where(m => WindowsBuild >= m.MinBuild).Select(m => new { id = m.Id, settings = m.Settings, needsDwm = m.NeedsDwm }).ToArray(),
        };
        var planPath = Path.Combine(Path.GetTempPath(), $"catbridge-glass-plan-{Guid.NewGuid():N}.json");
        File.WriteAllText(planPath, JsonSerializer.Serialize(plan));
        return RunElevated("apply", planPath);
    }

    public static Task<(bool ok, string message, string[] applied)> UndoMods() => RunElevated("undo", null);

    public static Task<(bool ok, string message, string[] applied)> RestorePoint() => RunElevated("restorepoint", null);

    static async Task<(bool ok, string message, string[] applied)> RunElevated(string action, string? plan)
    {
        var script = Path.Combine(ThemeDir, "Apply-WindhawkGlass.ps1");
        if (!File.Exists(script)) return (false, "A file is missing from Cat Bridge. Reinstall it.", Array.Empty<string>());
        var outPath = Path.Combine(Path.GetTempPath(), $"catbridge-glass-{Guid.NewGuid():N}.json");
        var args = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" -Action {action} -Out \"{outPath}\"";
        if (plan != null) args += $" -Plan \"{plan}\"";
        try
        {
            var p = Process.Start(new ProcessStartInfo("powershell.exe", args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p == null) return (false, "Couldn't start the helper.", Array.Empty<string>());
            await Task.Run(() => p.WaitForExit(120_000));
            if (!File.Exists(outPath)) return (false, "The helper didn't finish. Try again.", Array.Empty<string>());
            using var doc = JsonDocument.Parse(File.ReadAllText(outPath));
            var r = doc.RootElement;
            bool ok = r.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
            string msg = r.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? "" : "";
            var applied = new List<string>();
            if (r.TryGetProperty("applied", out var a))
            {
                if (a.ValueKind == JsonValueKind.Array) applied.AddRange(a.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0));
                else if (a.ValueKind == JsonValueKind.String) applied.Add(a.GetString() ?? "");
            }
            return (ok, msg, applied.ToArray());
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "Windows asked for permission and it was declined, so nothing changed.", Array.Empty<string>());
        }
        catch (Exception ex)
        {
            return (false, ex.Message, Array.Empty<string>());
        }
        finally
        {
            try { if (plan != null) File.Delete(plan); File.Delete(outPath); } catch { }
        }
    }

    // ───────── Chrome ─────────

    /// Copies the matching Chrome theme somewhere permanent and opens Chrome's extensions page and the folder.
    public static string PrepareChromeTheme(string wallpaperId)
    {
        var dst = Path.Combine(DataDir, "ChromeTheme", $"LiquidGlass-{wallpaperId}");
        CopyDir(ChromeThemeSource(wallpaperId), dst);
        return dst;
    }

    public static void OpenChromeExtensions(string folder)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        var chrome = ChromePath();
        if (chrome != null) Process.Start(new ProcessStartInfo(chrome, "chrome://extensions") { UseShellExecute = false });
    }

    public static string? ChromePath()
    {
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
        {
            var p = Path.Combine(Environment.GetFolderPath(root), "Google", "Chrome", "Application", "chrome.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    // ───────── Win32 ─────────

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, string vParam, uint winIni);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, StringBuilder vParam, uint winIni);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
}
