using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace DynamicIsland.Phone;

/// <summary>
/// Makes this PC a Bluetooth LE keyboard and mouse (HID over GATT) that the iPhone pairs with like any keyboard.
/// With AssistiveTouch on, iOS shows a pointer the PC can move, and the absolute pointer report lands it on an exact
/// spot, so clicks on the iPhone window become taps. Report layout and iOS behaviour follow lxe/phoneuse (MIT),
/// which measured them on real iPhones; the GATT setup follows abhishek-raj/windows-ble-hid (MIT).
///
/// Reports: 1 keyboard (mods, reserved, 6 keys) · 2 relative mouse (buttons, dx, dy, wheel) ·
/// 3 absolute pointer (buttons, x, y as 0–32767) · 4 consumer keys (one bit each, see <see cref="ConsumerKey"/>).
/// </summary>
public sealed class PhoneHid : IAsyncDisposable
{
    public enum Status { Off, Starting, Waiting, Connected, Unsupported, Failed }

    public enum ConsumerKey { KeyboardToggle = 0, Siri = 1, Home = 2, Spotlight = 3, VolumeUp = 4, VolumeDown = 5, PlayPause = 6, Mute = 7 }

    static Guid U(ushort id) => BluetoothUuidHelper.FromShortId(id);
    static readonly Guid HidService = U(0x1812), HidInformation = U(0x2A4A), ReportMapUuid = U(0x2A4B), ControlPoint = U(0x2A4C),
                         Report = U(0x2A4D), ProtocolMode = U(0x2A4E), ReportReference = U(0x2908),
                         BatteryService = U(0x180F), BatteryLevel = U(0x2A19);

    static readonly byte[] ReportMap = Convert.FromHexString(
        // 1: keyboard, boot layout
        "05010906a1018501050719e029e71500250175019508810295017508810395067508150025650507190029658100c0" +
        // 2: relative mouse, 3 buttons, x, y, wheel
        "05010902a10185020901a1000509190129031500250195037501810295017505810305010930093109381581257f750895038106c0c0" +
        // 3: absolute pointer, 3 buttons, x and y 0..32767
        "05010902a10185030901a1000509190129031500250195037501810295017505810305010930093115002" + "6ff7f751095028102c0c0" +
        // 4: consumer keys, one bit each: Eject (toggles the on-screen keyboard), Voice Command (Siri), Menu (Home),
        //    AC Search (Spotlight), Volume +, Volume −, Play/Pause, Mute
        "050c0901a10185041500250175019501" +
        "09b88102" + "09cf8102" + "09408102" + "0a21028102" + "09e98102" + "09ea8102" + "09cd8102" + "09e28102" +
        "c0");

    static readonly Dictionary<byte, int> ReportSizes = new() { [1] = 8, [2] = 4, [3] = 5, [4] = 1 };

    readonly Dictionary<byte, GattLocalCharacteristic> _reports = new();
    readonly Dictionary<byte, byte[]> _last = new();
    readonly SemaphoreSlim _send = new(1, 1);
    GattServiceProvider? _provider, _battery;
    byte _protocol = 1;
    byte[]? _lastAbsolute;
    bool _movedSinceAbsolute;
    DateTime _lastSent = DateTime.MinValue;

    public Status State { get; private set; } = Status.Off;
    public string? Problem { get; private set; }
    public string? PhoneName { get; private set; }
    public event Action? Changed;
    public Action<string>? Log;

    /// Whether this PC's Bluetooth can pretend to be a keyboard (the LE peripheral role). Null when there's no Bluetooth.
    public static async Task<(bool Ok, string Detail)> CheckAsync()
    {
        try
        {
            var a = await BluetoothAdapter.GetDefaultAsync();
            if (a == null) return (false, "This PC has no Bluetooth, or it's turned off.");
            if (!a.IsLowEnergySupported) return (false, "This PC's Bluetooth doesn't support Bluetooth Low Energy.");
            if (!a.IsPeripheralRoleSupported) return (false, "This PC's Bluetooth can't act as a keyboard (no LE peripheral role). A USB Bluetooth 5 adapter usually can.");
            return (true, "This PC's Bluetooth can act as a keyboard and mouse.");
        }
        catch (Exception ex) { return (false, "Couldn't check Bluetooth: " + ex.Message); }
    }

