using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public class JoinLinksTests
{
    [Theory]
    [InlineData("https://us02web.zoom.us/j/81234567890?pwd=XyZ", "Zoom")]
    [InlineData("https://zoom.us/my/someroom", "Zoom")]
    [InlineData("https://agency.zoomgov.com/j/1600000000", null)] // zoomgov.com isn't zoomgov.us
    [InlineData("https://meet.google.com/abc-defg-hij", "Meet")]
    [InlineData("https://meet.google.com/abc-defg-hij?authuser=1", "Meet")]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0", "Teams")]
    [InlineData("https://teams.live.com/meet/9876543210", "Teams")]
    [InlineData("https://example.com/meeting", null)]
    public void Recognises_providers(string url, string? provider)
    {
        Assert.Equal(provider, JoinLinks.Find(url)?.Provider);
    }

    [Fact]
    public void Trims_punctuation_around_links_in_prose()
    {
        Assert.Equal("https://meet.google.com/abc-defg-hij", JoinLinks.Find("Join here (https://meet.google.com/abc-defg-hij).")?.Url);
    }

    [Fact]
    public void Earlier_fields_win_and_blank_fields_are_skipped()
    {
        var link = JoinLinks.Find(null, "  ", "https://zoom.us/j/1", "https://meet.google.com/abc-defg-hij");
        Assert.Equal("Zoom", link?.Provider);
    }

    [Fact]
    public void Nothing_found_is_null()
    {
        Assert.Null(JoinLinks.Find("Room 4B", null, "Bring snacks"));
    }
}
