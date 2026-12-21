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

public class JoinLinkSafetyTests
{
    [Theory]
    [InlineData("https://us02web.zoom.us/j/81234567890?pwd=x", true)]
    [InlineData("https://meet.google.com/abc-defg-hij", true)]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3a", true)]
    [InlineData("https://teams.live.com/meet/123", true)]
    [InlineData("http://meet.google.com/abc-defg-hij", false)] // not https
    [InlineData("https://meet.google.com.evil.example/abc", false)] // look-alike host
    [InlineData("https://evilzoom.us/j/1", false)] // not a subdomain
    [InlineData("https://user@meet.google.com/abc-defg-hij", false)] // credentials in the URL
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("not a url", false)]
    [InlineData(null, false)]
    public void Only_https_links_on_known_meeting_hosts_are_opened(string? url, bool safe)
    {
        Assert.Equal(safe, JoinLinks.IsSafeToOpen(url));
    }

    [Fact]
    public void Every_link_the_finder_returns_is_safe_to_open()
    {
        foreach (var text in new[] { "https://acme.zoom.us/j/1?pwd=a", "https://meet.google.com/abc-defg-hij", "https://teams.microsoft.com/l/meetup-join/x", "https://teams.live.com/meet/9" })
        {
            var link = JoinLinks.Find(text);
            Assert.NotNull(link);
            Assert.True(JoinLinks.IsSafeToOpen(link.Url), link.Url);
        }
    }
}
