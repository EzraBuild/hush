using Hush.Core.Security;

namespace Hush.Tests.Calendar;

public class SecretsTests
{
    [Fact]
    public void Round_trips_and_does_not_store_plain_text()
    {
        const string link = "https://calendar.google.com/calendar/ical/me/private-secret123/basic.ics";
        var sealedBytes = Secrets.Protect(link);
        Assert.DoesNotContain("private-secret123", System.Text.Encoding.UTF8.GetString(sealedBytes));
        Assert.Equal(link, Secrets.Unprotect(sealedBytes));
    }

    [Fact]
    public void Damaged_data_gives_null_not_an_exception()
    {
        var sealedBytes = Secrets.Protect("hello");
        sealedBytes[^5] ^= 0xFF;
        Assert.Null(Secrets.Unprotect(sealedBytes));
        Assert.Null(Secrets.Unprotect([1, 2, 3]));
    }
}
