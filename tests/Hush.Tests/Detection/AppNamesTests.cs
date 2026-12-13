using Hush.Core.Detection;

namespace Hush.Tests.Detection;

public class AppNamesTests
{
    [Theory]
    [InlineData("MSTeams_8wekyb3d8bbwe", "msedgewebview2.exe", "Microsoft Edge WebView2", "Teams")]
    [InlineData("MSTeams_8wekyb3d8bbwe", "ms-teams.exe", null, "Teams")]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsApp.Root.exe", null, "WhatsApp")]
    [InlineData("com.tinyspeck.slackdesktop_8yrtsj140pw4g", "Slack.exe", null, "Slack")]
    public void Packaged_apps_are_named_by_package_even_from_a_WebView2_helper(string family, string exe, string? description, string expected)
    {
        Assert.Equal(expected, AppNames.Resolve(family, exe, description));
    }

    [Theory]
    [InlineData("Zoom.exe", "Zoom")]
    [InlineData("Discord.exe", "Discord")]
    [InlineData("chrome.exe", "Chrome")]
    [InlineData("msedge.exe", "Edge")]
    [InlineData("firefox.exe", "Firefox")]
    public void Unpackaged_apps_are_named_by_exe_whatever_their_path(string exe, string expected)
    {
        Assert.Equal(expected, AppNames.Resolve(null, exe, "Something else"));
    }

    [Fact]
    public void Unknown_packages_fall_back_to_exe_then_description()
    {
        Assert.Equal("Zoom", AppNames.Resolve("Some.Unknown_123", "Zoom.exe", null));
        Assert.Equal("Acme Meetings", AppNames.Resolve(null, "acme.exe", "  Acme Meetings "));
    }

    [Fact]
    public void Bare_exe_name_is_used_last_and_long_names_are_shortened()
    {
        Assert.Equal("recorder", AppNames.Resolve(null, "recorder.exe", ""));
        Assert.Equal("A very long product nam…", AppNames.Resolve(null, "x.exe", "A very long product name for a tool"));
    }

    [Fact]
    public void Nothing_known_gives_a_neutral_name()
    {
        Assert.Equal(AppNames.Unknown, AppNames.Resolve(null, null, null));
        Assert.Equal(AppNames.Unknown, AppNames.Resolve("", ".exe", " "));
    }

    [Theory]
    [InlineData("chrome.exe", true)]
    [InlineData("MSEDGE.EXE", true)]
    [InlineData("zoom.exe", false)]
    [InlineData(null, false)]
    public void Browsers_are_recognised(string? exe, bool expected)
    {
        Assert.Equal(expected, AppNames.IsBrowser(exe));
    }
}
