namespace Hush.Core.Detection;

/// <summary>An app using the mic or the camera right now.</summary>
/// <remarks>
/// <paramref name="Exe"/> lets the UI spot browsers, where the meeting is in a tab. <see cref="DeviceIds"/>
/// are Core Audio endpoint IDs for mics (empty for cameras), so mute state can be judged per mic in use.
/// </remarks>
public sealed record AppUse(string Name, string? Exe, IReadOnlyList<string> Devices, DateTimeOffset Since)
{
    public IReadOnlyList<string> DeviceIds { get; init; } = [];
}

/// <summary>What the bar shows: who is using the mic and camera, and how long the call has lasted.</summary>
public sealed record LiveSnapshot(
    IReadOnlyList<AppUse> Mic,
    IReadOnlyList<AppUse> Camera,
    bool InCall,
    DateTimeOffset? CallStartedAt)
{
    public static readonly LiveSnapshot Empty = new([], [], false, null);

    public bool MicInUse => Mic.Count > 0;

    public bool CameraInUse => Camera.Count > 0;

    /// <summary>Endpoint IDs of every mic an app is recording from right now.</summary>
    public IReadOnlySet<string> MicDeviceIdsInUse => Mic.SelectMany(a => a.DeviceIds).ToHashSet(StringComparer.Ordinal);
}

/// <summary>One capture session reported by Core Audio.</summary>
public sealed record MicSession(string Key, string AppName, string? Exe, string DeviceId, string DeviceName, bool Active);

/// <summary>One app streaming one camera, from the sensor activity monitor.</summary>
public sealed record CameraUse(string AppName, string? Exe, string DeviceName);

/// <summary>
/// Folds mic sessions and camera reports into a <see cref="LiveSnapshot"/>. Not thread-safe: the
/// detection service calls it from its audio thread only.
/// </summary>
/// <remarks>
/// A call starts when any app starts using the mic or camera, and ends <c>grace</c> after the last one
/// stops. Apps often reopen the mic when you switch devices; the grace keeps the timer running.
/// </remarks>
public sealed class LiveTracker
{
    private readonly TimeSpan _grace;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<string, (MicSession Session, DateTimeOffset? ActiveSince)> _mic = new();
    private readonly Dictionary<(string App, string Device), (DateTimeOffset Since, string? Exe)> _camera = new();
    private HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _callStart;
    private DateTimeOffset? _lastActiveEnd;

    public LiveTracker(TimeSpan grace, Func<DateTimeOffset> clock)
    {
        _grace = grace;
        _clock = clock;
    }

    /// <summary>When the call will be considered over if nothing else happens, or null.</summary>
    public DateTimeOffset? PendingEndAt => !AnyActive() && _callStart is not null && _lastActiveEnd is not null
        ? _lastActiveEnd + _grace
        : null;

    public void SetIgnored(IEnumerable<string> appNames)
    {
        _ignored = new HashSet<string>(appNames, StringComparer.OrdinalIgnoreCase);
        Recount();
    }

    public void Upsert(MicSession session)
    {
        var now = _clock();
        _mic.TryGetValue(session.Key, out var existing);
        DateTimeOffset? since = session.Active ? existing.ActiveSince ?? now : null;
        _mic[session.Key] = (session, since);
        Recount();
    }

    public void Remove(string sessionKey)
    {
        if (_mic.Remove(sessionKey))
        {
            Recount();
        }
    }

    public void ClearMic()
    {
        _mic.Clear();
        Recount();
    }

    public void SetCamera(IEnumerable<CameraUse> uses)
    {
        var now = _clock();
        var next = new Dictionary<(string, string), (DateTimeOffset, string?)>();
        foreach (var use in uses)
        {
            var key = (use.AppName, use.DeviceName);
            next[key] = (_camera.TryGetValue(key, out var old) ? old.Since : now, use.Exe);
        }

        _camera.Clear();
        foreach (var (key, value) in next)
        {
            _camera[key] = value;
        }

        Recount();
    }

    public LiveSnapshot Snapshot()
    {
        var now = _clock();
        if (!AnyActive() && _callStart is not null && _lastActiveEnd is not null && now - _lastActiveEnd >= _grace)
        {
            _callStart = null;
            _lastActiveEnd = null;
        }

        var mic = _mic.Values
            .Where(m => m.ActiveSince is not null && !_ignored.Contains(m.Session.AppName))
            .GroupBy(m => m.Session.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUse(
                g.First().Session.AppName,
                g.Select(m => m.Session.Exe).FirstOrDefault(e => e is not null),
                g.Select(m => m.Session.DeviceName).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList(),
                g.Min(m => m.ActiveSince!.Value))
            {
                DeviceIds = g.Select(m => m.Session.DeviceId).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList(),
            })
            .OrderBy(a => a.Since).ThenBy(a => a.Name, StringComparer.Ordinal)
            .ToList();

        var camera = _camera
            .Where(c => !_ignored.Contains(c.Key.App))
            .GroupBy(c => c.Key.App, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUse(
                g.First().Key.App,
                g.Select(c => c.Value.Exe).FirstOrDefault(e => e is not null),
                g.Select(c => c.Key.Device).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList(),
                g.Min(c => c.Value.Since)))
            .OrderBy(a => a.Since).ThenBy(a => a.Name, StringComparer.Ordinal)
            .ToList();

        return new LiveSnapshot(mic, camera, _callStart is not null, _callStart);
    }

    private bool AnyActive() =>
        _mic.Values.Any(m => m.ActiveSince is not null && !_ignored.Contains(m.Session.AppName))
        || _camera.Keys.Any(c => !_ignored.Contains(c.App));

    private void Recount()
    {
        var now = _clock();
        if (AnyActive())
        {
            var resumedWithinGrace = _lastActiveEnd is not null && now - _lastActiveEnd < _grace;
            if (_callStart is null || (!resumedWithinGrace && _lastActiveEnd is not null))
            {
                _callStart = now;
            }

            _lastActiveEnd = null;
        }
        else if (_callStart is not null && _lastActiveEnd is null)
        {
            _lastActiveEnd = now;
        }
    }
}
