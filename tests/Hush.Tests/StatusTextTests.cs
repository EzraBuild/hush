using Hush.Core.Detection;
using Hush.Core.Presentation;

namespace Hush.Tests;

public class StatusTextTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static AppUse App(string name) => new(name, null, ["Mic"], T0);

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "Zoom" }, "Zoom")]
    [InlineData(new[] { "Zoom", "Chrome" }, "Zoom and Chrome")]
    [InlineData(new[] { "Zoom", "Chrome", "Teams" }, "Zoom, Chrome and Teams")]
    public void Joins_names_like_a_person_would(string[] names, string expected)
    {
        Assert.Equal(expected, StatusText.JoinNames(names));
    }

    [Theory]
    [InlineData(30, "under a minute")]
    [InlineData(60 * 12 + 5, "12 min")]
    [InlineData(3600 + 60 * 5, "1 h 05 min")]
    public void Durations_read_naturally(int seconds, string expected)
    {
        Assert.Equal(expected, StatusText.Duration(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    [InlineData(-5, "0:00")]
    public void Clock_format(int seconds, string expected)
    {
        Assert.Equal(expected, StatusText.Clock(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void No_call()
    {
        Assert.Equal("No call", StatusText.Describe(LiveSnapshot.Empty, a => a.Name, T0));
    }

    [Fact]
    public void Mic_and_camera_with_duration_and_display_names()
    {
        var s = new LiveSnapshot([App("Chrome"), App("Zoom")], [App("Zoom")], true, T0);
        var text = StatusText.Describe(s, a => a.Name == "Chrome" ? "Meet in Chrome" : a.Name, T0.AddMinutes(12));
        Assert.Equal("Mic: Meet in Chrome and Zoom · Camera: Zoom · 12 min", text);
    }

    [Fact]
    public void Call_in_its_grace_period_says_so()
    {
        var s = new LiveSnapshot([], [], true, T0);
        Assert.Equal("Call ending · under a minute", StatusText.Describe(s, a => a.Name, T0.AddSeconds(10)));
    }
}