    public async Task StartAsync()
    {
        if (State is Status.Starting or Status.Waiting or Status.Connected) return;
        Set(Status.Starting);
        try
        {
            var (ok, why) = await CheckAsync();
            if (!ok) { Problem = why; Set(Status.Unsupported); return; }

            var r = await GattServiceProvider.CreateAsync(HidService);
            if (r.Error != BluetoothError.Success) throw new InvalidOperationException($"Windows wouldn't publish the keyboard service ({r.Error}).");
            _provider = r.ServiceProvider;
            var svc = _provider.Service;

            // HID 1.11, no country, normally connectable
            await Readable(svc, HidInformation, new byte[] { 0x11, 0x01, 0x00, 0x02 });
            await Readable(svc, ReportMapUuid, ReportMap);
            await ControlPointChar(svc);
            await ProtocolModeChar(svc);
            foreach (var (id, size) in ReportSizes) await InputReport(svc, id, size);
            await Battery();

            _provider.AdvertisementStatusChanged += (_, e) =>
            {
                Log?.Invoke($"phone hid: advertising {e.Status} ({e.Error})");
                if (e.Status == GattServiceProviderAdvertisementStatus.Aborted && State == Status.Waiting)
                { Problem = "Bluetooth stopped advertising. Turn Bluetooth off and on, then start again."; Set(Status.Failed); }
            };
            // Both flags: a connectable but undiscoverable service is never published, and discoverable puts the HID UUID
            // in the advertisement, which is what makes the iPhone list this PC as a keyboard.
            _provider.StartAdvertising(new GattServiceProviderAdvertisingParameters { IsConnectable = true, IsDiscoverable = true });
            Problem = null;
            Set(Status.Waiting);
            UpdateConnected();
        }
        catch (Exception ex)
        {
            Log?.Invoke("phone hid: " + ex);
            Problem = ex.Message;
            await TearDown();
            Set(Status.Failed);
        }
    }

    public async Task StopAsync()
    {
        await TearDown();
        PhoneName = null;
        Set(Status.Off);
    }

    async Task TearDown()
    {
        try { _provider?.StopAdvertising(); } catch { }
        try { _battery?.StopAdvertising(); } catch { }
        _provider = _battery = null;
        _reports.Clear();
        _last.Clear();
        _lastAbsolute = null;
        _speedRequest?.Dispose(); _speedRequest = null;
        _phone?.Dispose(); _phone = null;
        _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.CompletedTask;
    }

    void Set(Status s) { State = s; try { Changed?.Invoke(); } catch { } }

    // ───────── GATT building blocks ─────────

    // HOGP requires encryption; reading these makes the iPhone pair (bond) first
    const GattProtectionLevel Protect = GattProtectionLevel.EncryptionRequired;

    static async Task<GattLocalCharacteristic> Create(GattLocalService svc, Guid uuid, GattLocalCharacteristicParameters p)
    {
        var r = await svc.CreateCharacteristicAsync(uuid, p);
        if (r.Error != BluetoothError.Success) throw new InvalidOperationException($"Couldn't create part of the keyboard service ({r.Error}).");
        return r.Characteristic;
    }

