using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using DynamicIsland.FaceId;
using Microsoft.Win32;

namespace DynamicIsland.FaceHelper;

/// <summary>
///   FaceHelper --verify               face check for the sign-in tile; prints STATUS|… lines then RESULT|passed / RESULT|password|why
///   FaceHelper --install DIR HANDOFF  (elevated) install the sign-in tile from the app folder DIR
///   FaceHelper --refresh DIR [k=v…]   (elevated) update the installed files and settings, keeping the saved password
///   FaceHelper --uninstall            (elevated) remove it completely
///   FaceHelper --trust-phone NAME64 KEY64   (elevated) allow an iPhone's Face ID key to unlock this PC
///   FaceHelper --untrust-phone ID|all       (elevated) stop trusting it
/// Runs separately from the sign-in screen so a crash here can never take sign-in down.
/// </summary>
static class Program
{
    static string LogPath => Path.Combine(SignInSecret.DataDir, "helper.log");

    static int Main(string[] args)
    {
        FaceLog.Sink = ex => Log(ex?.ToString() ?? "");
        try
        {
            return args.FirstOrDefault() switch
            {
                "--verify" => Verify(),
                "--install" when args.Length >= 3 => Install(args[1], args[2], args.Skip(3).ToArray()),
                "--refresh" when args.Length >= 2 => Refresh(args[1], args.Skip(2).ToArray()),
                "--uninstall" => Uninstall(),
                "--trust-phone" when args.Length >= 3 => TrustPhone(args[1], args[2]),
                "--untrust-phone" when args.Length >= 2 => UntrustPhone(args[1]),
                _ => Usage(),
            };
        }
        catch (Exception ex) { Log(ex.ToString()); Console.WriteLine("RESULT|error|" + ex.Message); return 2; }
    }

    static int Usage() { Console.WriteLine("FaceHelper --verify | --install <appDir> <handoffFile> | --uninstall"); return 1; }

    static void Log(string msg)
    {
        try { Directory.CreateDirectory(SignInSecret.DataDir); File.AppendAllText(LogPath, $"[{DateTime.Now:u}] {msg}\n"); } catch { }
    }

    static void Out(string line) { Console.WriteLine(line); Console.Out.Flush(); }

    // ───────── face check ─────────

    /// <summary>
    /// The face check for the sign-in tile. It keeps trying for as long as the tile is showing (no two-try limit);
    /// a failed attempt just starts again. After 45 s without seeing a face it stops the camera to save power and
    /// prints RESULT|idle, and the tile offers "Scan my face again". In the dark it lights your face with the screen.
    /// Config (config.txt): threshold, camera, flip, turn (1 = always ask for a head turn), light (0 = no screen light).
    /// </summary>
    static int Verify()
    {
        var cfg = ReadConfig();
        var data = FaceStore.Load();
        if (data == null || data.Embeddings.Count == 0) { Out("RESULT|password|Face unlock isn't set up"); return 0; }

        var models = Path.Combine(AppContext.BaseDirectory, "models");
        var v = new FaceVerifier
        {
            Threshold = Get(cfg, "threshold", 0.42),
            FlipTurn = Get(cfg, "flip", 0) > 0,
            RequireTurn = Get(cfg, "turn", 0) > 0,
        };
        bool useLight = Get(cfg, "light", 1) > 0;
        var done = new ManualResetEventSlim();
        string result = "RESULT|idle|Face unlock paused to save power";
        string last = "";
        var started = DateTime.Now;
        DateTime pauseUntil = DateTime.MinValue, lastFace = DateTime.Now, darkSince = DateTime.MinValue, brightSince = DateTime.MinValue;
        void Status(string s) { if (s != last) { last = s; Out("STATUS|" + s); } }

        using var light = new ScreenLight();
        Status("Waking up the camera…");
        using var cam = new FaceCamera((int)Get(cfg, "camera", 0), models, data.Embeddings, preview: false);
        cam.Error += msg => { result = "RESULT|password|" + msg; done.Set(); };
        cam.Frame += f =>
        {
            if (done.IsSet) return;
            var now = DateTime.Now;
            if (f.Obs.HasFace) lastFace = now;
            if ((now - lastFace).TotalSeconds > 45 || (now - started).TotalMinutes > 4) { done.Set(); return; } // idle: save power

            // the screen light: on after the room has looked dark for a moment, off once it's bright again for a while
            if (useLight)
            {
                bool dark = f.Light < 45 || v.TooDark;
                if (dark) { brightSince = DateTime.MinValue; if (darkSince == DateTime.MinValue) darkSince = now; }
                else { darkSince = DateTime.MinValue; if (brightSince == DateTime.MinValue) brightSince = now; }
                if (!light.IsOn && darkSince != DateTime.MinValue && (now - darkSince).TotalSeconds > 0.5) light.On();
                // the light itself makes the room look bright, so only turn it off when the face is well lit without it
                if (light.IsOn && brightSince != DateTime.MinValue && (now - brightSince).TotalSeconds > 20 && f.Light > 120) light.Off();
            }

            if (!f.Ready) { Status("Getting ready…"); return; }
            if (now < pauseUntil) return;
            if (v.Step == VerifyStep.AttemptFailed) v.NextAttempt(); // no limit: just go again

            var st = v.Feed(f.Obs);
            if (st is not (VerifyStep.Passed or VerifyStep.AttemptFailed))
            {
                if (!f.Obs.HasFace) { Status(light.IsOn ? "Look at the camera (the screen is lighting your face)" : "Look at the camera"); return; }
                if (v.TooMany) { Status("Just you, please"); return; }
                if (v.TooFar) { Status("Come a little closer"); return; }
                if (v.TooDark && !v.UsingTurn) { Status("It's dark: lighting your face…"); return; }
            }
            switch (st)
            {
                case VerifyStep.FindFace:
                case VerifyStep.Identify: Status(v.UsingTurn && v.TurnFallback ? "Too dark to be sure. Look at the camera…" : "Checking it's you…"); break;
                case VerifyStep.Turn: Status(v.TurnDir > 0 ? "Turn your head a little to your left" : "Turn your head a little to your right"); break;
                case VerifyStep.ReturnCenter: Status("And back to the camera"); break;
                case VerifyStep.Confirm: Status("Almost there…"); break;
                case VerifyStep.Passed: result = "RESULT|passed"; done.Set(); break;
                case VerifyStep.AttemptFailed:
                    Status(v.FailReason + ". Trying again…");
                    pauseUntil = now.AddSeconds(1.2);
                    break;
            }
        };
        // the tile closes our input when it no longer needs us: stop politely so the screen light and brightness are undone
        new Thread(() => { try { while (Console.In.Read() != -1) { } } catch { } if (!done.IsSet) { result = "RESULT|stopped"; done.Set(); } }) { IsBackground = true }.Start();
        var sw = Stopwatch.StartNew();
        cam.Start();
        done.Wait(TimeSpan.FromMinutes(5));
        light.Off();
        Log($"verify: {result} after {sw.Elapsed.TotalSeconds:0.0}s");
        Out(result);
        return 0;
    }

