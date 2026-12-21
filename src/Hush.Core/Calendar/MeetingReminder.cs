namespace Hush.Core.Calendar;

/// <summary>
/// Decides when to remind about a meeting: once per occurrence, online meetings only (they have a Join link),
/// in the minute before it starts. The app asks every 30 seconds, so the reminder lands 45 to 75 seconds early.
/// </summary>
public sealed class MeetingReminder
{
    /// <summary>How early a reminder may fire. With a 30 s tick this means "about a minute before".</summary>
    public static readonly TimeSpan Lead = TimeSpan.FromSeconds(75);

    /// <summary>A meeting that started more than this long ago gets no reminder (you're late; the bar shows it).</summary>
    public static readonly TimeSpan Late = TimeSpan.FromMinutes(1);

    private readonly HashSet<string> _reminded = new(StringComparer.Ordinal);

    /// <summary>The meeting to remind about now, or null. Never the same occurrence twice.</summary>
    public Meeting? Due(Meeting? next, DateTimeOffset now) => next is null ? null : Due([next], now);

    /// <summary>
    /// The first online meeting in its reminder window that hasn't been reminded yet. Looks at every meeting, so an
    /// overlapping block without a link (or an earlier meeting still running) can't hide it.
    /// </summary>
    public Meeting? Due(IReadOnlyList<Meeting> meetings, DateTimeOffset now)
    {
        foreach (var meeting in meetings)
        {
            if (meeting.Join is null || meeting.Start - now > Lead || now >= meeting.Start + Late || _reminded.Contains(meeting.Key))
            {
                continue;
            }

            _reminded.Add(meeting.Key);
            return meeting;
        }

        return null;
    }
}
