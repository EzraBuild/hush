using System.Diagnostics;
using System.Runtime.InteropServices;
using Hush.Core.Audio;
using Hush.Core.Diagnostics;
using Hush.Core.Interop;

namespace Hush.Core.Mute;

/// <summary>What the UI shows about the mic.</summary>
public sealed record MuteView(MicStatus Status, bool? Want, MuteSettings Settings, IReadOnlyList<MicDevice> Devices);

/// <summary>
/// Mutes capture devices with Core Audio (IAudioEndpointVolume), so it works in every app. Follows device
/// changes and undoes outside unmutes while you're muted. Everything runs on the <see cref="AudioThread"/>.
/// </summary>
public sealed class MuteService : IDisposable
{
    /// <summary>Sent with every change Hush makes, so notifications can tell ours from others'.</summary>
    public static readonly Guid HushContext = new("6b1d3c3e-7a52-4d0f-9b0e-48757368a1e5");

    private readonly AudioThread _audio;
    private readonly MuteStateMachine _machine;
    private readonly Dictionary<string, Endpoint> _endpoints = new();
    private IMMDeviceEnumerator? _enumerator;
    private DeviceNotifications? _notifications;
    private bool _refreshQueued;
    private DateTimeOffset _lastReMuteNotice = DateTimeOffset.MinValue;

    public MuteService(AudioThread audio, MuteSettings settings)
    {
        _audio = audio;
        _machine = new MuteStateMachine(settings);
    }

    /// <summary>The mic state changed. Raised on the audio thread.</summary>
    public event Action<MuteView>? Changed;

    /// <summary>The mute changed without Hush's key (e.g. an app unmuted you). Raised on the audio thread.</summary>
    public event Action<MuteNotice>? Notice;

    /// <summary>Time from a key press reaching Hush to every device being set, in ms.</summary>
    public event Action<double>? Applied;

    public void Start() => _audio.Post(() =>
    {
        try
        {
            _enumerator = CoreAudio.CreateEnumerator();
            _notifications = new DeviceNotifications(this);
            Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_notifications));
        }
        catch (Exception ex)
        {
            Log.Error("Mute service couldn't start", ex);
        }

