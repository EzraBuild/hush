using Hush.Core.Detection;
using Hush.Core.Mute;

namespace Hush.Core.Presentation;

public enum BarTone
{
    Live,
    Muted,
    NoMic,
}

/// <summary>Everything the bar shows, worked out from the live state and the mic state. Pure, so it's tested.</summary>
public sealed record BarState(
    bool InCall,
    BarTone Tone,
    string Status,
    string Apps,
    bool CameraOn,
    string CameraLabel,
    string Timer,
    string Spoken)
{
    /// <summary>"Design sync · in 2 min", shown before a call; null when there's nothing to show.</summary>
    public string? Meeting { get; init; }

    /// <summary>The meeting has a link we can open.</summary>
    public bool CanJoin { get; init; }

    public static BarState Compute(LiveSnapshot live, MicStatus mic, Func<AppUse, string> name, DateTimeOffset now, bool lensoLive = false, string? meeting = null, bool canJoin = false)
    {
        var tone = mic switch
        {
            MicStatus.Muted => BarTone.Muted,
            MicStatus.NoMic => BarTone.NoMic,
            _ => BarTone.Live,
        };
        var status = tone switch
        {
            BarTone.Muted => "MUTED",
            BarTone.NoMic => "NO MIC",
            _ => "LIVE",
        };

        var micApps = live.Mic.Select(name).Distinct().ToList();
        var camApps = live.Camera.Select(name).Distinct().ToList();
        var apps = micApps.Count > 0 ? StatusText.JoinNames(micApps)
            : camApps.Count > 0 ? StatusText.JoinNames(camApps)
            : live.InCall ? "Call ending"
            : meeting is not null ? string.Empty // before a meeting, the meeting says it all
            : "No call";

        var timer = live.CallStartedAt is { } start ? StatusText.Clock(now - start) : string.Empty;
        var cameraLabel = lensoLive ? "LENSO" : "CAM";

        var spoken = new List<string>
        {
            tone switch
            {
                BarTone.Muted => "You're muted",
                BarTone.NoMic => "No microphone found",
                _ => "You're live",
            },
        };
        if (micApps.Count > 0)
        {
            spoken.Add($"{StatusText.JoinNames(micApps)} {(micApps.Count == 1 ? "is" : "are")} using your mic");
        }

        if (live.CameraInUse)
        {
            spoken.Add(lensoLive ? "lenso camera on" : $"Camera on in {StatusText.JoinNames(camApps)}");
        }

        if (live.CallStartedAt is { } s)
        {
            spoken.Add($"call {StatusText.Duration(now - s)}");
        }

        if (meeting is not null)
        {
            spoken.Add($"Next meeting: {meeting}");
        }

        return new BarState(live.InCall, tone, status, apps, live.CameraInUse, cameraLabel, timer, string.Join(". ", spoken) + ".")
        {
            Meeting = meeting,
            CanJoin = meeting is not null && canJoin,
        };
    }
}
