namespace Hush.Core.Mute;

public enum MuteMode
{
    /// <summary>The key flips between live and muted.</summary>
    Toggle,

    /// <summary>Muted unless the key is held.</summary>
    PushToTalk,

    /// <summary>Live unless the key is held (a cough button).</summary>
    PushToMute,
}

public enum MuteTarget
{
    /// <summary>Every active mic. Never wrong, because an app may record from any of them.</summary>
    AllMics,

    /// <summary>Only the default mic (console and communications roles).</summary>
    DefaultMic,
}

public enum MicStatus
{
    NoMic,
    Live,
    Muted,
}

/// <summary>Why the mute changed without the user pressing Hush's key.</summary>
public enum MuteNotice
{
    None,

    /// <summary>Something else unmuted a mic while Hush had you muted; Hush muted it again.</summary>
    ReMuted,

    /// <summary>Something else muted a mic; Hush now treats you as muted everywhere.</summary>
    MutedElsewhere,

    /// <summary>Something else unmuted a mic and "keep me muted" is off; Hush follows.</summary>
    UnmutedElsewhere,
}

public sealed record MuteSettings(MuteMode Mode = MuteMode.Toggle, MuteTarget Target = MuteTarget.AllMics, bool KeepMuted = true);

/// <summary>A capture device as last observed.</summary>
public sealed record MicDevice(string Id, string Name, bool Muted, bool IsDefault);

/// <summary>An instruction to the audio layer.</summary>
public sealed record SetMute(string DeviceId, bool Muted);

/// <summary>
/// Decides what to mute. Pure: it never touches a device, it returns <see cref="SetMute"/> commands and is
/// told what actually happened. The status it reports is always the observed one, never the wish.
/// </summary>
/// <remarks>
/// Until the user first acts, Hush only observes (<see cref="Want"/> is null) and changes nothing.
/// Not thread-safe: the mute service calls it from the audio thread only.
/// </remarks>
public sealed class MuteStateMachine
{
    private readonly List<MicDevice> _devices = new();
    private IReadOnlySet<string> _inUse = new HashSet<string>();

    // Each mic's own mute state from before Hush first changed it, so it can be given back.
    private readonly Dictionary<string, bool> _before = new();

    public MuteStateMachine(MuteSettings settings)
    {
        Settings = settings;
        if (settings.Mode == MuteMode.PushToTalk)
        {
            Want = true;
        }
    }

    public MuteSettings Settings { get; private set; }

    /// <summary>True: the user wants to be muted. False: live. Null: Hush hasn't been asked yet.</summary>
    public bool? Want { get; private set; }

    public bool KeyHeld { get; private set; }

    public IReadOnlyList<MicDevice> Devices => _devices;

    /// <summary>
    /// Muted only if every mic that matters is muted: the mics apps are recording from, or when none are,
    /// the mics Hush targets. One live mic in use means you're live.
    /// </summary>
    public MicStatus Status
    {
        get
        {
            if (_devices.Count == 0)
            {
                return MicStatus.NoMic;
            }

            var relevant = _devices.Where(d => _inUse.Contains(d.Id)).ToList();
            if (relevant.Count == 0)
            {
                relevant = _devices.Where(IsTarget).ToList();
            }

            if (relevant.Count == 0)
            {
                relevant = _devices;
            }

            return relevant.All(d => d.Muted) ? MicStatus.Muted : MicStatus.Live;
        }
    }

    public IReadOnlyList<SetMute> ChangeSettings(MuteSettings settings)
    {
        var old = Settings;
        Settings = settings;
        if (settings.Mode != old.Mode)
        {
            // The push key's hook is recreated, so whether it's held is unknown: start from "not held".
            KeyHeld = false;
            if (settings.Mode == MuteMode.PushToTalk)
            {
                Want = true;
            }
            else if (settings.Mode == MuteMode.PushToMute && old.Mode == MuteMode.PushToTalk)
            {
                // That mute was push-to-talk's, not the user's; push-to-mute rests live.
                Want = false;
            }
        }
        else if (settings.Mode == MuteMode.PushToTalk && Want is null)
        {
            Want = !KeyHeld;
        }

        return Apply();
    }

    /// <summary>Flip what the user sees: live becomes muted and muted becomes live.</summary>
    public IReadOnlyList<SetMute> Toggle()
    {
        Want = Status switch
        {
            MicStatus.Live => true,
            MicStatus.Muted => false,
            _ => !(Want ?? false),
        };
        return Apply();
    }

    public IReadOnlyList<SetMute> SetMuted(bool muted)
    {
        Want = muted;
        return Apply();
    }

