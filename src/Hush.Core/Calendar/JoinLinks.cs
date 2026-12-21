using System.Text.RegularExpressions;

namespace Hush.Core.Calendar;

/// <summary>A meeting link we know how to join.</summary>
public sealed record JoinLink(string Provider, string Url);

/// <summary>Finds a Zoom, Google Meet or Teams join link in an event's fields.</summary>
public static partial class JoinLinks
{
    private static readonly (string Provider, Regex Pattern)[] Patterns =
    [
        ("Zoom", ZoomRegex()),
        ("Meet", MeetRegex()),
        ("Teams", TeamsRegex()),
    ];

    /// <summary>Checks the fields in order (put conference fields first) and returns the first known link.</summary>
    public static JoinLink? Find(params string?[] fields)
    {
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field))
            {
                continue;
            }

            // Descriptions are often HTML: undo the common escapes before matching.
            var text = field.Replace("&amp;", "&", StringComparison.Ordinal).Replace("\\n", " ", StringComparison.Ordinal);
            foreach (var (provider, pattern) in Patterns)
            {
                var match = pattern.Match(text);
                if (match.Success)
                {
                    return new JoinLink(provider, match.Value.TrimEnd('.', ',', ')', ';', '>', '"', '\''));
                }
            }
        }

        return null;
    }

    [GeneratedRegex(@"https://([\w-]+\.)?zoom(gov)?\.us/(j|my|w|wc/join)/[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex ZoomRegex();

    [GeneratedRegex(@"https://meet\.google\.com/[a-z]{3}-[a-z]{4}-[a-z]{3}(\?[^\s""'<>]*)?", RegexOptions.IgnoreCase)]
    private static partial Regex MeetRegex();

    [GeneratedRegex(@"https://(teams\.microsoft\.com/l/meetup-join/|teams\.live\.com/meet/)[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex TeamsRegex();
}
