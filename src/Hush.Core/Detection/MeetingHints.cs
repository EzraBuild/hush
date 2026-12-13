namespace Hush.Core.Detection;

/// <summary>
/// Guesses which meeting service runs in a browser from its window titles. Only the active tab's
/// title is visible, so a meeting in a background tab gives no hint (the bar then just says "Chrome").
/// </summary>
public static class MeetingHints
{
    /// <summary>"Meet", "Teams", "Zoom" or null.</summary>
    public static string? FromWindowTitles(IEnumerable<string> titles)
    {
        foreach (var raw in titles)
        {
            var title = raw.Trim();
            if (title.Length == 0)
            {
                continue;
            }

            // Google Meet: "Meet - abc-defg-hij - Google Chrome" (also with en or em dash).
            if (title.StartsWith("Meet - ", StringComparison.Ordinal)
                || title.StartsWith("Meet – ", StringComparison.Ordinal)
                || title.StartsWith("Meet — ", StringComparison.Ordinal)
                || title.Contains("Google Meet", StringComparison.OrdinalIgnoreCase))
            {
                return "Meet";
            }

            if (title.Contains("Microsoft Teams", StringComparison.OrdinalIgnoreCase))
            {
                return "Teams";
            }

            if (title.StartsWith("Zoom", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Zoom Meeting", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Zoom Workplace", StringComparison.OrdinalIgnoreCase))
            {
                return "Zoom";
            }
        }

        return null;
    }
}
