using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Probe;

// Undocumented, used by Windows' Sound panel, SoundSwitch and EarTrumpet. Spike-only: to simulate the
// user changing the default mic. Hush itself never changes the default device.
[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
internal class PolicyConfigClient { }

[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    void Unused1(); void Unused2(); void Unused3(); void Unused4();
    void Unused5(); void Unused6(); void Unused7(); void Unused8();
    void GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, ref PropertyKey key, ref PropVariant pv);
    void SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, ref PropertyKey key, ref PropVariant pv);
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
    void SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, short visible);
}

internal static class MuteTests
{
    public static void SetDefault(string id)
    {
        var pc = (IPolicyConfig)new PolicyConfigClient();
        foreach (var r in new[] { ERole.Console, ERole.Multimedia, ERole.Communications }) pc.SetDefaultEndpoint(id, r);
    }

    /// <summary>Hold "muted" on the default mic: when anyone else unmutes it, mute it again. Reports the live window.</summary>
    public static void Guard(int seconds, Func<string> t)
    {
        var e = CA.Enumerator();
        var d = CA.DefaultCapture(e) ?? throw new InvalidOperationException("no mic");
        var v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
        var ours = Guid.NewGuid();
        var cb = new GuardCallback(v, ours, t);
        Marshal.ThrowExceptionForHR(v.RegisterControlChangeNotify(cb));
        Marshal.ThrowExceptionForHR(v.SetMute(true, ref ours));
        Console.WriteLine($"{t()} guard: holding {CA.Name(d)} muted, context {ours}");
        Thread.Sleep(seconds * 1000);
        v.UnregisterControlChangeNotify(cb);
        Marshal.ThrowExceptionForHR(v.SetMute(false, ref ours));
        Console.WriteLine($"{t()} guard: released (unmuted)");
    }

    sealed class GuardCallback(IAudioEndpointVolume v, Guid ours, Func<string> t) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr data)
        {
            var ctx = Marshal.PtrToStructure<Guid>(data);
            var muted = Marshal.ReadInt32(data, 16) != 0;
            if (ctx == ours) { Console.WriteLine($"{t()} guard: own change muted={muted}"); return 0; }
            Console.WriteLine($"{t()} guard: external change muted={muted} ctx={ctx}");
            if (!muted)
            {
                // Never call back into the endpoint on the notification thread; hand off.
                var sw = Stopwatch.StartNew();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var c = ours;
                    v.SetMute(true, ref c);
                    Console.WriteLine($"{t()} guard: re-muted {sw.Elapsed.TotalMilliseconds:F1} ms after the callback");
                });
            }
            return 0;
        }
    }

    /// <summary>Keep whatever mic becomes default muted. Reports how long the new default stays live.</summary>
    public static void Follow(int seconds, Func<string> t)
    {
        var e = CA.Enumerator();
        var client = new FollowClient(t);
        Marshal.ThrowExceptionForHR(e.RegisterEndpointNotificationCallback(client));
        var d = CA.DefaultCapture(e);
        if (d is not null) client.MuteNow(CA.Id(d), "start");
        Thread.Sleep(seconds * 1000);
        e.UnregisterEndpointNotificationCallback(client);
    }

    sealed class FollowClient(Func<string> t) : IMMNotificationClient
    {
        readonly Guid _ours = Guid.NewGuid();
        public void MuteNow(string id, string why)
        {
            var sw = Stopwatch.StartNew();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var e = CA.Enumerator();
                if (e.GetDevice(id, out var d) != 0) return;
                var v = CA.Activate<IAudioEndpointVolume>(d, CA.IID_IAudioEndpointVolume);
                var c = _ours;
                v.SetMute(true, ref c);
                v.GetMute(out var m);
                Console.WriteLine($"{t()} follow: {why}: muted={m} on {CA.Name(d)} in {sw.Elapsed.TotalMilliseconds:F1} ms");
            });
        }
        public void OnDeviceStateChanged(string id, uint state) { Console.WriteLine($"{t()} follow: state {state} {id}"); if (state == 1) MuteNow(id, "device became active"); }
        public void OnDeviceAdded(string id) => Console.WriteLine($"{t()} follow: added {id}");
        public void OnDeviceRemoved(string id) => Console.WriteLine($"{t()} follow: removed {id}");
        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? id)
        {
            if (flow != EDataFlow.Capture || id is null) return;
            Console.WriteLine($"{t()} follow: default capture ({role}) -> {id}");
            if (role == ERole.Communications) MuteNow(id, "new default");
        }
        public void OnPropertyValueChanged(string id, PropertyKey key) { }
    }
}
