using Hush.Core.Detection;

namespace Hush.Core.Presentation;

/// <summary>Plain-words descriptions of the live state, for the tray tooltip, menu and screen readers.</summary>
public static class StatusText
{
    /// <summary>"Zoom and Chrome" style list.</summary>
    public static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    /// <summary>"12 min", "1 h 05 min", "under a minute".</summary>
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.FromMinutes(1))
        {
            return "under a minute";
        }

        var minutes = (int)span.TotalMinutes;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
    }

    /// <summary>"m:ss" under an hour, "h:mm:ss" after.</summary>
    public static string Clock(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : $"{span.Minutes}:{span.Seconds:00}";
    }

    /// <summary>One line: who has the mic and camera, and for how long.</summary>
    /// <param name="name">Display name for an app (lets the UI turn "Chrome" into "Meet in Chrome").</param>
    public static string Describe(LiveSnapshot snapshot, Func<AppUse, string> name, DateTimeOffset now)
    {
        if (!snapshot.InCall)
        {
            return "No call";
        }

        var mic = snapshot.Mic.Select(name).Distinct().ToList();
        var cam = snapshot.Camera.Select(name).Distinct().ToList();
        var parts = new List<string>();
        if (mic.Count > 0)
        {
            parts.Add($"Mic: {JoinNames(mic)}");
        }

        if (cam.Count > 0)
        {
            parts.Add($"Camera: {JoinNames(cam)}");
        }

        if (parts.Count == 0)
        {
            parts.Add("Call ending");
        }

        if (snapshot.CallStartedAt is { } start)
        {
            parts.Add(Duration(now - start));
        }

        return string.Join(" · ", parts);
    }
}
