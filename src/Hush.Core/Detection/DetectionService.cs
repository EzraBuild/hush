using Hush.Core.Audio;
using Hush.Core.Diagnostics;

namespace Hush.Core.Detection;

/// <summary>
/// Knows which apps are using the mic and camera, and whether a call is on. Event-driven: no polling.
/// </summary>
public sealed class DetectionService : IDisposable
{
    private readonly AudioThread _audio;
    private readonly AppNamer _namer = new();
    private readonly LiveTracker _tracker;
    private readonly MicSessionWatcher _mic;
    private readonly CameraWatcher _camera;
    private readonly Timer _graceTimer;
    private string _lastSignature = string.Empty;
    private IReadOnlyList<CameraUse> _windowsCameras = [];
    private CameraUse? _extraCamera;
    private volatile LiveSnapshot _current = LiveSnapshot.Empty;

    public DetectionService(AudioThread audio, TimeSpan? callEndGrace = null)
    {
        _audio = audio;
        _tracker = new LiveTracker(callEndGrace ?? TimeSpan.FromSeconds(5), () => DateTimeOffset.Now);
        _mic = new MicSessionWatcher(audio, _namer);
        _camera = new CameraWatcher(audio, _namer);
        _graceTimer = new Timer(_ => _audio.Post(Publish));

        _mic.SessionChanged += s =>
        {
            _tracker.Upsert(s);
            Publish();
        };
        _mic.SessionRemoved += key =>
        {
            _tracker.Remove(key);
            Publish();
        };
        _mic.Reset += () => _tracker.ClearMic();

        // A rebuild that finds no sessions raises no other event; without this the bar could keep showing a call.
        _mic.Rebuilt += Publish;
        _mic.DevicesChanged += () => DevicesChanged?.Invoke();
        _camera.Changed += uses =>
        {
            _windowsCameras = uses;
            _tracker.SetCamera(AllCameras());
            Publish();
        };
    }

    /// <summary>The state changed. Raised on the audio thread; marshal to the UI yourself.</summary>
    public event Action<LiveSnapshot>? Changed;

    /// <summary>A capture device appeared, went away or became the default. Raised on the audio thread.</summary>
    public event Action? DevicesChanged;

    public LiveSnapshot Current => _current;

    public bool CameraAvailable => _camera.Available;

    public void Start() => _audio.Post(() =>
    {
        try
        {
            _mic.Start();
        }
        catch (Exception ex)
        {
            Log.Error("Mic detection failed to start", ex);
        }

        _camera.Start();
        Publish();
    });

    /// <summary>Watch everything again, e.g. after the PC wakes from sleep.</summary>
    public void Rebuild() => _audio.Post(() =>
    {
        try
        {
            _mic.Rebuild();
        }
        catch (Exception ex)
        {
            Log.Error("Mic detection failed to rebuild", ex);
        }

        Publish();
    });

    /// <summary>
    /// A camera Windows' sensor monitor can't see (lenso's virtual camera is a DirectShow filter inside the app),
    /// reported by its own source. Null clears it.
    /// </summary>
    public void SetExtraCamera(CameraUse? use) => _audio.Post(() =>
    {
        _extraCamera = use;
        _tracker.SetCamera(AllCameras());
        Publish();
    });

    private IEnumerable<CameraUse> AllCameras() => _extraCamera is null ? _windowsCameras : _windowsCameras.Append(_extraCamera);

    public void SetIgnoredApps(IEnumerable<string> names)
    {
        var list = names.ToList();
        _audio.Post(() =>
        {
            _tracker.SetIgnored(list);
            Publish();
        });
    }

    private void Publish()
    {
        var snapshot = _tracker.Snapshot();
        var pending = _tracker.PendingEndAt;
        if (pending is not null)
        {
            var due = pending.Value - DateTimeOffset.Now;
            _graceTimer.Change(due < TimeSpan.Zero ? TimeSpan.Zero : due + TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan);
        }

        var signature = Signature(snapshot);
        if (signature == _lastSignature)
        {
            return;
        }

        _lastSignature = signature;
        _current = snapshot;
        Log.Info($"Live: call={snapshot.InCall} mic=[{string.Join(", ", snapshot.Mic.Select(a => a.Name))}] camera=[{string.Join(", ", snapshot.Camera.Select(a => a.Name))}]");
        Changed?.Invoke(snapshot);
    }

    // Device IDs are included: two mics can share a friendly name, and mute judges the one actually in use.
    private static string Signature(LiveSnapshot s) =>
        $"{s.InCall}|{s.CallStartedAt:O}|{string.Join(";", s.Mic.Select(a => $"{a.Name}:{string.Join(",", a.DeviceIds)}"))}|{string.Join(";", s.Camera.Select(a => $"{a.Name}:{string.Join(",", a.Devices)}"))}";

    public void Dispose()
    {
        _graceTimer.Dispose();
        _audio.InvokeAsync(() =>
        {
            _mic.Dispose();
            _camera.Dispose();
        }).Wait(TimeSpan.FromSeconds(2));
    }
}
