using Hush.Core.Mute;

namespace Hush.Core.Settings;

public enum ThemeChoice
{
    System,
    Dark,
    Light,
}

/// <summary>Where the bar sits: a point on a named monitor, as fractions of its work area (survives DPI and resolution changes).</summary>
public sealed record BarPlacement(string Monitor, double X, double Y);

/// <summary>Everything the user can set. Stored as JSON in %APPDATA%\Hush\settings.json. The calendar link is stored separately, encrypted.</summary>
public sealed record AppSettings
{
    public string MuteKey { get; init; } = Hotkey.DefaultToggle.ToString();

    public string PushKey { get; init; } = Hotkey.DefaultPushToTalk.ToString();

    public MuteMode Mode { get; init; } = MuteMode.Toggle;

    public MuteTarget Target { get; init; } = MuteTarget.AllMics;

    public bool KeepMuted { get; init; } = true;

    public bool PressAppShortcut { get; init; }

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    public bool AlwaysShowBar { get; init; }

    public bool ClickThrough { get; init; }

    public bool HideInFullscreen { get; init; } = true;

    public bool HideFromScreenShare { get; init; } = true;

    public BarPlacement? Placement { get; init; }

    public bool Sounds { get; init; } = true;

    public bool Flash { get; init; } = true;

    public bool CameraBorder { get; init; }

    public bool StartWithWindows { get; init; } = true;

    public bool CheckForUpdates { get; init; } = true;

    public IReadOnlyList<string> IgnoredApps { get; init; } = [];

    public MuteSettings Mute => new(Mode, Target, KeepMuted);
}