    /// <summary>Push-to-talk or push-to-mute key went down. Key repeat is ignored.</summary>
    public IReadOnlyList<SetMute> KeyDown()
    {
        if (KeyHeld)
        {
            return [];
        }

        KeyHeld = true;
        switch (Settings.Mode)
        {
            case MuteMode.PushToTalk:
                Want = false;
                break;
            case MuteMode.PushToMute:
                Want = true;
                break;
            default:
                return [];
        }

        return Apply();
    }

    public IReadOnlyList<SetMute> KeyUp()
    {
        if (!KeyHeld)
        {
            return [];
        }

        KeyHeld = false;
        switch (Settings.Mode)
        {
            case MuteMode.PushToTalk:
                Want = true;
                break;
            case MuteMode.PushToMute:
                Want = false;
                break;
            default:
                return [];
        }

        return Apply();
    }

    /// <summary>The set of active mics changed (plugged in, removed, new default, woke from sleep).</summary>
    public IReadOnlyList<SetMute> SetDevices(IEnumerable<MicDevice> devices)
    {
        _devices.Clear();
        _devices.AddRange(devices);

        // A mic that went away has no "before" any more; if it comes back, its state then is its own.
        foreach (var gone in _before.Keys.Where(id => _devices.All(d => d.Id != id)).ToList())
        {
            _before.Remove(gone);
        }

        return Apply();
    }

    /// <summary>
    /// Which mics apps are recording from (from detection). Those are always controlled, whatever the target:
    /// if you're muted and an app starts recording from another mic, that mic is muted too.
    /// </summary>
    public IReadOnlyList<SetMute> SetInUse(IReadOnlySet<string> deviceIds)
    {
        _inUse = deviceIds;
        return Apply();
    }

    /// <summary>A device's mute changed. <paramref name="byHush"/> is true when Hush made the change.</summary>
    public (IReadOnlyList<SetMute> Commands, MuteNotice Notice) Observed(string deviceId, bool muted, bool byHush)
    {
        var index = _devices.FindIndex(d => d.Id == deviceId);
        if (index < 0)
        {
            return ([], MuteNotice.None);
        }

        var device = _devices[index];
        _devices[index] = device with { Muted = muted };
        if (byHush || device.Muted == muted || !IsControlled(device))
        {
            return ([], MuteNotice.None);
        }

        if (!muted && Want == true && Settings.KeepMuted)
        {
            return (Record([new SetMute(deviceId, true)]), MuteNotice.ReMuted);
        }

        // Any other outside change is the user's (or an app's) choice for this mic: it's its own state now.
        _before[deviceId] = muted;
        if (!IsTarget(device))
        {
            // A mic Hush only watches because an app uses it: record the change, don't spread it.
            return ([], MuteNotice.None);
        }

        if (!muted && Want == true)
        {
            Want = false;
            return (Apply(), MuteNotice.UnmutedElsewhere);
        }

        if (muted && Want != true)
        {
            // Muting is always safe: adopt it everywhere Hush mutes.
            Want = true;
            return (Apply(), MuteNotice.MutedElsewhere);
        }

        return ([], MuteNotice.None);
    }

    private bool IsTarget(MicDevice device) => Settings.Target == MuteTarget.AllMics || device.IsDefault;

    /// <summary>Targets, plus any mic an app is recording from: "mute me" must cover the mic that's actually used.</summary>
    private bool IsControlled(MicDevice device) => IsTarget(device) || _inUse.Contains(device.Id);

    private IReadOnlyList<SetMute> Apply()
    {
        if (Want is not { } want)
        {
            return [];
        }

        var commands = new List<SetMute>();
        foreach (var d in _devices.Where(d => d.Muted != want))
        {
            if (IsTarget(d))
            {
                commands.Add(new SetMute(d.Id, want));
            }
            else if (_inUse.Contains(d.Id) && (want || (_before.TryGetValue(d.Id, out var before) && !before)))
            {
                // A mic outside the target that an app records from: muted for you, but only unmuted if Hush muted it.
                commands.Add(new SetMute(d.Id, want));
            }
        }

        return Record(commands);
    }

    /// <summary>
    /// Commands that give each mic back the mute state it had before Hush first changed it. Used when Hush quits
    /// in push-to-talk mode: that mute was Hush's, but a mic the user had muted themselves stays muted.
    /// </summary>
    public IReadOnlyList<SetMute> Release() =>
        _devices.Where(d => _before.TryGetValue(d.Id, out var before) && d.Muted != before)
            .Select(d => new SetMute(d.Id, _before[d.Id]))
            .ToList();

    private IReadOnlyList<SetMute> Record(IReadOnlyList<SetMute> commands)
    {
        foreach (var command in commands)
        {
            var device = _devices.FirstOrDefault(d => d.Id == command.DeviceId);
            if (device is not null)
            {
                _before.TryAdd(device.Id, device.Muted);
            }
        }

        return commands;
    }
}
