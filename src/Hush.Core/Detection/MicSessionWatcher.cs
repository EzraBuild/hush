using System.Runtime.InteropServices;
using Hush.Core.Audio;
using Hush.Core.Diagnostics;
using Hush.Core.Interop;

namespace Hush.Core.Detection;

/// <summary>
/// Watches every capture device's audio sessions by event (no polling) and reports which process
/// is recording on which mic. All Core Audio work happens on the <see cref="AudioThread"/>.
/// </summary>
internal sealed class MicSessionWatcher : IDisposable
{
    private readonly AudioThread _audio;
    private readonly AppNamer _namer;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private readonly List<DeviceWatch> _devices = new();
    private readonly Dictionary<string, SessionWatch> _sessions = new();
    private IMMDeviceEnumerator? _enumerator;
    private DeviceNotifications? _deviceNotifications;
    private bool _rebuildQueued;
    private int _keySeed;

    public MicSessionWatcher(AudioThread audio, AppNamer namer)
    {
        _audio = audio;
        _namer = namer;
    }

    /// <summary>A session was added or changed state. Raised on the audio thread.</summary>
    public event Action<MicSession>? SessionChanged;

    /// <summary>A session ended. Raised on the audio thread.</summary>
    public event Action<string>? SessionRemoved;

    /// <summary>Everything was torn down and is about to be reported again. Raised on the audio thread.</summary>
    public event Action? Reset;

    /// <summary>A rebuild finished (sessions re-reported, or none left). Raised on the audio thread.</summary>
    public event Action? Rebuilt;

    /// <summary>A device appeared, disappeared, changed state or became the default capture device. Raised on the audio thread.</summary>
    public event Action? DevicesChanged;

    public int DeviceCount => _devices.Count;

