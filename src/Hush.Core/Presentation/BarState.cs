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
    public static BarState Compute(LiveSnapshot live, MicStatus mic, Func<AppUse, string> name, DateTimeOffset now, bool lensoLive = false)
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
            : live.InCall ? "Call ending" : "No call";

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

        return new BarState(live.InCall, tone, status, apps, live.CameraInUse, cameraLabel, timer, string.Join(". ", spoken) + ".");
    }
}
