using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public class MeetingReminderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 14, 0, 0, TimeSpan.Zero);
    private static readonly JoinLink Meet = new("Meet", "https://meet.google.com/abc-defg-hij");

    private static Meeting Online(string title = "Design sync") => new(title, Start, Start.AddMinutes(30), Meet);

    [Fact]
    public void Fires_once_in_the_minute_before()
    {
        var r = new MeetingReminder();
        Assert.Null(r.Due(Online(), Start.AddSeconds(-90))); // too early
        Assert.NotNull(r.Due(Online(), Start.AddSeconds(-60)));
        Assert.Null(r.Due(Online(), Start.AddSeconds(-30))); // already reminded
        Assert.Null(r.Due(Online(), Start));
    }

    [Fact]
    public void A_30_second_tick_always_lands_between_45_and_75_seconds_early()
    {
        for (var phase = 0; phase < 30; phase++)
        {
            var r = new MeetingReminder();
            var fired = Enumerable.Range(0, 20).Select(i => Start.AddSeconds(-300 + phase + (i * 30))).FirstOrDefault(t => r.Due(Online(), t) is not null);
            Assert.InRange((Start - fired).TotalSeconds, 45, 75);
        }
    }

    [Fact]
    public void Starting_hush_just_after_the_meeting_began_still_reminds_but_not_a_minute_later()
    {
        Assert.NotNull(new MeetingReminder().Due(Online(), Start.AddSeconds(20)));
        Assert.Null(new MeetingReminder().Due(Online(), Start.AddMinutes(1)));
    }

    [Fact]
    public void Meetings_without_a_join_link_get_no_reminder()
    {
        Assert.Null(new MeetingReminder().Due(new Meeting("Lunch", Start, Start.AddHours(1), null), Start.AddSeconds(-60)));
        Assert.Null(new MeetingReminder().Due((Meeting?)null, Start));
    }

    [Fact]
    public void An_overlapping_block_without_a_link_does_not_hide_the_online_meeting()
    {
        var focus = new Meeting("Focus time", Start, Start.AddHours(2), null);
        var earlier = new Meeting("Earlier call", Start.AddMinutes(-5), Start.AddMinutes(25), Meet);
        var r = new MeetingReminder();
        Assert.Equal("Design sync", r.Due([focus, Online()], Start.AddSeconds(-60))?.Title);
        Assert.Null(r.Due([earlier], Start)); // started 5 min ago: too late for a reminder
    }

    [Fact]
    public void Each_occurrence_of_a_series_is_reminded()
    {
        var r = new MeetingReminder();
        var monday = Online("Standup");
        var tuesday = monday with { Start = monday.Start.AddDays(1), End = monday.End.AddDays(1) };
        Assert.NotNull(r.Due(monday, monday.Start.AddSeconds(-60)));
        Assert.NotNull(r.Due(tuesday, tuesday.Start.AddSeconds(-60)));
    }
}
