using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Probe;

// hushprobe: spike tool for docs/spikes. Commands:
//   devices                      list capture devices, default and mute state
//   watch [seconds]              watch the privacy registry (mic + webcam) and print who is live
//   capture <seconds> [all|id]   open the default mic in shared mode; print RMS, silent flag, meter peak
//   mute on|off                  set mute on the default capture device; time it
//   meter <seconds>              print the endpoint meter peak and mute state without opening a stream
//   notify <seconds>             print device and volume notifications
var cmd = args.Length > 0 ? args[0] : "devices";
var sw = Stopwatch.StartNew();
string T() => $"{DateTime.Now:HH:mm:ss.fff}";

switch (cmd)
{
    case "devices": Devices(); break;
    case "watch": Watch(args.Length > 1 ? int.Parse(args[1]) : 30); break;
    case "capture": Capture(int.Parse(args[1])); break;
    case "mute": Mute(args[1] == "on"); break;
    case "meter": Meter(int.Parse(args[1])); break;
    case "notify": Notify(int.Parse(args[1])); break;
    case "sessions": Sessions(); break;
    case "setdefault": MuteTests.SetDefault(args[1]); Console.WriteLine($"{T()} default set to {args[1]}"); break;
    case "defaults": { var en = CA.Enumerator(); foreach (var r in new[] { ERole.Console, ERole.Multimedia, ERole.Communications }) { var dd = CA.DefaultCapture(en, r); Console.WriteLine($"{r,-15} {(dd is null ? "(none)" : CA.Id(dd) + "  " + CA.Name(dd))}"); } break; }
    case "visible": ((IPolicyConfig)new PolicyConfigClient()).SetEndpointVisibility(args[1], short.Parse(args[2])); Console.WriteLine($"{T()} visibility {args[2]} for {args[1]}"); break;
    case "guard": MuteTests.Guard(int.Parse(args[1]), T); break;
    case "follow": MuteTests.Follow(int.Parse(args[1]), T); break;
    case "ident": foreach (var f in args.Skip(1)) Ident.Print(f); break;
    case "live": { var m = new MicSessionWatcher(T); m.Start(); var c = new CameraWatcher(T); c.Start(); Console.WriteLine($"{T()} live watch started"); Thread.Sleep(int.Parse(args[1]) * 1000); c.Stop(); break; }
    case "camera": { var c = new CameraWatcher(T); c.Start(); Console.WriteLine($"{T()} camera monitor started"); Thread.Sleep(int.Parse(args[1]) * 1000); c.Stop(); break; }
    default: Console.WriteLine("unknown command"); break;
}

void Devices()
{
    var e = CA.Enumerator();
    var def = CA.DefaultCapture(e);
    var defId = def is null ? null : CA.Id(def);
    foreach (var d in CA.ActiveCaptures(e))
    {
        var v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
        v.GetMute(out var m);
        v.QueryHardwareSupport(out var hw);
        var id = CA.Id(d);
        Console.WriteLine($"{(id == defId ? "*" : " ")} muted={m,-5} hwSupport=0x{hw:x} {CA.Name(d)}  {id}");
    }
    if (def is null) Console.WriteLine("no default capture device");
}

void Sessions()
{
    var e = CA.Enumerator();
    foreach (var d in CA.ActiveCaptures(e))
    {
        Console.WriteLine($"[{CA.Name(d)}]");
        var mgr = CA.Activate<IAudioSessionManager2>(d, CA2.IID_IAudioSessionManager2);
        Marshal.ThrowExceptionForHR(mgr.GetSessionEnumerator(out var en));
        en.GetCount(out var n);
        for (var i = 0; i < n; i++)
        {
            en.GetSession(i, out var s);
            s.GetState(out var st);
            s.GetProcessId(out var pid);
            s.GetSessionIdentifier(out var sid);
            string name;
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = "?"; }
            var meter = (IAudioMeterInformation)s;
            meter.GetPeakValue(out var peak);
            Console.WriteLine($"  {st,-8} pid={pid,-6} {name,-20} peak={peak:F4} system={(s.IsSystemSoundsSession() == 0)}");
        }
    }
}

