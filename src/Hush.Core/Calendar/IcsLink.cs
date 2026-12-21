namespace Hush.Core.Calendar;

/// <summary>Checks a pasted calendar link before it's used. Never logs or shows the link itself.</summary>
public static class IcsLink
{
    /// <summary>Returns the link to fetch (webcal becomes https), or an error in plain words.</summary>
    public static (Uri? Url, string? Error) Normalize(string? pasted)
    {
        var text = pasted?.Trim().Trim('"', '\'', '<', '>');
        if (string.IsNullOrEmpty(text))
        {
            return (null, "Paste your calendar's private iCal link first.");
        }

        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text["webcal://".Length..];
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            return (null, "That doesn't look like a web link. It should start with https:// or webcal://.");
        }

        if (url.Scheme == Uri.UriSchemeHttp)
        {
            // A private calendar link is a secret; over http it (and the whole calendar) would travel unencrypted.
            return (null, "Use the https:// version of the link. Over http your private link would be sent unencrypted.");
        }

        if (url.Host.EndsWith("calendar.google.com", StringComparison.OrdinalIgnoreCase) && url.AbsolutePath.Contains("/embed", StringComparison.OrdinalIgnoreCase))
        {
            return (null, "That's Google's embed link. Use the \"Secret address in iCal format\" instead.");
        }

        return (url, null);
    }
}
