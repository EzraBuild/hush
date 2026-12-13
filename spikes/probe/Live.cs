using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Probe;

/// <summary>Event-driven mic detection: session created + session state changes, on every capture device.</summary>
internal sealed class MicSessionWatcher : IAudioSessionNotification
{
    readonly Func<string> _t;
    readonly List<object> _keep = new();
    public MicSessionWatcher(Func<string> t) { _t = t; }

    public void Start()
    {
        var e = CA.Enumerator();
        foreach (var d in CA.ActiveCaptures(e))
        {
            var name = CA.Name(d);
            var mgr = CA.Activate<IAudioSessionManager2>(d, CA2.IID_IAudioSessionManager2);
            Marshal.ThrowExceptionForHR(mgr.GetSessionEnumerator(out var en)); // required before notifications fire
            en.GetCount(out var n);
            for (var i = 0; i < n; i++) { en.GetSession(i, out var s); Hook(s, name); }
            Marshal.ThrowExceptionForHR(mgr.RegisterSessionNotification(new Created(this, name)));
            _keep.Add(mgr);
        }
    }

    void Hook(IAudioSessionControl2 s, string device)
    {
        if (s.IsSystemSoundsSession() == 0) return;
        s.GetProcessId(out var pid);
        var ev = new Events(_t, pid, device);
        s.RegisterAudioSessionNotification(ev);
        _keep.Add(s); _keep.Add(ev);
    }

    public int OnSessionCreated(IAudioSessionControl2 session) => 0;

    sealed class Created(MicSessionWatcher w, string device) : IAudioSessionNotification
    {
        public int OnSessionCreated(IAudioSessionControl2 s)
        {
            s.GetProcessId(out var pid);
            s.GetState(out var st);
            Console.WriteLine($"{w._t()} MIC session created pid={pid} {Name(pid)} state={st} on {device}");
            w.Hook(s, device);
            return 0;
        }
    }

    sealed class Events(Func<string> t, uint pid, string device) : IAudioSessionEvents
    {
        public int OnDisplayNameChanged(string name, ref Guid ctx) => 0;
        public int OnIconPathChanged(string path, ref Guid ctx) => 0;
        public int OnSimpleVolumeChanged(float v, bool m, ref Guid ctx) => 0;
        public int OnChannelVolumeChanged(uint c, IntPtr v, uint ch, ref Guid ctx) => 0;
        public int OnGroupingParamChanged(ref Guid p, ref Guid ctx) => 0;
        public int OnStateChanged(AudioSessionState st) { Console.WriteLine($"{t()} MIC state pid={pid} {Name(pid)} -> {st} on {device}"); return 0; }
        public int OnSessionDisconnected(int reason) { Console.WriteLine($"{t()} MIC disconnected pid={pid} reason={reason}"); return 0; }
    }

    internal static string Name(uint pid)
    {
        try { return Process.GetProcessById((int)pid).ProcessName; } catch { return "?"; }
    }
}
