using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Hush.App.Native;
using Hush.Core;
using Hush.Core.Audio;
using Hush.Core.Detection;
using Hush.Core.Diagnostics;
using Hush.Core.Mute;
using Hush.Core.Presentation;
using Microsoft.Win32;

namespace Hush.App;

public partial class App : Application
{
    private readonly Dictionary<string, string?> _meetingByExe = new(StringComparer.OrdinalIgnoreCase);
    private SingleInstance? _instance;
    private AudioThread? _audio;
    private DetectionService? _detection;
    private MuteService? _mute;
    private HotkeyManager? _hotkeys;
    private PushToTalkHook? _pushToTalk;
    private TrayIcon? _tray;
    private LiveSnapshot _live = LiveSnapshot.Empty;
    private MuteView _mic = new(MicStatus.NoMic, null, new MuteSettings(), []);
    private Hotkey? _toggleKey;
    private bool _sendAppShortcut;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A small bar doesn't need the GPU, and software rendering saves ~65 MB (docs/spikes/03-bar.md).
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
        var settings = new MuteSettings();
        _audio = new AudioThread();
        _detection = new DetectionService(_audio);
        _mute = new MuteService(_audio, settings);
        _tray = new TrayIcon(BuildMenu, OnTrayActivate);

        _detection.Changed += snapshot =>
        {
            _mute.SetInUse(snapshot.MicDeviceIdsInUse);
            Dispatcher.BeginInvoke(() => OnLiveChanged(snapshot));
        };
        _mute.Changed += view => Dispatcher.BeginInvoke(() => OnMicChanged(view));
        _mute.Notice += notice => Dispatcher.BeginInvoke(() => OnMuteNotice(notice));
        _mute.Applied += ms => Log.Info($"Key to mute applied: {ms:F1} ms");

        _detection.Start();
        _mute.Start();
        RegisterKeys(Hotkey.DefaultToggle, settings);

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        UpdateTray();
    }

    private void RegisterKeys(Hotkey wanted, MuteSettings settings)
    {
        _hotkeys ??= new HotkeyManager();
        var problem = _hotkeys.RegisterToggle(wanted, OnTogglePressed);
        if (problem is null)
        {
            _toggleKey = wanted;
            Log.Info($"Mute key: {wanted}");
        }
        else
        {
            Log.Warn(problem);
            var free = _hotkeys.SuggestFree(wanted);
            if (free is not null && _hotkeys.RegisterToggle(free, OnTogglePressed) is null)
            {
                _toggleKey = free;
                Log.Info($"Mute key fell back to {free}");
                _tray?.Notify($"Mute key is {free}", $"{wanted} is used by another app, so Hush uses {free}. You can change it in Settings.");
            }
            else
            {
                _toggleKey = null;
                Log.Warn("No free mute key: mute from the tray menu");
                _tray?.Notify("No mute key", $"{wanted} is used by another app and no alternative is free. Mute from this icon's menu.");
            }
        }

        _pushToTalk?.Dispose();
        _pushToTalk = null;
        if (settings.Mode != MuteMode.Toggle)
        {
            _pushToTalk = new PushToTalkHook(Hotkey.DefaultPushToTalk, t => _mute?.KeyDown(t), t => _mute?.KeyUp(t));
        }
    }

    private void OnTogglePressed(long pressedAt)
    {
        _mute?.Toggle(pressedAt);
        if (_sendAppShortcut)
        {
            _ = AppShortcuts.PressAsync();
        }
    }

    private void OnLiveChanged(LiveSnapshot snapshot)
    {
        _live = snapshot;
        RefreshMeetingHints();
        UpdateTray();
    }

    private void OnMicChanged(MuteView view)
    {
        _mic = view;
        UpdateTray();
    }

    private void OnMuteNotice(MuteNotice notice)
    {
        switch (notice)
        {
            case MuteNotice.ReMuted:
                _tray?.Notify("Hush kept you muted", $"Something unmuted your mic, so Hush muted it again. Press {_toggleKey?.ToString() ?? "the mute key"} to talk.");
                break;
            case MuteNotice.UnmutedElsewhere:
                _tray?.Notify("You're live", "Your mic was unmuted outside Hush.");
                break;
        }
    }

    private void UpdateTray()
    {
        var glyph = _mic.Status switch
        {
            MicStatus.Muted => TrayGlyph.Muted,
            MicStatus.Live when _live.InCall => TrayGlyph.Live,
            _ => TrayGlyph.Idle,
        };
        _tray?.Update(glyph, $"Hush · {MicLine()} · {StatusText.Describe(_live, DisplayName, DateTimeOffset.Now)}");
    }

    private string MicLine() => _mic.Status switch
    {
        MicStatus.NoMic => "No microphone",
        MicStatus.Muted => "Muted",
        _ => "Live",
    };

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
        var key = _toggleKey is null ? string.Empty : $"\t{_toggleKey}";
        var muteItem = _mic.Status switch
        {
            MicStatus.NoMic => new TrayMenuItem("No microphone found", Enabled: false),
            MicStatus.Muted => new TrayMenuItem($"Unmute microphone{key}", () => _mute?.SetMuted(false)),
            _ => new TrayMenuItem($"Mute microphone{key}", () => _mute?.SetMuted(true)),
        };
        return
        [
            new TrayMenuItem($"{MicLine()} · {StatusText.Describe(_live, DisplayName, DateTimeOffset.Now)}", Enabled: false),
            muteItem,
            new TrayMenuItem("Also press the app's own mute key (experimental)", () => _sendAppShortcut = !_sendAppShortcut, Checked: _sendAppShortcut),
            TrayMenuItem.Line,
            new TrayMenuItem("Open log folder", () => OpenFolder(Log.Folder)),
            TrayMenuItem.Line,
            new TrayMenuItem("Quit Hush", Quit),
        ];
    }

    private void OnTrayActivate()
    {
        // The bar arrives in issue #7; until then, show the status as a notification.
        _tray?.Notify($"Hush · {MicLine()}", StatusText.Describe(_live, DisplayName, DateTimeOffset.Now));
    }

    private void OnSecondLaunch() => _tray?.Notify("Hush is already running", "Find it in the notification area.");

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Log.Info("Resumed from sleep: watching devices again");
            _detection?.Rebuild();
            _mute?.Rebuild();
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
        _pushToTalk?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _mute?.Dispose();
        _detection?.Dispose();
        _audio?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