    /// <summary>Call on the audio thread.</summary>
    public void Start()
    {
        _enumerator = CoreAudio.CreateEnumerator();
        _deviceNotifications = new DeviceNotifications(this);
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_deviceNotifications));
        WatchDevices();
    }

    /// <summary>Tear down and watch again: after sleep, a device change or an audio service restart.</summary>
    public void Rebuild()
    {
        _rebuildQueued = false;
        UnwatchDevices();
        Reset?.Invoke();
        try
        {
            WatchDevices();
        }
        catch (COMException ex)
        {
            // The audio service may be restarting: recreate everything.
            Log.Warn($"Mic watcher rebuild failed ({ex.HResult:X8}); starting over");
            StopCore();
            Start();
        }

        Rebuilt?.Invoke();
    }

    private void QueueRebuild()
    {
        _audio.Post(() =>
        {
            if (_rebuildQueued)
            {
                return;
            }

            _rebuildQueued = true;
            _audio.Post(Rebuild);
        });
    }

    private void WatchDevices()
    {
        var devices = CoreAudio.ActiveCaptureDevices(_enumerator!);
        foreach (var device in devices)
        {
            try
            {
                var id = CoreAudio.GetId(device);
                var name = CoreAudio.GetFriendlyName(device);
                var manager = CoreAudio.Activate<IAudioSessionManager2>(device);
                var watch = new DeviceWatch(this, id, name, manager);

                // Enumerating first is required before session notifications are delivered.
                Marshal.ThrowExceptionForHR(manager.GetSessionEnumerator(out var sessions));
                Marshal.ThrowExceptionForHR(sessions.GetCount(out var count));
                for (var i = 0; i < count; i++)
                {
                    if (sessions.GetSession(i, out var session) == 0)
                    {
                        Hook(session, id, name);
                    }
                }

                CoreAudio.Release(sessions);
                Marshal.ThrowExceptionForHR(manager.RegisterSessionNotification(watch));
                _devices.Add(watch);
            }
            catch (COMException ex)
            {
                Log.Warn($"Couldn't watch a capture device ({ex.HResult:X8})");
            }
            finally
            {
                CoreAudio.Release(device);
            }
        }

        Log.Info($"Watching {_devices.Count} capture device(s), {_sessions.Count} session(s)");
    }

    private void Hook(IAudioSessionControl2 session, string deviceId, string deviceName)
    {
        // S_OK (0) means "this is the system sounds session", which isn't an app.
        if (session.IsSystemSoundsSession() == 0 || session.GetProcessId(out var pid) != 0 || pid == 0 || pid == _ownProcessId)
        {
            CoreAudio.Release(session);
            return;
        }

        var key = session.GetSessionInstanceIdentifier(out var instance) == 0 && !string.IsNullOrEmpty(instance)
            ? instance
            : $"{deviceId}|{pid}|{Interlocked.Increment(ref _keySeed)}";
        if (_sessions.ContainsKey(key))
        {
            CoreAudio.Release(session);
            return;
        }

        var identity = _namer.Identify(pid);
        var watch = new SessionWatch(this, key, pid, identity, deviceId, deviceName, session);
        if (session.RegisterAudioSessionNotification(watch) != 0)
        {
            Log.Warn($"Couldn't watch a session of {identity.Name}");
        }

        _sessions[key] = watch;
        session.GetState(out var state);
        Report(watch, state);
    }

    private void Report(SessionWatch watch, AudioSessionState state)
    {
        if (state == AudioSessionState.Expired)
        {
            Drop(watch.Key);
            return;
        }

        SessionChanged?.Invoke(new MicSession(watch.Key, watch.Identity.Name, watch.Identity.ExeName, watch.DeviceId, watch.DeviceName, state == AudioSessionState.Active));
    }

    private void Drop(string key)
    {
        if (!_sessions.Remove(key, out var watch))
        {
            return;
        }

        watch.Session.UnregisterAudioSessionNotification(watch);
        CoreAudio.Release(watch.Session);
        SessionRemoved?.Invoke(key);
    }

    private void UnwatchDevices()
    {
        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.Remove(key, out var watch))
            {
                try
                {
                    watch.Session.UnregisterAudioSessionNotification(watch);
                }
                catch (COMException)
                {
                }

                CoreAudio.Release(watch.Session);
            }
        }

        foreach (var device in _devices)
        {
            try
            {
                device.Manager.UnregisterSessionNotification(device);
            }
            catch (COMException)
            {
            }

            CoreAudio.Release(device.Manager);
        }

        _devices.Clear();
    }

    private void StopCore()
    {
        UnwatchDevices();
        if (_enumerator is not null && _deviceNotifications is not null)
        {
            try
            {
                _enumerator.UnregisterEndpointNotificationCallback(_deviceNotifications);
            }
            catch (COMException)
            {
            }
        }

        CoreAudio.Release(_enumerator);
        _enumerator = null;
        _deviceNotifications = null;
    }

    /// <summary>Call on the audio thread.</summary>
    public void Dispose() => StopCore();

    // Raised by Windows on its own threads: only hand work to the audio thread.
    private sealed class DeviceWatch(MicSessionWatcher owner, string id, string name, IAudioSessionManager2 manager) : IAudioSessionNotification
    {
        public IAudioSessionManager2 Manager { get; } = manager;

        public int OnSessionCreated(IAudioSessionControl2 newSession)
        {
            owner._audio.Post(() => owner.Hook(newSession, id, name));
            return 0;
        }
    }

    private sealed class SessionWatch(MicSessionWatcher owner, string key, uint pid, AppIdentity identity, string deviceId, string deviceName, IAudioSessionControl2 session)
        : IAudioSessionEvents
    {
        public string Key { get; } = key;

        public uint ProcessId { get; } = pid;

        public AppIdentity Identity { get; } = identity;

        public string DeviceId { get; } = deviceId;

        public string DeviceName { get; } = deviceName;

        public IAudioSessionControl2 Session { get; } = session;

        public int OnStateChanged(AudioSessionState newState)
        {
            owner._audio.Post(() =>
            {
                if (owner._sessions.ContainsKey(Key))
                {
                    owner.Report(this, newState);
                }
            });
            return 0;
        }

        public int OnSessionDisconnected(int disconnectReason)
        {
            owner._audio.Post(() => owner.Drop(Key));
            return 0;
        }

        public int OnDisplayNameChanged(string newName, ref Guid eventContext) => 0;

        public int OnIconPathChanged(string newPath, ref Guid eventContext) => 0;

        public int OnSimpleVolumeChanged(float newVolume, bool newMute, ref Guid eventContext) => 0;

        public int OnChannelVolumeChanged(uint channelCount, IntPtr newChannelVolumes, uint changedChannel, ref Guid eventContext) => 0;

        public int OnGroupingParamChanged(ref Guid newGroupingParam, ref Guid eventContext) => 0;
    }

    private sealed class DeviceNotifications(MicSessionWatcher owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => Changed();

        public void OnDeviceAdded(string deviceId) => Changed();

        public void OnDeviceRemoved(string deviceId) => Changed();

        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
        {
            if (flow == EDataFlow.Capture)
            {
                owner._audio.Post(() => owner.DevicesChanged?.Invoke());
            }
        }

        public void OnPropertyValueChanged(string deviceId, PropertyKey key)
        {
        }

        private void Changed()
        {
            owner._audio.Post(() => owner.DevicesChanged?.Invoke());
            owner.QueueRebuild();
        }
    }
}
