using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace DynamicIsland;

public partial class App : Application
{
    Mutex? _mutex;
    TrayIcon? _tray;
    IslandWindow? _win;
    PetWindow? _pet;
    AppSettings? _settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, "DynamicIsland.SingleInstance", out bool first);
        var args = e.Args.Select(a => a.ToLowerInvariant()).ToArray();
        if (!first)
        {
            // Already running: pass the request on (the installer uses --quit; the Start menu's Cat Center uses --center)
            Signal(args.Contains("--quit") ? "Quit" : args.Contains("--center") ? "Center" : "Show");
            Shutdown();
            return;
        }
        if (args.Contains("--quit")) { Shutdown(); return; }

        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => { Taskbar.TaskbarHider.Restore(); Log(ex.ExceptionObject as Exception); };

        FaceId.FaceLog.Sink = Log;
        FaceId.FaceLog.PrepareCamera(); // before any OpenCV call
        SmoothScroll.Install();
        base.OnStartup(e);
        var settings = _settings = AppSettings.Load();
        Glass.Wanted = settings.GlassUi;
        var win = _win = new IslandWindow(settings);
        win.Show();

        // the desktop cat reacts to what the island sees
        win.TimerFinished += () => { _pet?.React("happy"); _pet?.Say("Time's up! Nice focus session.", 6); };
        win.NotificationShown += _ => _pet?.React("alert");
        win.PowerEvent += (ev, pct) =>
        {
            if (ev is "low20" or "low10") { _pet?.React("tired"); _pet?.Say($"Battery's at {pct}%. Plug me in?", 7); }
            else if (ev == "plug") _pet?.React("happy");
        };
        win.BridgeEvent += (kind, path) =>
        {
            if (kind == "file") { _pet?.React("happy"); _pet?.Say("Caught it! " + System.IO.Path.GetFileName(path), 4); }
            else if (kind == "ping") { _pet?.React("alert"); _pet?.Say("Meow! I'm right here!", 6); }
        };
        if (settings.PetEnabled) CreatePet();
        Stage.Ledges.UseWindows = settings.CharactersOnWindows;
        Stage.Cast.SparEnabled = settings.HeroSpar;
        foreach (var id in settings.Heroes.ToList()) ShowHero(id);

        // --snapshot <folder>: screenshots of the main screens for automated visual checks (CI), then quit
        int snap = Array.FindIndex(e.Args, a => a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase));
        if (snap >= 0 && snap + 1 < e.Args.Length) _ = Snapshot(e.Args[snap + 1]);

        // warm up face recognition in the background so the camera check starts fast
        if (FaceId.FaceStore.Exists)
        {
            var warm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            warm.Tick += (_, _) => { warm.Stop(); FaceId.FaceCamera.Warm(System.IO.Path.Combine(AppContext.BaseDirectory, "models")); };
            warm.Start();
        }

        _tray = new TrayIcon(win, settings);

        ListenForSignals(win);
        Autostart.Repair();
        Updater.Start(win, settings);
        CheckSignInTile(win);
        GlassIntro(win, settings);
        if (args.Contains("--center") || args.Contains("--updated")) Center.CenterWindow.Open(win, args.Contains("--updated") ? "general" : "home");
        if (args.Contains("--updated")) win.ShowNotice($"Updated to Cat Bridge {Updater.CurrentVersion.ToString(3)}", "Have a look at what's new in Cat Center");
    }

    /// After an update, the Cat Face sign-in tile in Program Files is still the old one: offer to refresh it (one admin prompt).
    /// Once, after the update that brings it: point to the new Liquid Glass setup.
    static void GlassIntro(IslandWindow win, AppSettings s)
    {
        if (s.GlassIntroShown || !GlassTheme.IsWindows11) return;
        s.GlassIntroShown = true;
        s.Save();
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            win.ShowNoticeAction("New: Liquid Glass for your whole PC", "Glass taskbar, Start, Explorer, rounder corners and a new wallpaper. Click to set it up.",
                () => Center.CenterWindow.Open(win, "glass"));
        };
        t.Start();
    }

    static void CheckSignInTile(IslandWindow win)
    {
        try
        {
            if (!FaceId.FaceSignInWindow.NeedsRefresh()) return;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                win.ShowNoticeAction("Update Cat Face on the sign-in screen", "New: unlock just by looking (no head turn), and in the dark. Click to update (one admin prompt).",
                    async () =>
                    {
                        var (ok, msg) = await FaceId.FaceSignInWindow.Refresh(win.Settings);
                        win.ShowNotice(ok ? "Cat Face is up to date on the sign-in screen" : "Couldn't update Cat Face", ok ? null : msg);
                    });
            };
            t.Start();
        }
        catch (Exception ex) { Log(ex); }
    }

    // ───────── talking to the running copy ─────────

    static void Signal(string what)
    {
        try { using var ev = EventWaitHandle.OpenExisting("DynamicIsland." + what); ev.Set(); } catch { }
    }

    void ListenForSignals(IslandWindow win)
    {
        foreach (var what in new[] { "Quit", "Center", "Show" })
        {
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset, "DynamicIsland." + what);
            var name = what;
            var t = new Thread(() =>
            {
                while (ev.WaitOne())
                    Dispatcher.InvokeAsync(() =>
                    {
                        switch (name)
                        {
                            case "Quit": Shutdown(); break;
                            case "Center": Center.CenterWindow.Open(win); break;
                            default: win.ShowIslandPage("home"); break;
                        }
                    });
            }) { IsBackground = true, Name = "Signal " + what };
            t.Start();
        }
    }

    public bool PetVisible => _pet != null;

    void CreatePet()
    {
        if (_win == null || _settings == null) return;
        var pet = _pet = new PetWindow(_settings);
        pet.Command += cmd =>
        {
            switch (cmd)
            {
                case "focus25": _win.StartFocus(25); break;
                case "playpause": _win.TogglePlayback(); break;
                case "island": _win.OpenIsland(); break;
                case "ringphone": _win.RingPhone(); _pet?.Say("Meowing at your iPhone…"); break;
            }
        };
        pet.FilesDropped += files => _win.AddToShelf(files);
        pet.Show();
    }

    public void TogglePet()
    {
        if (_settings == null) return;
        if (_pet == null) { _settings.PetEnabled = true; CreatePet(); }
        else { _pet.Close(); _pet = null; _settings.PetEnabled = false; }
        _settings.Save();
    }

    readonly Dictionary<string, Heroes.HeroWindow> _heroes = new();

    async System.Threading.Tasks.Task Snapshot(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            await System.Threading.Tasks.Task.Delay(4000);
            foreach (var h in Heroes.HeroLook.All) ShowHero(h.Id); // shown, not saved
            if (_pet == null) CreatePet();
            await System.Threading.Tasks.Task.Delay(5000);
            Shot(dir, "desktop-characters");
            _win?.ShowIslandPage("home");
            await System.Threading.Tasks.Task.Delay(1500);
            Shot(dir, "island-open");
            foreach (var page in new[] { "home", "glass", "cat", "island", "face" })
            {
                Center.CenterWindow.Open(_win!, page);
                await System.Threading.Tasks.Task.Delay(2200);
                Shot(dir, "center-" + page);
            }
            Center.CenterWindow.Current?.Close();
            var first = Stage.Cast.Heroes.FirstOrDefault();
            if (first != null && Stage.Cast.StartMatch(first))
            {
                for (int i = 0; i < 6; i++) { await System.Threading.Tasks.Task.Delay(1200); Shot(dir, "spar-" + i); }
            }
            File.WriteAllText(Path.Combine(dir, "done.txt"), "ok " + DateTime.Now.ToString("O") + " glass=" + Glass.On + " build=" + Environment.OSVersion.Version);
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); }
        finally { Shutdown(); }
    }

    static void Shot(string dir, string name)
    {
        var b = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            // CAPTUREBLT so see-through windows (the characters, the island) are in the picture too
            var dst = g.GetHdc();
            var src = GetDC(IntPtr.Zero);
            try { BitBlt(dst, 0, 0, b.Width, b.Height, src, b.X, b.Y, 0x00CC0020 | 0x40000000); }
            finally { ReleaseDC(IntPtr.Zero, src); g.ReleaseHdc(dst); }
        }
        bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

    public bool HeroVisible(string id) => _heroes.ContainsKey(id);

    void ShowHero(string id)
    {
        if (_settings == null || _heroes.ContainsKey(id)) return;
        var look = Heroes.HeroLook.For(id);
        if (look.Id != id) return;
        var w = new Heroes.HeroWindow(_settings, look);
        w.SendHome += hid => SetHero(hid, false);
        w.Closed += (_, _) => _heroes.Remove(id);
        _heroes[id] = w;
        w.Show();
    }

    /// Put a hero on the desktop or send it home.
    public void SetHero(string id, bool on)
    {
        if (_settings == null) return;
        if (on) { ShowHero(id); if (!_settings.Heroes.Contains(id)) _settings.Heroes.Add(id); }
        else { if (_heroes.TryGetValue(id, out var w)) w.Close(); _settings.Heroes.Remove(id); }
        _settings.Save();
    }

    public void SetCharactersOnWindows(bool on)
    {
        if (_settings == null) return;
        _settings.CharactersOnWindows = on;
        Stage.Ledges.UseWindows = on;
        _settings.Save();
    }

    public void SetHeroSpar(bool on)
    {
        if (_settings == null) return;
        _settings.HeroSpar = on;
        Stage.Cast.SparEnabled = on;
        _settings.Save();
    }

    public void SetPetColor(string color)
    {
        if (_settings == null) return;
        _settings.PetColor = color;
        _settings.Save();
        _pet?.ApplyPalette(color);
        CatFace.CurrentPalette = CatArt.Palette(color);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Taskbar.TaskbarHider.Restore();
        _tray?.Dispose();
        _mutex?.ReleaseMutex();
        base.OnExit(e);
    }

    public static void Note(string line)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            File.AppendAllText(Path.Combine(AppSettings.Dir, "log.txt"), $"[{DateTime.Now:u}] {line}\n");
        }
        catch { }
    }

    public static void Log(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            File.AppendAllText(Path.Combine(AppSettings.Dir, "log.txt"), $"[{DateTime.Now:u}] {ex}\n");
        }
        catch { }
    }
}