void Watch(int seconds)
{
    var tracker = new ConsentWatcher();
    tracker.Changed += (cap, live) =>
        Console.WriteLine($"{T()} {cap,-10} live: {(live.Count == 0 ? "(none)" : string.Join(", ", live))}");
    tracker.Start();
    Console.WriteLine($"{T()} watching for {seconds}s");
    Thread.Sleep(seconds * 1000);
}

void Mute(bool on)
{
    var e = CA.Enumerator();
    var d = CA.DefaultCapture(e) ?? throw new InvalidOperationException("no mic");
    var v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
    var ctx = Guid.NewGuid();
    var t0 = Stopwatch.GetTimestamp();
    Marshal.ThrowExceptionForHR(v.SetMute(on, ref ctx));
    var ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    v.GetMute(out var now);
    Console.WriteLine($"{T()} SetMute({on}) took {ms:F2} ms, now muted={now} on {CA.Name(d)}");
}

void Meter(int seconds)
{
    var e = CA.Enumerator();
    var d = CA.DefaultCapture(e) ?? throw new InvalidOperationException("no mic");
    var m = CA.Activate<IAudioMeterInformation>(d, CA.IID_IAudioMeterInformation);
    var v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
    var end = DateTime.Now.AddSeconds(seconds);
    while (DateTime.Now < end)
    {
        m.GetPeakValue(out var peak);
        v.GetMute(out var muted);
        Console.WriteLine($"{T()} peak={peak:F4} muted={muted}");
        Thread.Sleep(250);
    }
}

unsafe void Capture(int seconds)
{
    var e = CA.Enumerator();
    var d = CA.DefaultCapture(e) ?? throw new InvalidOperationException("no mic");
    Console.WriteLine($"{T()} opening {CA.Name(d)}");
    var client = CA.Activate<IAudioClient>(d, CA.IID_IAudioClient);
    var meter = CA.Activate<IAudioMeterInformation>(d, CA.IID_IAudioMeterInformation);
    var vol = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
    Marshal.ThrowExceptionForHR(client.GetMixFormat(out var fmt));
    var channels = Marshal.ReadInt16(fmt, 2);
    var bits = Marshal.ReadInt16(fmt, 14);
    Marshal.ThrowExceptionForHR(client.Initialize(0, 0, 10_000_000, 0, fmt, IntPtr.Zero));
    var iid = CA.IID_IAudioCaptureClient;
    Marshal.ThrowExceptionForHR(client.GetService(ref iid, out var svc));
    var cap = (IAudioCaptureClient)svc;
    var t0 = DateTime.Now;
    Marshal.ThrowExceptionForHR(client.Start());
    Console.WriteLine($"{T()} capture started ({channels} ch, {bits}-bit)");
    var end = DateTime.Now.AddSeconds(seconds);
    double sumSq = 0; long n = 0; bool sawSilentFlag = false; long nonZero = 0; float maxAbs = 0;
    var nextPrint = DateTime.Now.AddMilliseconds(500);
    while (DateTime.Now < end)
    {
        Thread.Sleep(20);
        while (cap.GetNextPacketSize(out var packet) == 0 && packet > 0)
        {
            cap.GetBuffer(out var data, out var frames, out var flags, out _, out _);
            if ((flags & 0x2) != 0) sawSilentFlag = true;
            if (bits == 32 && (flags & 0x2) == 0)
            {
                var f = (float*)data;
                for (var i = 0; i < frames * channels; i++) { sumSq += f[i] * f[i]; n++; if (f[i] != 0f) nonZero++; maxAbs = Math.Max(maxAbs, Math.Abs(f[i])); }
            }
            else n += frames * channels;
            cap.ReleaseBuffer(frames);
        }
        if (DateTime.Now >= nextPrint)
        {
            var rms = n > 0 ? Math.Sqrt(sumSq / n) : 0;
            meter.GetPeakValue(out var peak);
            vol.GetMute(out var muted);
            Console.WriteLine($"{T()} muted={muted,-5} samples={n,-6} nonZero={nonZero,-6} maxAbs={maxAbs:E2} silentFlag={sawSilentFlag,-5} meterPeak={peak:F4}");
            sumSq = 0; n = 0; sawSilentFlag = false; nonZero = 0; maxAbs = 0;
            nextPrint = DateTime.Now.AddMilliseconds(500);
        }
    }
    client.Stop();
    Marshal.FreeCoTaskMem(fmt);
    Console.WriteLine($"{T()} capture stopped after {(DateTime.Now - t0).TotalSeconds:F1}s");
}

