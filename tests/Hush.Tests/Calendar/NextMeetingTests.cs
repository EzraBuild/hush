using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public class NextMeetingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 13, 55, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static Meeting At(string title, int minutesFromNow, int length = 30) =>
        new(title, Now.AddMinutes(minutesFromNow), Now.AddMinutes(minutesFromNow + length), null);

    [Fact]
    public void Picks_the_soonest_upcoming()
    {
        Assert.Equal("A", NextMeeting.Pick([At("A", 5), At("B", 60)], Now)?.Title);
    }

    [Fact]
    public void A_meeting_that_started_a_few_minutes_ago_still_counts()
    {
        Assert.Equal("Late", NextMeeting.Pick([At("Late", -8), At("Later", 30)], Now)?.Title);
    }

    [Fact]
    public void A_meeting_well_under_way_is_skipped_for_the_next_one()
    {
        Assert.Equal("Next", NextMeeting.Pick([At("Long", -20, 60), At("Next", 30)], Now)?.Title);
    }

    [Fact]
    public void The_next_online_meeting_skips_blocks_without_a_link()
    {
        // Review finding: "Focus time" sorted first and hid the standup's Join.
        var focus = new Meeting("Focus time", Now.AddMinutes(5), Now.AddHours(2), null);
        var standup = new Meeting("Zoom standup", Now.AddMinutes(5), Now.AddMinutes(20), new JoinLink("Zoom", "https://zoom.us/j/1"));
        Assert.Equal("Focus time", NextMeeting.Pick([focus, standup], Now)?.Title);
        Assert.Equal("Zoom standup", NextMeeting.PickOnline([focus, standup], Now)?.Title);
        Assert.Null(NextMeeting.PickOnline([focus], Now));
    }

    [Fact]
    public void Nothing_beyond_twelve_hours_and_nothing_finished()
    {
        Assert.Null(NextMeeting.Pick([At("Done", -60), At("Tomorrow evening", 60 * 13)], Now));
        Assert.Null(NextMeeting.Pick([], Now));
    }

    [Theory]
    [InlineData(0, "now")]
    [InlineData(-3, "now")]
    [InlineData(5, "in 5 min")]
    [InlineData(59, "in 59 min")]
    [InlineData(95, "at 15:30")]
    [InlineData(60 * 11, "tomorrow at 00:55")]
    public void Says_when_in_plain_words(int minutes, string expected)
    {
        Assert.Equal(expected, NextMeeting.When(At("X", minutes), Now, Utc));
    }

    [Fact]
    public void Rounds_partial_minutes_up_so_it_never_says_in_0_min()
    {
        var m = new Meeting("X", Now.AddSeconds(20), Now.AddMinutes(30), null);
        Assert.Equal("in 1 min", NextMeeting.When(m, Now, Utc));
    }

    [Fact]
    public void Describe_reads_like_a_sentence()
    {
        Assert.Equal("Design sync in 5 min", NextMeeting.Describe(At("Design sync", 5), Now, Utc));
    }
}
