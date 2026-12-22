using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public class CalendarParserTests
{
    private static readonly DateTimeOffset From = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(2);

    private static IReadOnlyList<Meeting> Parse(params string[] events) => CalendarParser.Parse(Ics.Calendar(events), From, To);

    [Fact]
    public void Reads_a_utc_event_with_its_join_link()
    {
        var m = Assert.Single(Parse(Ics.Event("a", "Design sync", "DTSTART:20261221T140000Z", "DTEND:20261221T143000Z", "LOCATION:https://acme.zoom.us/j/123456789?pwd=abc")));
        Assert.Equal("Design sync", m.Title);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 14, 0, 0, TimeSpan.Zero), m.Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 14, 30, 0, TimeSpan.Zero), m.End);
        Assert.Equal(new JoinLink("Zoom", "https://acme.zoom.us/j/123456789?pwd=abc"), m.Join);
    }

    [Fact]
    public void Resolves_iana_time_zones()
    {
        var m = Assert.Single(Parse(Ics.Event("a", "NY standup", "DTSTART;TZID=America/New_York:20261221T090000", "DTEND;TZID=America/New_York:20261221T091500")));
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 14, 0, 0, TimeSpan.Zero), m.Start); // EST = UTC-5
    }

    [Fact]
    public void Resolves_windows_time_zone_names_from_outlook()
    {
        var m = Assert.Single(Parse(Ics.Event("a", "Outlook call", "DTSTART;TZID=Pacific Standard Time:20261221T100000", "DTEND;TZID=Pacific Standard Time:20261221T110000")));
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 18, 0, 0, TimeSpan.Zero), m.Start); // PST = UTC-8
    }

    [Fact]
    public void Expands_weekly_recurrence_and_honours_exdate()
    {
        var weekly = Ics.Event("w", "Weekly", "DTSTART:20261207T150000Z", "DTEND:20261207T153000Z", "RRULE:FREQ=WEEKLY", "EXDATE:20261228T150000Z");
        var meetings = CalendarParser.Parse(Ics.Calendar(weekly), From, From.AddDays(15));
        Assert.Equal([new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 4, 15, 0, 0, TimeSpan.Zero)], meetings.Select(m => m.Start));
    }

    [Fact]
    public void A_moved_instance_of_a_series_replaces_the_original()
    {
        // Review finding: expanding events one by one listed both the 15:00 original and the 16:00 move.
        var series = Ics.Event("s", "Standup", "DTSTART:20261207T150000Z", "DTEND:20261207T151500Z", "RRULE:FREQ=WEEKLY");
        var moved = Ics.Event("s", "Standup", "DTSTART:20261221T160000Z", "DTEND:20261221T161500Z", "RECURRENCE-ID:20261221T150000Z");
        var meetings = Parse(series, moved);
        Assert.Equal([new DateTimeOffset(2026, 12, 21, 16, 0, 0, TimeSpan.Zero)], meetings.Select(m => m.Start));
    }

    [Fact]
    public void A_cancelled_instance_of_a_series_is_not_listed()
    {
        var series = Ics.Event("c", "Standup", "DTSTART:20261207T150000Z", "DTEND:20261207T151500Z", "RRULE:FREQ=WEEKLY");
        var cancelled = Ics.Event("c", "Standup", "DTSTART:20261221T150000Z", "DTEND:20261221T151500Z", "RECURRENCE-ID:20261221T150000Z", "STATUS:CANCELLED");
        Assert.Empty(Parse(series, cancelled));
    }

    [Fact]
    public void Skips_all_day_and_cancelled_events()
    {
        var meetings = Parse(
            Ics.Event("d", "Holiday", "DTSTART;VALUE=DATE:20261221", "DTEND;VALUE=DATE:20261222"),
            Ics.Event("c", "Gone", "DTSTART:20261221T150000Z", "DTEND:20261221T160000Z", "STATUS:CANCELLED"),
            Ics.Event("k", "Kept", "DTSTART:20261221T170000Z", "DTEND:20261221T173000Z"));
        Assert.Equal(["Kept"], meetings.Select(m => m.Title));
    }

    [Fact]
    public void Prefers_the_conference_field_over_links_in_the_description()
    {
        var m = Assert.Single(Parse(Ics.Event("g", "Google", "DTSTART:20261221T150000Z", "DTEND:20261221T160000Z",
            "DESCRIPTION:Old link https://acme.zoom.us/j/999",
            "X-GOOGLE-CONFERENCE:https://meet.google.com/abc-defg-hij")));
        Assert.Equal(new JoinLink("Meet", "https://meet.google.com/abc-defg-hij"), m.Join);
    }

    [Fact]
    public void Finds_teams_links_in_folded_html_descriptions()
    {
        // RFC 5545 folds long lines with CRLF + space.
        var m = Assert.Single(Parse(Ics.Event("t", "Teams review", "DTSTART:20261221T150000Z", "DTEND:20261221T160000Z",
            "DESCRIPTION:<p>Join: <a href=\"https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc%40\r\n thread.v2/0?context=x&amp;y=1\">Click here</a></p>")));
        Assert.Equal("Teams", m.Join?.Provider);
        Assert.Equal("https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc%40thread.v2/0?context=x&y=1", m.Join?.Url);
    }

    [Fact]
    public void Events_without_a_link_or_title_still_count()
    {
        var m = Assert.Single(Parse(Ics.Event("n", "", "DTSTART:20261221T150000Z", "DTEND:20261221T160000Z")));
        Assert.Equal("Meeting", m.Title);
        Assert.Null(m.Join);
    }

    [Fact]
    public void Events_outside_the_window_are_left_out_and_order_is_by_start()
    {
        var meetings = Parse(
            Ics.Event("2", "Second", "DTSTART:20261222T090000Z", "DTEND:20261222T100000Z"),
            Ics.Event("1", "First", "DTSTART:20261221T090000Z", "DTEND:20261221T100000Z"),
            Ics.Event("x", "Next week", "DTSTART:20261228T090000Z", "DTEND:20261228T100000Z"),
            Ics.Event("o", "Old", "DTSTART:20261201T090000Z", "DTEND:20261201T100000Z"));
        Assert.Equal(["First", "Second"], meetings.Select(m => m.Title));
    }

    [Theory]
    [InlineData("<!doctype html><html>Sign in</html>")]
    [InlineData("")]
    [InlineData("{\"error\":\"nope\"}")]
    public void Non_calendars_are_rejected_with_a_reason(string body)
    {
        var ex = Assert.Throws<NotACalendarException>(() => CalendarParser.Parse(body, From, To));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void A_broken_recurrence_rule_is_reported_not_swallowed()
    {
        var ics = Ics.Calendar(Ics.Event("b", "Bad", "DTSTART:20261221T100000Z", "DTEND:20261221T103000Z", "RRULE:FREQ=NOPE"));
        Assert.Throws<NotACalendarException>(() => CalendarParser.Parse(ics, From, To));
    }

    [Fact]
    public void An_event_that_cannot_be_fully_expanded_keeps_its_real_instances_and_the_rest_still_shows()
    {
        // Loads fine, but expanding it throws EvaluationOutOfRangeException at its second instance (year 102026).
        // Its first instance (its DTSTART) is real, so it stays; nothing else is lost.
        var broken = Ics.Event("x", "Broken", "DTSTART:20261221T100000Z", "DTEND:20261221T103000Z", "RRULE:FREQ=YEARLY;INTERVAL=100000");
        var good = Ics.Event("g", "Good", "DTSTART:20261221T120000Z", "DTEND:20261221T123000Z");
        Assert.Equal(["Broken", "Good"], Parse(broken, good).Select(m => m.Title));
    }

    [Fact]
    public void The_fallback_still_applies_moved_and_cancelled_instances()
    {
        var broken = Ics.Event("x", "Broken", "DTSTART:20261221T100000Z", "DTEND:20261221T103000Z", "RRULE:FREQ=YEARLY;INTERVAL=100000");
        var series = Ics.Event("s", "Standup", "DTSTART:20261207T150000Z", "DTEND:20261207T151500Z", "RRULE:FREQ=WEEKLY");
        var moved = Ics.Event("s", "Standup", "DTSTART:20261221T160000Z", "DTEND:20261221T161500Z", "RECURRENCE-ID:20261221T150000Z");
        var weekly = Ics.Event("c", "Review", "DTSTART:20261208T090000Z", "DTEND:20261208T093000Z", "RRULE:FREQ=WEEKLY");
        var cancelled = Ics.Event("c", "Review", "DTSTART:20261222T090000Z", "DTEND:20261222T093000Z", "RECURRENCE-ID:20261222T090000Z", "STATUS:CANCELLED");
        var meetings = Parse(broken, series, moved, weekly, cancelled);
        Assert.Equal(["Broken 10:00", "Standup 16:00"], meetings.Select(m => $"{m.Title} {m.Start:HH:mm}"));
    }

    [Fact]
    public void A_byte_order_mark_is_fine()
    {
        var ics = "\uFEFF" + Ics.Calendar(Ics.Event("a", "BOM", "DTSTART:20261221T150000Z", "DTEND:20261221T160000Z"));
        Assert.Single(CalendarParser.Parse(ics, From, To));
    }
}
