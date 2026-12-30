using Hush.Core.Presentation;

namespace Hush.Tests.Presentation;

public class BarGeometryTests
{
    private static readonly ScreenRect Work = new(0, 0, 1920, 1040);

    [Fact]
    public void Near_the_top_centre_snaps_to_it()
    {
        var (x, y) = BarGeometry.Snap(800 + 10, 20, 300, 36, Work);
        Assert.Equal((1920 - 300) / 2.0, x);
        Assert.Equal(BarGeometry.Margin, y);
    }

    [Fact]
    public void Near_an_edge_snaps_flush_with_the_margin()
    {
        Assert.Equal((8.0, 8.0), BarGeometry.Snap(20, 15, 300, 36, Work));
        Assert.Equal((1920 - 300 - 8.0, 1040 - 36 - 8.0), BarGeometry.Snap(1600, 990, 300, 36, Work));
    }

    [Fact]
    public void Far_from_edges_stays_put()
    {
        Assert.Equal((500.0, 400.0), BarGeometry.Snap(500, 400, 300, 36, Work));
    }

    [Fact]
    public void Off_screen_is_pulled_back_inside()
    {
        Assert.Equal((8.0, 8.0), BarGeometry.Snap(-500, -200, 300, 36, Work));
    }

    [Fact]
    public void Works_on_a_monitor_left_of_the_primary()
    {
        var left = new ScreenRect(-1280, 0, 1280, 984);
        var (x, _) = BarGeometry.Snap(-1270, 300, 300, 36, left);
        Assert.Equal(-1272, x);
    }

    [Fact]
    public void Fractions_round_trip_and_survive_a_resolution_change()
    {
        var (fx, fy) = BarGeometry.ToFraction(1612, 8, 300, 36, Work); // right edge, top
        Assert.Equal(1, fx, 3);
        Assert.Equal(0, fy, 3);
        var small = new ScreenRect(0, 0, 1366, 728);
        Assert.Equal((1366 - 300 - 8.0, 8.0), BarGeometry.FromFraction(fx, fy, 300, 36, small));
    }
}

public class FullscreenRuleTests
{
    private static readonly ScreenRect Monitor = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Windows_busy_or_presentation_states_count(int state)
    {
        Assert.True(FullscreenRule.IsFullscreen(state, new ScreenRect(0, 0, 10, 10), Monitor, false, "x", false));
    }

    [Fact]
    public void A_borderless_window_covering_the_monitor_is_fullscreen()
    {
        Assert.True(FullscreenRule.IsFullscreen(5, Monitor, Monitor, false, "Chrome_WidgetWin_1", false));
    }

    [Fact]
    public void A_maximized_window_with_an_auto_hiding_taskbar_is_not()
    {
        Assert.False(FullscreenRule.IsFullscreen(5, new ScreenRect(-8, -8, 1936, 1096), Monitor, true, "CASCADIA_HOSTING_WINDOW_CLASS", false));
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    public void The_desktop_and_taskbar_are_not(string cls)
    {
        Assert.False(FullscreenRule.IsFullscreen(5, Monitor, Monitor, false, cls, false));
    }

    // Seen in real use: switching windows hid the bar for a second (issue #49).
    [Theory]
    [InlineData("XamlExplorerHostIslandWindow")] // Windows 11
    [InlineData("MultitaskingViewFrame")] // Windows 10
    public void Alt_tab_and_task_view_are_not(string cls)
    {
        Assert.False(FullscreenRule.IsFullscreen(5, Monitor, Monitor, false, cls, false));
    }

    [Fact]
    public void Hush_itself_is_not_and_a_normal_window_is_not()
    {
        Assert.False(FullscreenRule.IsFullscreen(5, Monitor, Monitor, false, "HwndWrapper", true));
        Assert.False(FullscreenRule.IsFullscreen(5, new ScreenRect(100, 100, 800, 600), Monitor, false, "Notepad", false));
    }
}