    static async Task Readable(GattLocalService svc, Guid uuid, byte[] value)
    {
        var c = await Create(svc, uuid, new GattLocalCharacteristicParameters { CharacteristicProperties = GattCharacteristicProperties.Read, ReadProtectionLevel = Protect });
        c.ReadRequested += async (_, a) =>
        {
            using var d = a.GetDeferral();
            var req = await a.GetRequestAsync();
            req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray(value));
        };
    }

    static async Task ControlPointChar(GattLocalService svc)
    {
        var c = await Create(svc, ControlPoint, new GattLocalCharacteristicParameters { CharacteristicProperties = GattCharacteristicProperties.WriteWithoutResponse, WriteProtectionLevel = Protect });
        c.WriteRequested += async (_, a) => { using var d = a.GetDeferral(); await a.GetRequestAsync(); }; // suspend / exit suspend: nothing to do
    }

    async Task ProtocolModeChar(GattLocalService svc)
    {
        var c = await Create(svc, ProtocolMode, new GattLocalCharacteristicParameters
        {
            CharacteristicProperties = GattCharacteristicProperties.Read | GattCharacteristicProperties.WriteWithoutResponse,
            ReadProtectionLevel = Protect, WriteProtectionLevel = Protect
        });
        c.ReadRequested += async (_, a) => { using var d = a.GetDeferral(); var req = await a.GetRequestAsync(); req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray(new[] { _protocol })); };
        c.WriteRequested += async (_, a) =>
        {
            using var d = a.GetDeferral();
            var req = await a.GetRequestAsync();
            if (req != null && req.Value.Length > 0) { CryptographicBuffer.CopyToByteArray(req.Value, out var v); _protocol = v[0]; }
        };
    }

    async Task InputReport(GattLocalService svc, byte id, int size)
    {
        var c = await Create(svc, Report, new GattLocalCharacteristicParameters
        {
            CharacteristicProperties = GattCharacteristicProperties.Read | GattCharacteristicProperties.Notify,
            ReadProtectionLevel = Protect
        });
        _last[id] = new byte[size];
        c.ReadRequested += async (_, a) => { using var d = a.GetDeferral(); var req = await a.GetRequestAsync(); req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray(_last[id])); };
        c.SubscribedClientsChanged += (_, _) => UpdateConnected();
        var dr = await c.CreateDescriptorAsync(ReportReference, new GattLocalDescriptorParameters
        {
            ReadProtectionLevel = Protect,
            StaticValue = CryptographicBuffer.CreateFromByteArray(new byte[] { id, 1 }) // report id, input
        });
        if (dr.Error != BluetoothError.Success) throw new InvalidOperationException($"Couldn't describe report {id} ({dr.Error}).");
        _reports[id] = c;
    }

    async Task Battery()
    {
        var r = await GattServiceProvider.CreateAsync(BatteryService);
        if (r.Error != BluetoothError.Success) return; // optional
        _battery = r.ServiceProvider;
        var c = await Create(_battery.Service, BatteryLevel, new GattLocalCharacteristicParameters
        { CharacteristicProperties = GattCharacteristicProperties.Read, ReadProtectionLevel = GattProtectionLevel.Plain });
        c.ReadRequested += async (_, a) => { using var d = a.GetDeferral(); var req = await a.GetRequestAsync(); req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray(new byte[] { 100 })); };
    }

    BluetoothLEDevice? _phone;           // kept open so the connection-speed request stays in force
    IDisposable? _speedRequest;
    double _intervalMs = 15;             // the link's connection interval: one report per interval
    TaskCompletionSource<bool> _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// Milliseconds between connection events on the iPhone's link (what paces our reports).
    public double IntervalMs => _intervalMs;

    async void UpdateConnected()
    {
        try
        {
            if (!_reports.TryGetValue(3, out var c)) return;
            var client = c.SubscribedClients.FirstOrDefault(x => x.Session.SessionStatus == GattSessionStatus.Active) ?? c.SubscribedClients.FirstOrDefault();
            if (client == null)
            {
                PhoneName = null;
                if (_linked.Task.IsCompleted) _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);
                if (State == Status.Connected) Set(Status.Waiting);
                return;
            }
            var id = client.Session.DeviceId.Id;
            if (_phone?.DeviceId != id)
            {
                _speedRequest?.Dispose(); _speedRequest = null;
                _phone?.Dispose();
                _phone = await BluetoothLEDevice.FromIdAsync(id);
                if (_phone != null)
                {
                    PhoneName = string.IsNullOrWhiteSpace(_phone.Name) ? "iPhone" : _phone.Name;
                    AskForFastLink();
                    _phone.ConnectionStatusChanged += (_, _) => { if (_phone?.ConnectionStatus == BluetoothConnectionStatus.Connected) AskForFastLink(); UpdateConnected(); };
                    if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                        _phone.ConnectionParametersChanged += (_, _) => ReadInterval();
                }
            }
            PhoneName ??= "iPhone";
            _linked.TrySetResult(true);
            if (State is Status.Waiting or Status.Connected) Set(Status.Connected);
        }
        catch (Exception ex) { Log?.Invoke("phone hid: " + ex.Message); }
    }

    /// iOS otherwise often keeps a 30 ms connection interval, which halves how often the pointer can move and makes
    /// presses and moves land in the same connection event. Windows 11 can ask for the fastest one.
    void AskForFastLink()
    {
        if (_phone == null || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        try
        {
            _speedRequest?.Dispose();
            _speedRequest = _phone.RequestPreferredConnectionParameters(BluetoothLEPreferredConnectionParameters.ThroughputOptimized);
        }
        catch (Exception ex) { Log?.Invoke("phone hid: can't ask for a faster link: " + ex.Message); }
        ReadInterval();
    }

    void ReadInterval()
    {
        if (_phone == null || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        try
        {
            var ms = _phone.GetConnectionParameters().ConnectionInterval * 1.25;
            if (ms > 0) { _intervalMs = ms; Log?.Invoke($"phone hid: connection interval {ms:0.#} ms"); }
        }
        catch { }
    }

    public bool Ready => State == Status.Connected && _reports.Count == 4;

    // ───────── sending reports ─────────

    /// <summary>
    /// One report, one connection interval after the last. Two reports in the same connection event reach iOS
    /// a fraction of a millisecond apart, and iOS drops pointer motion that comes faster than ~8 ms apart, so pacing by
    /// the link's interval (not a fixed 8 ms) is what makes moves, presses and drags land. If the link is briefly down
    /// (iOS drops and restores it now and then), the report waits up to 3 s for it to come back.
    /// </summary>
    async Task<bool> Send(byte id, byte[] payload)
    {
        if (!_reports.TryGetValue(id, out var c)) return false;
        await _send.WaitAsync();
        try
        {
            if (!_linked.Task.IsCompleted && await Task.WhenAny(_linked.Task, Task.Delay(3000)) != _linked.Task) return false;
            var wait = TimeSpan.FromMilliseconds(Math.Max(8, _intervalMs)) - (DateTime.UtcNow - _lastSent);
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            _last[id] = payload;
            var buf = CryptographicBuffer.CreateFromByteArray(payload);
            var client = c.SubscribedClients.FirstOrDefault(x => x.Session.SessionStatus == GattSessionStatus.Active);
            if (client != null)
            {
                var r = await c.NotifyValueAsync(buf, client);
                if (r.Status != GattCommunicationStatus.Success)
                {
                    // the link dropped as it went out: give it a moment and send once more (reports carry whole state)
                    await Task.Delay(250);
                    UpdateConnected();
                    client = c.SubscribedClients.FirstOrDefault(x => x.Session.SessionStatus == GattSessionStatus.Active);
                    if (client != null) await c.NotifyValueAsync(buf, client);
                }
            }
            else await c.NotifyValueAsync(buf);
            _lastSent = DateTime.UtcNow;
            return true;
        }
        catch (Exception ex) { Log?.Invoke("phone hid send: " + ex.Message); return false; }
        finally { _send.Release(); }
    }

    /// Relative mouse: buttons, dx, dy, wheel (each −127..127).
    public Task<bool> Relative(int dx, int dy, int buttons = 0, int wheel = 0)
    {
        if (dx != 0 || dy != 0) _movedSinceAbsolute = true;
        return Send(2, new[] { (byte)(buttons & 7), (byte)(sbyte)Math.Clamp(dx, -127, 127), (byte)(sbyte)Math.Clamp(dy, -127, 127), (byte)(sbyte)Math.Clamp(wheel, -127, 127) });
    }

    /// Absolute pointer at a spot on the phone screen (0–1 across, 0–1 down) with the given buttons held.
    public async Task<bool> Absolute(double fx, double fy, int buttons = 0)
    {
        int x = (int)Math.Round(Math.Clamp(fx, 0, 1) * 32767), y = (int)Math.Round(Math.Clamp(fy, 0, 1) * 32767);
        var payload = new[] { (byte)(buttons & 7), (byte)(x & 0xFF), (byte)(x >> 8), (byte)(y & 0xFF), (byte)(y >> 8) };
        // iOS only moves the pointer on an absolute report whose position differs from the last absolute one. After
        // relative motion, the same spot again would leave the pointer where the motion took it, so nudge first.
        if (_movedSinceAbsolute && _lastAbsolute != null && payload.AsSpan(1).SequenceEqual(_lastAbsolute.AsSpan(1)))
        {
            int nx = x >= 8 ? x - 8 : x + 8;
            await Send(3, new[] { _lastAbsolute[0], (byte)(nx & 0xFF), (byte)(nx >> 8), payload[3], payload[4] });
        }
        _lastAbsolute = payload;
        _movedSinceAbsolute = false;
        return await Send(3, payload);
    }

    /// Press and release one key (HID usage), with modifier bits (1 ctrl, 2 shift, 4 alt/option, 8 cmd).
    public async Task KeyTap(byte usage, byte mods = 0)
    {
        await Send(1, new byte[] { mods, 0, usage, 0, 0, 0, 0, 0 });
        await Send(1, new byte[8]);
    }

    /// The keyboard's full state: modifiers and up to six keys held (from the real keyboard, so shortcuts and repeat work).
    public Task<bool> KeyState(byte mods, IReadOnlyList<byte> keys)
    {
        var r = new byte[8];
        r[0] = mods;
        for (int i = 0; i < Math.Min(6, keys.Count); i++) r[2 + i] = keys[i];
        return Send(1, r);
    }

    public async Task Consumer(ConsumerKey key)
    {
        await Send(4, new[] { (byte)(1 << (int)key) });
        await Task.Delay(40);
        await Send(4, new byte[1]);
    }

    /// Type text (US layout), one key at a time.
    public async Task Type(string text)
    {
        foreach (var ch in text)
            if (HidKeys.ForChar(ch) is { } k) await KeyTap(k.Usage, k.Mods);
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
