namespace Hush.Tests.Calendar;

/// <summary>Builds small ICS files for tests, with CRLF line endings like real feeds.</summary>
internal static class Ics
{
    public static string Calendar(params string[] events) =>
        string.Join("\r\n", new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Hush tests//EN" }.Concat(events).Append("END:VCALENDAR")) + "\r\n";

    public static string Event(string uid, string summary, string start, string end, params string[] extra) =>
        string.Join("\r\n", new[] { "BEGIN:VEVENT", $"UID:{uid}", $"SUMMARY:{summary}", start, end }.Concat(extra).Append("END:VEVENT"));
}
