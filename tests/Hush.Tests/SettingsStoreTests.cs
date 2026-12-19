using Hush.Core.Mute;
using Hush.Core.Settings;

namespace Hush.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hush-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Missing_file_gives_defaults_without_complaint()
    {
        var store = new SettingsStore(_folder);
        var s = store.Load();
        Assert.Equal(new AppSettings().MuteKey, s.MuteKey);
        Assert.Null(store.LoadProblem);
    }

    [Fact]
    public void Round_trips_every_field()
    {
        var store = new SettingsStore(_folder);
        var saved = new AppSettings
        {
            MuteKey = "Pause",
            Mode = MuteMode.PushToTalk,
            Target = MuteTarget.DefaultMic,
            KeepMuted = false,
            Theme = ThemeChoice.Light,
            ClickThrough = true,
            Placement = new BarPlacement(@"\\.\DISPLAY2", 0.25, 1),
            IgnoredApps = ["OBS"],
        };
        Assert.True(store.Save(saved));
        var loaded = store.Load();
        Assert.Equal(saved with { IgnoredApps = loaded.IgnoredApps }, loaded);
        Assert.Equal(["OBS"], loaded.IgnoredApps);
        Assert.Contains("\"PushToTalk\"", File.ReadAllText(Path.Combine(_folder, "settings.json")));
    }

    [Fact]
    public void Corrupt_file_falls_back_says_why_and_keeps_the_old_file()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ not json");
        var store = new SettingsStore(_folder);
        var s = store.Load();
        Assert.Equal(new AppSettings().Mode, s.Mode);
        Assert.NotNull(store.LoadProblem);
        Assert.True(File.Exists(Path.Combine(_folder, "settings.bad.json")));
    }

    [Fact]
    public void Unknown_fields_are_ignored_and_missing_ones_default()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ \"Sounds\": false, \"FutureThing\": 3 }");
        var s = new SettingsStore(_folder).Load();
        Assert.False(s.Sounds);
        Assert.True(s.KeepMuted);
    }
}
