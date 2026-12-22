using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace Hush.Core.Calendar;

/// <summary>One upcoming timed event from the calendar.</summary>
public sealed record Meeting(string Title, DateTimeOffset Start, DateTimeOffset End, JoinLink? Join)
{
    /// <summary>Stable per occurrence, so the 1-minute reminder fires once.</summary>
    public string Key => $"{Title}|{Start:O}";
}

/// <summary>The link didn't return an iCalendar file.</summary>
public sealed class NotACalendarException(string message) : Exception(message);

/// <summary>Turns ICS text into meetings, with recurrences and time zones resolved (Ical.Net).</summary>
public static class CalendarParser
{
    private static readonly string[] ConferenceProperties = ["X-GOOGLE-CONFERENCE", "X-MICROSOFT-SKYPETEAMSMEETINGURL", "X-MICROSOFT-ONLINEMEETINGEXTERNALLINK", "CONFERENCE"];

    /// <summary>Timed, not-cancelled events overlapping [from, to), soonest first. All-day events are skipped.</summary>
    public static IReadOnlyList<Meeting> Parse(string ics, DateTimeOffset from, DateTimeOffset to)
    {
        var text = ics.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (!text.StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotACalendarException("That link returned something that isn't a calendar.");
        }

        Ical.Net.Calendar calendar;
        try
        {
            calendar = Ical.Net.Calendar.Load(text) ?? throw new NotACalendarException("The calendar file is empty.");
        }
        catch (Exception ex) when (ex is not NotACalendarException)
        {
            throw new NotACalendarException($"The calendar file couldn't be read ({ex.GetType().Name}).");
        }

        var start = new CalDateTime(from.UtcDateTime.AddDays(-1), CalDateTime.UtcTzId, true);
        var end = new CalDateTime(to.UtcDateTime, CalDateTime.UtcTzId, true);
        var occurrences = Expand(calendar, start, end);
        var meetings = new List<Meeting>();
        foreach (var occurrence in occurrences)
        {
            if (occurrence.Source is not CalendarEvent e || e.IsAllDay || !occurrence.Period.StartTime.HasTime
                || string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var s = new DateTimeOffset(DateTime.SpecifyKind(occurrence.Period.StartTime.AsUtc, DateTimeKind.Utc));
            var f = occurrence.Period.EffectiveEndTime is { } endTime
                ? new DateTimeOffset(DateTime.SpecifyKind(endTime.AsUtc, DateTimeKind.Utc))
                : s.AddMinutes(30);
            if (f <= from || s >= to)
            {
                continue;
            }

            var conference = ConferenceProperties
                .Select(name => e.Properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Value?.ToString());
            var join = JoinLinks.Find([.. conference, e.Url?.ToString(), e.Location, e.Description]);
            meetings.Add(new Meeting(string.IsNullOrWhiteSpace(e.Summary) ? "Meeting" : e.Summary.Trim(), s, f, join));
        }

        return meetings.OrderBy(m => m.Start).ThenBy(m => m.Title, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Expands the whole calendar at once, which applies RECURRENCE-ID overrides (a moved or cancelled instance
    /// replaces its series instance). If one event can't be expanded (e.g. a rule that runs past year 9999), falls
    /// back to expanding event by event, applying overrides by hand. A broken event keeps the instances computed
    /// before it failed (they're real); nothing else is lost.
    /// </summary>
    private static List<Ical.Net.DataTypes.Occurrence> Expand(Ical.Net.Calendar calendar, CalDateTime start, CalDateTime end)
    {
        try
        {
            return Ical.Net.CollectionExtensions.TakeWhileBefore(calendar.GetOccurrences(start), end).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.Log.Warn($"Calendar expansion failed ({ex.GetType().Name}); expanding events one by one");
        }

        // Instances replaced by an override: same UID, and the override's RECURRENCE-ID is the original start.
        var replaced = calendar.Events
            .Where(e => e.RecurrenceIdentifier is not null)
            .Select(e => (e.Uid, e.RecurrenceIdentifier!.StartTime.AsUtc))
            .ToHashSet();

        var occurrences = new List<Ical.Net.DataTypes.Occurrence>();
        var skipped = 0;
        foreach (var e in calendar.Events)
        {
            try
            {
                foreach (var occurrence in Ical.Net.CollectionExtensions.TakeWhileBefore(e.GetOccurrences(start), end))
                {
                    if (e.RecurrenceIdentifier is null && replaced.Contains((e.Uid, occurrence.Period.StartTime.AsUtc)))
                    {
                        continue; // the override stands in for this instance
                    }

                    occurrences.Add(occurrence);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                skipped++; // instances already added are real and stay
            }
        }

        Diagnostics.Log.Warn($"{skipped} calendar event(s) couldn't be fully expanded; showing what could be");
        return occurrences;
    }
}

/// <summary>Which meeting to show, and how to say when it is.</summary>
public static class NextMeeting
{
    /// <summary>A meeting that started up to this long ago still counts as "now" (people join late).</summary>
    public static readonly TimeSpan LateJoin = TimeSpan.FromMinutes(10);

    /// <summary>Only look this far ahead.</summary>
    public static readonly TimeSpan Horizon = TimeSpan.FromHours(12);

    public static Meeting? Pick(IReadOnlyList<Meeting> meetings, DateTimeOffset now) =>
        meetings.FirstOrDefault(m => m.End > now && m.Start >= now - LateJoin && m.Start <= now + Horizon);

    /// <summary>The next meeting you can join (has a Zoom, Meet or Teams link), skipping blocks like "Focus time".</summary>
    public static Meeting? PickOnline(IReadOnlyList<Meeting> meetings, DateTimeOffset now) =>
        meetings.FirstOrDefault(m => m.Join is not null && m.End > now && m.Start >= now - LateJoin && m.Start <= now + Horizon);

    /// <summary>"now", "in 5 min", "at 14:30", "tomorrow at 09:00".</summary>
    public static string When(Meeting meeting, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        if (meeting.Start <= now)
        {
            return "now";
        }

        var minutes = (int)Math.Ceiling((meeting.Start - now).TotalMinutes);
        if (minutes < 60)
        {
            return $"in {minutes} min";
        }

        var localStart = TimeZoneInfo.ConvertTime(meeting.Start, zone);
        var localNow = TimeZoneInfo.ConvertTime(now, zone);
        return localStart.Date == localNow.Date ? $"at {localStart:HH:mm}" : $"tomorrow at {localStart:HH:mm}";
    }

    /// <summary>"Design sync in 5 min".</summary>
    public static string Describe(Meeting meeting, DateTimeOffset now, TimeZoneInfo? zone = null) => $"{meeting.Title} {When(meeting, now, zone)}";
}