        Refresh();
        WarmUp();
    });

    public void Toggle(long pressedAt = 0) => Run(m => m.Toggle(), pressedAt);

    public void SetMuted(bool muted) => Run(m => m.SetMuted(muted), 0);

    public void KeyDown(long pressedAt = 0) => Run(m => m.KeyDown(), pressedAt);

    public void KeyUp(long pressedAt = 0) => Run(m => m.KeyUp(), pressedAt);

    public void UpdateSettings(MuteSettings settings) => Run(m => m.ChangeSettings(settings), 0);

    /// <summary>Mics apps are recording from (from detection), so "live" means live where it matters.</summary>
    public void SetInUse(IReadOnlySet<string> deviceIds) => _audio.Post(() =>
    {
        Execute(_machine.SetInUse(deviceIds));
        Publish();
    });

    /// <summary>Watch devices again (after sleep).</summary>
    public void Rebuild() => _audio.Post(Refresh);

    /// <summary>Loudest peak (0..1) across the mics in use, or the targeted mics. Cheap; call ~15 times a second.</summary>
    public Task<float> ReadPeakAsync(IReadOnlySet<string> inUse) => _audio.InvokeAsync(() =>
    {
        var peak = 0f;
        foreach (var (id, endpoint) in _endpoints)
        {
            if ((inUse.Count == 0 || inUse.Contains(id)) && endpoint.Meter.GetPeakValue(out var p) == 0)
            {
                peak = Math.Max(peak, p);
            }
        }

        return peak;
    });

    private void Run(Func<MuteStateMachine, IReadOnlyList<SetMute>> action, long pressedAt) => _audio.Post(() =>
    {
        Execute(action(_machine));
        if (pressedAt != 0)
        {
            Applied?.Invoke(Stopwatch.GetElapsedTime(pressedAt).TotalMilliseconds);
        }

        Publish();
    });

    private void Execute(IReadOnlyList<SetMute> commands)
    {
        foreach (var command in commands)
        {
            if (!_endpoints.TryGetValue(command.DeviceId, out var endpoint))
            {
                continue;
            }

            var context = HushContext;
            var hr = endpoint.Volume.SetMute(command.Muted, ref context);
            if (hr < 0) // S_FALSE (1) means "already that way", which is fine
            {
                Log.Error($"Couldn't {(command.Muted ? "mute" : "unmute")} {endpoint.Name} (0x{hr:X8})");
            }

            // Record what the device really is now, whatever we asked for.
            if (endpoint.Volume.GetMute(out var actual) == 0)
            {
                _machine.Observed(command.DeviceId, actual, byHush: true);
            }
        }
    }

    private void Refresh()
    {
        _refreshQueued = false;
        if (_enumerator is null)
        {
            return;
        }

        var seen = new HashSet<string>();
        var devices = new List<MicDevice>();
        var defaults = new HashSet<string>();
        foreach (var role in new[] { ERole.Console, ERole.Communications })
        {
            try
            {
                var d = CoreAudio.DefaultCaptureDevice(_enumerator, role);
                if (d is not null)
                {
                    defaults.Add(CoreAudio.GetId(d));
                    CoreAudio.Release(d);
                }
            }
            catch (COMException ex)
            {
                Log.Warn($"Couldn't read the default mic ({ex.HResult:X8})");
            }
        }

        List<IMMDevice> active;
        try
        {
            active = CoreAudio.ActiveCaptureDevices(_enumerator);
        }
        catch (COMException ex)
        {
            Log.Error($"Couldn't list mics (0x{ex.HResult:X8})");
            active = [];
        }

        foreach (var device in active)
        {
            try
            {
                var id = CoreAudio.GetId(device);
                seen.Add(id);
                if (!_endpoints.TryGetValue(id, out var endpoint))
                {
                    var volume = CoreAudio.Activate<IAudioEndpointVolume>(device);
                    var meter = CoreAudio.Activate<IAudioMeterInformation>(device);
                    endpoint = new Endpoint(this, id, CoreAudio.GetFriendlyName(device), volume, meter);
                    Marshal.ThrowExceptionForHR(volume.RegisterControlChangeNotify(endpoint));
                    _endpoints[id] = endpoint;
                }

                endpoint.Volume.GetMute(out var muted);
                devices.Add(new MicDevice(id, endpoint.Name, muted, defaults.Contains(id)));
            }
            catch (COMException ex)
            {
                Log.Warn($"Couldn't open a mic for muting ({ex.HResult:X8})");
            }
            finally
            {
                CoreAudio.Release(device);
            }
        }

        foreach (var gone in _endpoints.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _endpoints[gone].Close();
            _endpoints.Remove(gone);
        }

        Execute(_machine.SetDevices(devices));
        Log.Info($"Mics: {devices.Count} ({string.Join(", ", devices.Select(d => $"{d.Name}{(d.IsDefault ? " [default]" : string.Empty)}: {(d.Muted ? "muted" : "live")}"))})");
        Publish();
    }

    /// <summary>
    /// Runs the mute path once before the first key press, so the first press is as fast as the rest.
    /// Measured: the first press took 48 ms cold, later ones under 2 ms (budget 30 ms).
    /// </summary>
    private void WarmUp()
    {
        var timer = Stopwatch.StartNew();
        var dry = new MuteStateMachine(_machine.Settings);
        Observe(dry, dry.SetDevices([new MicDevice("warm-up", "warm-up", false, true)]));
        Observe(dry, dry.Toggle());
        _ = dry.Status;
        dry.Observed("warm-up", false, byHush: false);
        dry.KeyDown();
        dry.KeyUp();
        Observe(dry, dry.Toggle());
        Execute([]);

        // Setting a device to the state it's already in changes nothing, but prepares the call.
        foreach (var endpoint in _endpoints.Values)
        {
            if (endpoint.Volume.GetMute(out var muted) == 0)
            {
                var context = HushContext;
                endpoint.Volume.SetMute(muted, ref context);
            }
        }

        Log.Info($"Mute path warmed up in {timer.Elapsed.TotalMilliseconds:F0} ms");

        static void Observe(MuteStateMachine machine, IReadOnlyList<SetMute> commands)
        {
            foreach (var c in commands)
            {
                machine.Observed(c.DeviceId, c.Muted, byHush: true);
            }
        }
    }

    private void QueueRefresh()
    {
        _audio.Post(() =>
        {
            if (!_refreshQueued)
            {
                _refreshQueued = true;
                _audio.Post(Refresh);
            }
        });
    }

    private void OnDeviceMuteChanged(string deviceId, bool muted, bool byHush)
    {
        var (commands, notice) = _machine.Observed(deviceId, muted, byHush);
        Execute(commands);
        if (notice != MuteNotice.None)
        {
            Log.Info($"Mute changed outside Hush: {notice}");

            // An app fighting us could fire this many times a second; tell the user once in a while.
            if (notice != MuteNotice.ReMuted || DateTimeOffset.Now - _lastReMuteNotice > TimeSpan.FromSeconds(10))
            {
                if (notice == MuteNotice.ReMuted)
                {
                    _lastReMuteNotice = DateTimeOffset.Now;
                }

                Notice?.Invoke(notice);
            }
        }

        Publish();
    }

    private void Publish() => Changed?.Invoke(new MuteView(_machine.Status, _machine.Want, _machine.Settings, _machine.Devices.ToList()));

    /// <summary>
    /// On quit in push-to-talk mode, give each mic back the mute state it had before Hush changed it: that mute was
    /// Hush's, and Windows would keep it after Hush is gone. In toggle mode a mute the user chose is left as it is.
    /// </summary>
    public void ReleaseOnExit() => _audio.InvokeAsync(() =>
    {
        if (_machine.Settings.Mode == MuteMode.PushToTalk)
        {
            var commands = _machine.Release();
            Execute(commands);
            Log.Info($"Push to talk: gave {commands.Count} mic(s) back their own mute state on exit");
        }
    }).Wait(TimeSpan.FromSeconds(2));

    public void Dispose()
    {
        _audio.InvokeAsync(() =>
        {
            foreach (var endpoint in _endpoints.Values)
            {
                endpoint.Close();
            }

            _endpoints.Clear();
            if (_enumerator is not null && _notifications is not null)
            {
                try
                {
                    _enumerator.UnregisterEndpointNotificationCallback(_notifications);
                }
                catch (COMException)
                {
                }
            }

            CoreAudio.Release(_enumerator);
            _enumerator = null;
        }).Wait(TimeSpan.FromSeconds(2));
    }

    private sealed class Endpoint(MuteService owner, string id, string name, IAudioEndpointVolume volume, IAudioMeterInformation meter)
        : IAudioEndpointVolumeCallback
    {
        public string Name { get; } = name;

        public IAudioEndpointVolume Volume { get; } = volume;

        public IAudioMeterInformation Meter { get; } = meter;

        // Called by Windows on its own thread: never touch the device here, hand off.
        public int OnNotify(IntPtr data)
        {
            var context = Marshal.PtrToStructure<Guid>(data);
            var muted = Marshal.ReadInt32(data, 16) != 0;
            owner._audio.Post(() => owner.OnDeviceMuteChanged(id, muted, context == HushContext));
            return 0;
        }

        public void Close()
        {
            try
            {
                Volume.UnregisterControlChangeNotify(this);
            }
            catch (COMException)
            {
            }

            CoreAudio.Release(Volume);
            CoreAudio.Release(Meter);
        }
    }

    private sealed class DeviceNotifications(MuteService owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => owner.QueueRefresh();

        public void OnDeviceAdded(string deviceId) => owner.QueueRefresh();

        public void OnDeviceRemoved(string deviceId) => owner.QueueRefresh();

        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
        {
            if (flow == EDataFlow.Capture)
            {
                owner.QueueRefresh();
            }
        }

        public void OnPropertyValueChanged(string deviceId, PropertyKey key)
        {
        }
    }
}
