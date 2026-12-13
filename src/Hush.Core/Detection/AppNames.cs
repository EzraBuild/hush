namespace Hush.Core.Detection;

/// <summary>Turns what Windows knows about a process into the short name shown on the bar.</summary>
public static class AppNames
{
    // Package family name without the publisher suffix -> name.
    private static readonly Dictionary<string, string> Packages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MSTeams"] = "Teams",
        ["MicrosoftTeams"] = "Teams",
        ["5319275A.WhatsAppDesktop"] = "WhatsApp",
        ["com.tinyspeck.slackdesktop"] = "Slack",
        ["Microsoft.WindowsCamera"] = "Camera",
        ["Microsoft.WindowsSoundRecorder"] = "Sound Recorder",
        ["Microsoft.ScreenSketch"] = "Snipping Tool",
        ["Microsoft.SkypeApp"] = "Skype",
        ["windows.immersivecontrolpanel"] = "Settings",
        ["MicrosoftWindows.Client.CBS"] = "Windows",
    };

    // Exe file name -> name. Discord's path changes with every version, so we never match on paths.
    private static readonly Dictionary<string, string> Exes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zoom.exe"] = "Zoom",
        ["discord.exe"] = "Discord",
        ["discordptb.exe"] = "Discord",
        ["discordcanary.exe"] = "Discord",
        ["chrome.exe"] = "Chrome",
        ["msedge.exe"] = "Edge",
        ["firefox.exe"] = "Firefox",
        ["brave.exe"] = "Brave",
        ["opera.exe"] = "Opera",
        ["vivaldi.exe"] = "Vivaldi",
        ["slack.exe"] = "Slack",
        ["ms-teams.exe"] = "Teams",
        ["teams.exe"] = "Teams",
        ["whatsapp.exe"] = "WhatsApp",
        ["whatsapp.root.exe"] = "WhatsApp",
        ["telegram.exe"] = "Telegram",
        ["signal.exe"] = "Signal",
        ["obs64.exe"] = "OBS",
    };

    private static readonly HashSet<string> BrowserExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe",
    };

    public const string Unknown = "An app";
    private const int MaxLength = 24;

    /// <summary>True for web browsers, where the meeting may be Meet, Teams or Zoom in a tab.</summary>
    public static bool IsBrowser(string? exeName) => exeName is not null && BrowserExes.Contains(exeName);

    /// <summary>
    /// Name in order of trust: known package, known exe, the exe's file description, the exe name.
    /// </summary>
    public static string Resolve(string? packageFamily, string? exeName, string? fileDescription)
    {
        if (!string.IsNullOrEmpty(packageFamily))
        {
            var cut = packageFamily.LastIndexOf('_');
            var name = cut > 0 ? packageFamily[..cut] : packageFamily;
            if (Packages.TryGetValue(name, out var known))
            {
                return known;
            }
        }

        if (!string.IsNullOrEmpty(exeName) && Exes.TryGetValue(exeName, out var byExe))
        {
            return byExe;
        }

        var description = fileDescription?.Trim();
        if (!string.IsNullOrEmpty(description))
        {
            return Shorten(description);
        }

        if (!string.IsNullOrEmpty(exeName))
        {
            var bare = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName[..^4] : exeName;
            if (bare.Length > 0)
            {
                return Shorten(bare);
            }
        }

        return Unknown;
    }

    private static string Shorten(string s) => s.Length <= MaxLength ? s : s[..(MaxLength - 1)].TrimEnd() + "…";
}
