using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Hush.App.Native;
using Hush.Core;
using Hush.Core.Audio;
using Hush.Core.Detection;
using Hush.Core.Diagnostics;
using Hush.Core.Presentation;
using Microsoft.Win32;

namespace Hush.App;

public partial class App : Application
{
    private SingleInstance? _instance;
    private AudioThread? _audio;
    private DetectionService? _detection;
    private TrayIcon? _tray;
    private LiveSnapshot _live = LiveSnapshot.Empty;
    private readonly Dictionary<string, string?> _meetingByExe = new(StringComparer.OrdinalIgnoreCase);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A 320x40 bar doesn't need the GPU, and software rendering saves ~65 MB (docs/spikes/03-bar.md).
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        _instance = SingleInstance.TryClaim(() => Dispatcher.BeginInvoke(OnSecondLaunch));
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI error", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Unhandled error", args.ExceptionObject as Exception);

        Log.Info($"{AppInfo.Name} {AppInfo.Version} starting");
        _audio = new AudioThread();
        _detection = new DetectionService(_audio);
        _tray = new TrayIcon(BuildMenu, OnTrayActivate);
        _detection.Changed += snapshot => Dispatcher.BeginInvoke(() => OnLiveChanged(snapshot));
        _detection.Start();

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        OnLiveChanged(LiveSnapshot.Empty);
    }

    private void OnLiveChanged(LiveSnapshot snapshot)
    {
        _live = snapshot;
        RefreshMeetingHints();
        var glyph = snapshot.InCall ? TrayGlyph.Live : TrayGlyph.Idle;
        _tray?.Update(glyph, $"Hush · {StatusText.Describe(snapshot, DisplayName, DateTimeOffset.Now)}");
    }

    /// <summary>"Meet in Chrome" when a browser's visible tab is a meeting, else the app's own name.</summary>
    private string DisplayName(AppUse app) =>
        app.Exe is not null && _meetingByExe.TryGetValue(app.Exe, out var meeting) && meeting is not null
            ? $"{meeting} in {app.Name}"
            : app.Name;

    private void RefreshMeetingHints()
    {
        _meetingByExe.Clear();
        foreach (var app in _live.Mic.Concat(_live.Camera))
        {
            if (app.Exe is not null && AppNames.IsBrowser(app.Exe) && !_meetingByExe.ContainsKey(app.Exe))
            {
                _meetingByExe[app.Exe] = BrowserTabs.MeetingIn(app.Exe);
            }
        }
    }

    private IReadOnlyList<TrayMenuItem> BuildMenu()
    {
        RefreshMeetingHints();
        return
        [
            new TrayMenuItem(StatusText.Describe(_live, DisplayName, DateTimeOffset.Now), Enabled: false),
            TrayMenuItem.Line,
            new TrayMenuItem("Open log folder", () => OpenFolder(Log.Folder)),
            TrayMenuItem.Line,
            new TrayMenuItem("Quit Hush", Quit),
        ];
    }

    private void OnTrayActivate()
    {
        // The bar arrives in issue #7; until then, show the status as a notification.
        _tray?.Notify("Hush", StatusText.Describe(_live, DisplayName, DateTimeOffset.Now));
    }

    private void OnSecondLaunch() => _tray?.Notify("Hush is already running", "Find it in the notification area.");

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Log.Info("Resumed from sleep: watching devices again");
            _detection?.Rebuild();
        }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't open the log folder", ex);
        }
    }

    private void Quit()
    {
        Log.Info("Quit from tray");
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _tray?.Dispose();
        _detection?.Dispose();
        _audio?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