    static Dictionary<string, string> ReadConfig()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var line in File.ReadAllLines(SignInSecret.ConfigPath))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line[..i].Trim()] = line[(i + 1)..].Trim();
            }
        }
        catch { }
        return d;
    }

    static double Get(Dictionary<string, string> d, string k, double def) =>
        d.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : def;

    // ───────── install / uninstall (elevated) ─────────

    static bool IsAdmin() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    static readonly string[] Files =
    {
        "FaceHelper.exe", "FaceHelper.dll", "FaceHelper.deps.json", "FaceHelper.runtimeconfig.json",
        "OpenCvSharp.dll", "OpenCvSharpExtern.dll", "System.Security.Cryptography.ProtectedData.dll",
        "DynamicIsland.FaceSignIn.dll",
        "System.Management.dll", "System.CodeDom.dll",
    };

    static int Install(string appDir, string handoff, string[] extra)
    {
        if (!IsAdmin()) { Console.WriteLine("Needs administrator rights."); return 3; }
        Log("install from " + appDir);
        CopyFiles(appDir);

        // 2. the saved Windows credential, re-encrypted for the sign-in screen
        SignInSecret.WriteMachineSecret(SignInSecret.ReadHandoff(handoff));
        File.WriteAllLines(SignInSecret.ConfigPath, extra.Where(a => a.Contains('=')));
        Register();
        Log("installed");
        Console.WriteLine("OK");
        return 0;
    }

    /// After an app update: new sign-in files and settings, same saved password (so no need to type it again).
    static int Refresh(string appDir, string[] extra)
    {
        if (!IsAdmin()) { Console.WriteLine("Needs administrator rights."); return 3; }
        if (!File.Exists(SignInSecret.SecretPath)) { Console.WriteLine("Cat Face isn't on the sign-in screen yet."); return 5; }
        Log("refresh from " + appDir);
        CopyFiles(appDir);
        if (extra.Any(a => a.Contains('='))) File.WriteAllLines(SignInSecret.ConfigPath, extra.Where(a => a.Contains('=')));
        Register();
        Log("refreshed");
        Console.WriteLine("OK");
        return 0;
    }

    /// Program Files (only admins can change it, which matters because SYSTEM will run these files)
    static void CopyFiles(string appDir)
    {
        var dest = SignInSecret.InstallDir;
        Directory.CreateDirectory(Path.Combine(dest, "models"));
        foreach (var f in Files)
        {
            var src = Path.Combine(appDir, f);
            if (File.Exists(src)) File.Copy(src, Path.Combine(dest, f), overwrite: true);
            else if (f is not ("System.Security.Cryptography.ProtectedData.dll" or "System.Management.dll" or "System.CodeDom.dll")) throw new FileNotFoundException("Missing " + f, src);
        }
        foreach (var m in Directory.GetFiles(Path.Combine(appDir, "models")))
            File.Copy(m, Path.Combine(dest, "models", Path.GetFileName(m)), overwrite: true);
    }

    /// COM registration + tell Windows about the sign-in option
    static void Register()
    {
        var dest = SignInSecret.InstallDir;
        var regasm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe");
        int rc = Run(regasm, $"/codebase \"{Path.Combine(dest, "DynamicIsland.FaceSignIn.dll")}\"");
        if (rc != 0) throw new Exception("RegAsm failed with code " + rc + " (is .NET Framework 4.8 installed?)");
        using (var k = Registry.LocalMachine.CreateSubKey(SignInSecret.ProviderKey)) k.SetValue("", SignInSecret.ProviderName);
    }

    static int Uninstall()
    {
        if (!IsAdmin()) { Console.WriteLine("Needs administrator rights."); return 3; }
        Log("uninstall");
        try { Registry.LocalMachine.DeleteSubKeyTree(SignInSecret.ProviderKey, false); } catch (Exception ex) { Log(ex.ToString()); }
        var dll = Path.Combine(SignInSecret.InstallDir, "DynamicIsland.FaceSignIn.dll");
        if (File.Exists(dll))
            Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe"), $"/u \"{dll}\"");
        foreach (var p in new[] { SignInSecret.SecretPath, SignInSecret.ConfigPath, Shared.PhoneTrust.FilePath }) try { File.Delete(p); } catch { }
        try { Directory.Delete(SignInSecret.InstallDir, true); }
        catch (Exception ex) { Log("files in use, removing at next restart: " + ex.Message); ScheduleDelete(SignInSecret.InstallDir); }
        Console.WriteLine("OK");
        return 0;
    }

    // ───────── iPhone unlock: trusted keys (only admins and SYSTEM can write this file) ─────────

    static int TrustPhone(string name64, string key64)
    {
        if (!IsAdmin()) { Console.WriteLine("Needs administrator rights."); return 3; }
        var key = Convert.FromBase64String(key64);
        if (key.Length != 65 || key[0] != 4) { Console.WriteLine("That isn't a P-256 public key."); return 4; }
        var name = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(name64)).Replace("|", " ").Trim();
        if (name.Length == 0) name = "iPhone";
        if (name.Length > 60) name = name[..60];
        var phones = Shared.PhoneTrust.Load();
        phones.RemoveAll(p => p.Id == Shared.PhoneTrust.KeyId(key));
        phones.Add(new Shared.PhoneTrust.Phone { Name = name, PublicKey = key, Added = DateTime.UtcNow.ToString("u") });
        WritePhones(phones);
        Log("trusted phone " + Shared.PhoneTrust.KeyId(key));
        Console.WriteLine("OK");
        return 0;
    }

    static int UntrustPhone(string id)
    {
        if (!IsAdmin()) { Console.WriteLine("Needs administrator rights."); return 3; }
        var phones = Shared.PhoneTrust.Load();
        phones.RemoveAll(p => id == "all" || p.Id == id);
        WritePhones(phones);
        Log("untrusted phone " + id);
        Console.WriteLine("OK");
        return 0;
    }

    static void WritePhones(List<Shared.PhoneTrust.Phone> phones)
    {
        var path = Shared.PhoneTrust.FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllLines(tmp, phones.Select(Shared.PhoneTrust.Line));
        var sec = new System.Security.AccessControl.FileSecurity();
        sec.SetAccessRuleProtection(true, false);
        sec.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        sec.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        sec.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), System.Security.AccessControl.FileSystemRights.Read, System.Security.AccessControl.AccessControlType.Allow));
        new FileInfo(tmp).SetAccessControl(sec);
        File.Move(tmp, path, overwrite: true);
    }

    static int Run(string exe, string args)
    {
        var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        Log(exe + " " + args + "\n" + p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd());
        p.WaitForExit();
        return p.ExitCode;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool MoveFileEx(string src, string? dst, int flags);

    static void ScheduleDelete(string dir)
    {
        const int MOVEFILE_DELAY_UNTIL_REBOOT = 4;
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) { try { File.Delete(f); } catch { MoveFileEx(f, null, MOVEFILE_DELAY_UNTIL_REBOOT); } }
        foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length)) MoveFileEx(d, null, MOVEFILE_DELAY_UNTIL_REBOOT);
        MoveFileEx(dir, null, MOVEFILE_DELAY_UNTIL_REBOOT);
    }
}
