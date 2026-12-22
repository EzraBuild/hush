using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hush.Core.Detection;
using Hush.Core.Mute;
using Hush.Core.Presentation;
using Hush.Core.Settings;

namespace Hush.App.Bar;

/// <summary>
/// Renders the real bar control in each state to PNG (Hush.exe --render-bar folder), for docs/screenshots
/// and the landing page. Same XAML as the live bar, so screenshots never drift from the product.
/// </summary>
internal static class BarRenderer
{
    public static void RenderAll(string folder)
    {
        Directory.CreateDirectory(folder);
        var t0 = DateTimeOffset.Now;
        AppUse App(string name, int startedSecondsAgo = 754) => new(name, null, ["Mic"], t0.AddSeconds(-startedSecondsAgo));
        LiveSnapshot Call(AppUse[] mic, AppUse[] cam, int seconds) => new(mic, cam, true, t0.AddSeconds(-seconds));

        var states = new (string Name, LiveSnapshot Live, MicStatus Mic, bool Lenso, float Level, string? Meeting)[]
        {
            ("next-meeting", LiveSnapshot.Empty, MicStatus.Live, false, 0f, "Design sync · in 2 min"),
            ("live-zoom-camera", Call([App("Zoom")], [App("Zoom")], 754), MicStatus.Live, false, 0.12f, null),
            ("muted-meet-discord", Call([App("Meet in Chrome"), App("Discord")], [], 187), MicStatus.Muted, false, 0f, null),
            ("live-teams-lenso", Call([App("Teams")], [App("Teams")], 2469), MicStatus.Live, true, 0.3f, null),
            ("live-mic-only", Call([App("Slack")], [], 65), MicStatus.Live, false, 0.04f, null),
            ("no-mic", Call([], [App("Edge")], 20), MicStatus.NoMic, false, 0f, null),
        };

        foreach (var light in new[] { false, true })
        {
            foreach (var s in states)
            {
                var view = new BarView();
                view.ApplyTheme(light);
                var state = BarState.Compute(s.Live, s.Mic, a => a.Name, t0, s.Lenso, s.Meeting, canJoin: s.Meeting is not null);
                view.Render(state, "Ctrl+Alt+Shift+M");
                view.SetLevel(s.Level);
                Save(view, Path.Combine(folder, $"bar-{s.Name}-{(light ? "light" : "dark")}.png"));
            }
        }
    }

    /// <summary>The real Settings window content, both themes, for docs.</summary>
    public static void RenderSettings(string folder, ResourceDictionary appResources)
    {
        Directory.CreateDirectory(folder);
        foreach (var light in new[] { false, true })
        {
            Hush.App.Theme.Apply(appResources, light);
            var window = new Hush.App.Settings.SettingsWindow(new AppSettings(), Hush.Core.AppInfo.Version, change => change(new AppSettings()), _ => (null, null), () => Hush.Core.Mute.Hotkey.DefaultToggle, () => { }, _ => Task.FromResult((false, string.Empty)), () => { });
            window.ShowCalendar(Hush.Core.Calendar.CalendarState.Disconnected, hasLink: false);
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            var host = new System.Windows.Controls.Border { Background = (Brush)appResources["Bg"], Width = 600, Child = content };
            host.Resources.MergedDictionaries.Add(appResources);
            if (content is System.Windows.Controls.DockPanel dock && dock.Children[1] is System.Windows.Controls.ScrollViewer scroll)
            {
                scroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            }

            Save(host, Path.Combine(folder, $"settings-{(light ? "light" : "dark")}.png"));
            window.Close();
        }
    }

    private static void Save(FrameworkElement view, string path)
    {
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        view.UpdateLayout();
        const double scale = 2; // crisp at 200%
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale), (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
