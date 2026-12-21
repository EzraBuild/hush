using Hush.Core.Detection;
using Hush.Core.Mute;
using Hush.Core.Presentation;

namespace Hush.Tests.Presentation;

public class BarStateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static AppUse App(string name) => new(name, null, ["Mic"], T0);

    [Fact]
    public void Live_in_zoom_with_camera_and_timer()
    {
        var live = new LiveSnapshot([App("Zoom")], [App("Zoom")], true, T0);
        var s = BarState.Compute(live, MicStatus.Live, a => a.Name, T0.AddSeconds(754));
        Assert.Equal(BarTone.Live, s.Tone);
        Assert.Equal("LIVE", s.Status);
        Assert.Equal("Zoom", s.Apps);
        Assert.True(s.CameraOn);
        Assert.Equal("CAM", s.CameraLabel);
        Assert.Equal("12:34", s.Timer);
        Assert.Equal("You're live. Zoom is using your mic. Camera on in Zoom. call 12 min.", s.Spoken);
    }

    [Fact]
    public void Muted_with_two_apps()
    {
        var live = new LiveSnapshot([App("Chrome"), App("Discord")], [], true, T0);
        var s = BarState.Compute(live, MicStatus.Muted, a => a.Name == "Chrome" ? "Meet in Chrome" : a.Name, T0);
        Assert.Equal("MUTED", s.Status);
        Assert.Equal("Meet in Chrome and Discord", s.Apps);
        Assert.False(s.CameraOn);
        Assert.StartsWith("You're muted. Meet in Chrome and Discord are using your mic.", s.Spoken);
    }

    [Fact]
    public void Camera_only_names_the_camera_app_and_lenso_is_labelled()
    {
        var live = new LiveSnapshot([], [App("Teams")], true, T0);
        var s = BarState.Compute(live, MicStatus.Live, a => a.Name, T0, lensoLive: true);
        Assert.Equal("Teams", s.Apps);
        Assert.Equal("LENSO", s.CameraLabel);
        Assert.Contains("lenso camera on", s.Spoken);
    }

    [Fact]
    public void No_mic_and_no_call()
    {
        var s = BarState.Compute(LiveSnapshot.Empty, MicStatus.NoMic, a => a.Name, T0);
        Assert.False(s.InCall);
        Assert.Equal(BarTone.NoMic, s.Tone);
        Assert.Equal("NO MIC", s.Status);
        Assert.Equal("No call", s.Apps);
        Assert.Equal(string.Empty, s.Timer);
    }

    [Fact]
    public void Upcoming_meeting_is_shown_and_spoken_with_join()
    {
        var s = BarState.Compute(LiveSnapshot.Empty, MicStatus.Live, a => a.Name, T0, meeting: "Design sync · in 2 min", canJoin: true);
        Assert.Equal("Design sync · in 2 min", s.Meeting);
        Assert.True(s.CanJoin);
        Assert.Equal(string.Empty, s.Apps); // no "No call" next to the meeting
        Assert.EndsWith("Next meeting: Design sync · in 2 min.", s.Spoken);
    }

    [Fact]
    public void No_meeting_means_no_join()
    {
        var s = BarState.Compute(LiveSnapshot.Empty, MicStatus.Live, a => a.Name, T0, canJoin: true);
        Assert.Null(s.Meeting);
        Assert.False(s.CanJoin);
    }

    [Fact]
    public void Grace_period_says_the_call_is_ending()
    {
        var s = BarState.Compute(new LiveSnapshot([], [], true, T0), MicStatus.Live, a => a.Name, T0.AddSeconds(3));
        Assert.Equal("Call ending", s.Apps);
        Assert.Equal("0:03", s.Timer);
    }
}
