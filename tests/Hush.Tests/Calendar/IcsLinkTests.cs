using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public class IcsLinkTests
{
    [Theory]
    [InlineData("https://calendar.google.com/calendar/ical/x%40group/private-abc/basic.ics", "https://calendar.google.com/calendar/ical/x%40group/private-abc/basic.ics")]
    [InlineData("  webcal://outlook.office365.com/owa/calendar/abc/calendar.ics ", "https://outlook.office365.com/owa/calendar/abc/calendar.ics")]
    [InlineData("\"https://example.com/cal.ics\"", "https://example.com/cal.ics")]
    public void Accepts_and_normalises_calendar_links(string pasted, string expected)
    {
        var (url, error) = IcsLink.Normalize(pasted);
        Assert.Null(error);
        Assert.Equal(expected, url?.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("calendar.ics")]
    [InlineData("ftp://example.com/cal.ics")]
    [InlineData("https://calendar.google.com/calendar/embed?src=abc")]
    [InlineData("http://calendar.example.com/private-abc/basic.ics")] // a secret link must not travel unencrypted
    public void Refuses_with_a_plain_reason(string? pasted)
    {
        var (url, error) = IcsLink.Normalize(pasted);
        Assert.Null(url);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
