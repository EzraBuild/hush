using Hush.Core.Detection;

namespace Hush.Tests.Detection;

public class LiveTrackerTests
{
    private DateTimeOffset _now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    private readonly LiveTracker _tracker;

    public LiveTrackerTests()
    {
        _tracker = new LiveTracker(TimeSpan.FromSeconds(5), () => _now);
    }

    private static MicSession Mic(string key, string app, bool active, string device = "Mic A") => new(key, app, app.ToLowerInvariant() + ".exe", device + "-id", device, active);

    [Fact]
    public void Nothing_live_means_no_call()
    {
        var s = _tracker.Snapshot();
        Assert.False(s.InCall);
        Assert.Empty(s.Mic);
        Assert.Empty(s.Camera);
        Assert.Null(s.CallStartedAt);
    }

    [Fact]
    public void An_inactive_session_is_not_live()
    {
        _tracker.Upsert(Mic("s1", "Zoom", active: false));
        Assert.False(_tracker.Snapshot().InCall);
    }

    [Fact]
    public void An_active_session_starts_the_call()
    {
        _tracker.Upsert(Mic("s1", "Zoom", active: true));
        var s = _tracker.Snapshot();
        Assert.True(s.InCall);
        Assert.Equal(_now, s.CallStartedAt);
        Assert.Equal("Zoom", Assert.Single(s.Mic).Name);
        Assert.Equal("zoom.exe", s.Mic[0].Exe);
    }

    [Fact]
    public void Two_apps_at_once_are_both_listed_in_start_order()
    {
        _tracker.Upsert(Mic("s1", "Zoom", true));
        _now += TimeSpan.FromSeconds(3);
        _tracker.Upsert(Mic("s2", "Discord", true, "Mic B"));
        var s = _tracker.Snapshot();
        Assert.Equal(["Zoom", "Discord"], s.Mic.Select(a => a.Name));
        Assert.Equal(["Mic B"], s.Mic[1].Devices);
    }

    [Fact]
    public void Several_sessions_of_one_app_are_one_entry_with_all_devices()
    {
        _tracker.Upsert(Mic("s1", "Teams", true, "Mic A"));
        _now += TimeSpan.FromSeconds(1);
        _tracker.Upsert(Mic("s2", "Teams", true, "Mic B"));
        var teams = Assert.Single(_tracker.Snapshot().Mic);
        Assert.Equal(["Mic A", "Mic B"], teams.Devices);
        Assert.Equal(["Mic A-id", "Mic B-id"], teams.DeviceIds);
        Assert.Equal(new HashSet<string> { "Mic A-id", "Mic B-id" }, _tracker.Snapshot().MicDeviceIdsInUse);
        Assert.Equal(_now - TimeSpan.FromSeconds(1), teams.Since);
    }

    [Fact]
    public void The_call_survives_a_short_gap_and_keeps_its_start_time()
    {
        var start = _now;
        _tracker.Upsert(Mic("s1", "Teams", true));
        _now += TimeSpan.FromMinutes(10);
        _tracker.Upsert(Mic("s1", "Teams", false)); // Teams reopens the mic after a device switch
        _now += TimeSpan.FromSeconds(2);
        Assert.True(_tracker.Snapshot().InCall);
        _tracker.Upsert(Mic("s2", "Teams", true));
        var s = _tracker.Snapshot();
        Assert.True(s.InCall);
        Assert.Equal(start, s.CallStartedAt);
    }

    [Fact]
    public void The_call_ends_after_the_grace_and_a_new_one_starts_fresh()
    {
        _tracker.Upsert(Mic("s1", "Zoom", true));
        _now += TimeSpan.FromMinutes(1);
        _tracker.Remove("s1"); // app closed or crashed
        Assert.Equal(_now + TimeSpan.FromSeconds(5), _tracker.PendingEndAt);
        _now += TimeSpan.FromSeconds(5);
        Assert.False(_tracker.Snapshot().InCall);
        Assert.Null(_tracker.PendingEndAt);

        _now += TimeSpan.FromMinutes(1);
        _tracker.Upsert(Mic("s2", "Zoom", true));
        Assert.Equal(_now, _tracker.Snapshot().CallStartedAt);
    }

    [Fact]
    public void Camera_alone_is_a_call()
    {
        _tracker.SetCamera([new CameraUse("Edge", null, "HD Camera")]);
        var s = _tracker.Snapshot();
        Assert.True(s.InCall);
        Assert.True(s.CameraInUse);
        Assert.False(s.MicInUse);
        Assert.Equal("HD Camera", Assert.Single(Assert.Single(s.Camera).Devices));
    }

    [Fact]
    public void Camera_reports_replace_the_previous_one_but_keep_start_times()
    {
        _tracker.SetCamera([new CameraUse("Zoom", null, "Cam")]);
        var first = _now;
        _now += TimeSpan.FromSeconds(30);
        _tracker.SetCamera([new CameraUse("Zoom", null, "Cam"), new CameraUse("Teams", null, "Cam")]);
        var s = _tracker.Snapshot();
        Assert.Equal(first, s.Camera.Single(c => c.Name == "Zoom").Since);
        _tracker.SetCamera([]);
        Assert.False(_tracker.Snapshot().CameraInUse);
    }

    [Fact]
    public void Ignored_apps_neither_show_nor_start_a_call()
    {
        _tracker.SetIgnored(["Voice Helper"]);
        _tracker.Upsert(Mic("s1", "voice helper", true));
        var s = _tracker.Snapshot();
        Assert.False(s.InCall);
        Assert.Empty(s.Mic);
    }

    [Fact]
    public void Clearing_mic_sessions_on_rebuild_keeps_the_call_within_grace()
    {
        var start = _now;
        _tracker.Upsert(Mic("s1", "Zoom", true));
        _now += TimeSpan.FromSeconds(30);
        _tracker.ClearMic(); // after sleep the watcher rebuilds and reports again
        _tracker.Upsert(Mic("s1b", "Zoom", true));
        Assert.Equal(start, _tracker.Snapshot().CallStartedAt);
    }
}
