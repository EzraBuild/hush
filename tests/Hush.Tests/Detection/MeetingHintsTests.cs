using Hush.Core.Detection;

namespace Hush.Tests.Detection;

public class MeetingHintsTests
{
    [Theory]
    [InlineData("Meet - abc-defg-hij - Google Chrome", "Meet")]
    [InlineData("Meet – abc-defg-hij and 2 more pages - Personal - Microsoft Edge", "Meet")]
    [InlineData("Design sync | Microsoft Teams - Google Chrome", "Teams")]
    [InlineData("Zoom Meeting - Google Chrome", "Zoom")]
    [InlineData("Zoom Workplace - Microsoft Edge", "Zoom")]
    public void Recognises_meeting_tabs(string title, string expected)
    {
        Assert.Equal(expected, MeetingHints.FromWindowTitles([title]));
    }

    [Fact]
    public void Ignores_ordinary_tabs_and_empty_titles()
    {
        Assert.Null(MeetingHints.FromWindowTitles(["", "   ", "Inbox - Gmail - Google Chrome", "Meeting notes - Google Docs"]));
    }

    [Fact]
    public void First_match_across_windows_wins()
    {
        Assert.Equal("Meet", MeetingHints.FromWindowTitles(["Inbox - Gmail", "Meet - xyz - Google Chrome", "Zoom"]));
    }
}