void Notify(int seconds)
{
    var e = CA.Enumerator();
    var client = new NotifyClient(T);
    Marshal.ThrowExceptionForHR(e.RegisterEndpointNotificationCallback(client));
    var d = CA.DefaultCapture(e);
    IAudioEndpointVolume? v = null;
    VolumeCallback? cb = null;
    if (d is not null)
    {
        v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
        cb = new VolumeCallback(T, CA.Name(d));
        Marshal.ThrowExceptionForHR(v.RegisterControlChangeNotify(cb));
    }
    Console.WriteLine($"{T()} listening {seconds}s");
    Thread.Sleep(seconds * 1000);
    if (v is not null && cb is not null) v.UnregisterControlChangeNotify(cb);
    e.UnregisterEndpointNotificationCallback(client);
}

internal sealed class NotifyClient(Func<string> t) : IMMNotificationClient
{
    public void OnDeviceStateChanged(string id, uint state) => Console.WriteLine($"{t()} state {state} {id}");
    public void OnDeviceAdded(string id) => Console.WriteLine($"{t()} added {id}");
    public void OnDeviceRemoved(string id) => Console.WriteLine($"{t()} removed {id}");
    public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? id) => Console.WriteLine($"{t()} default {flow}/{role} -> {id ?? "(none)"}");
    public void OnPropertyValueChanged(string id, PropertyKey key) { }
}

internal sealed class VolumeCallback(Func<string> t, string name) : IAudioEndpointVolumeCallback
{
    public int OnNotify(IntPtr data)
    {
        var ctx = Marshal.PtrToStructure<Guid>(data);
        var muted = Marshal.ReadInt32(data, 16) != 0;
        var level = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, 20));
        Console.WriteLine($"{t()} volume muted={muted} level={level:F2} ctx={ctx} ({name})");
        return 0;
    }
}

/// <summary>Watches HKCU ConsentStore for microphone and webcam with RegNotifyChangeKeyValue.</summary>
internal sealed class ConsentWatcher
{
    const string Base = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    public event Action<string, List<string>>? Changed;
    readonly Dictionary<string, string> _last = new();

    public void Start()
    {
        foreach (var cap in new[] { "microphone", "webcam" })
        {
            var t = new Thread(() => Loop(cap)) { IsBackground = true, Name = "watch-" + cap };
            t.Start();
        }
    }

    void Loop(string cap)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Base}\{cap}")!;
        using var evt = new AutoResetEvent(false);
        while (true)
        {
            // Arm before reading so no change between read and wait is lost.
            var rc = RegNotifyChangeKeyValue(key.Handle.DangerousGetHandle(), true, 0x1 | 0x4, evt.SafeWaitHandle.DangerousGetHandle(), true);
            if (rc != 0) { Console.WriteLine($"RegNotifyChangeKeyValue failed {rc}"); return; }
            var live = Live(key);
            var sig = string.Join("|", live);
            lock (_last)
            {
                if (!_last.TryGetValue(cap, out var prev) || prev != sig)
                {
                    _last[cap] = sig;
                    Changed?.Invoke(cap, live);
                }
            }
            evt.WaitOne();
        }
    }

    static List<string> Live(RegistryKey root)
    {
        var live = new List<string>();
        void Scan(RegistryKey k, bool packaged)
        {
            foreach (var name in k.GetSubKeyNames())
            {
                if (packaged && name == "NonPackaged") continue;
                using var sub = k.OpenSubKey(name);
                if (sub is null) continue;
                var start = sub.GetValue("LastUsedTimeStart") is long s ? s : 0;
                var stop = sub.GetValue("LastUsedTimeStop") is long e ? e : -1;
                if (start > 0 && stop == 0)
                    live.Add($"{name} (since {DateTime.FromFileTime(start):HH:mm:ss.fff})");
            }
        }
        Scan(root, true);
        using var np = root.OpenSubKey("NonPackaged");
        if (np is not null) Scan(np, false);
        return live;
    }

    [DllImport("advapi32.dll")]
    static extern int RegNotifyChangeKeyValue(IntPtr hKey, bool watchSubtree, uint filter, IntPtr hEvent, bool async);
}
