using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Hush.App.Bar;
using Hush.App.Feedback;
using Hush.App.Native;
using Hush.App.Settings;
using Hush.App.Update;
using Hush.Core;
using Hush.Core.Audio;
using Hush.Core.Calendar;
using Hush.Core.Detection;
using Hush.Core.Diagnostics;
using Hush.Core.Lenso;
using Hush.Core.Mute;
using Hush.Core.Presentation;
using Hush.Core.Settings;
using Microsoft.Win32;

namespace Hush.App;

public partial class App : Application
{
    private readonly Dictionary<string, string?> _meetingByExe = new(StringComparer.OrdinalIgnoreCase);
    private readonly SettingsStore _store = new();
    private readonly StartupRegistration _startup = new();
    private readonly CameraBorder _cameraBorder = new();
    private SingleInstance? _instance;
    private AudioThread? _audio;
    private DetectionService? _detection;
    private MuteService? _mute;
    private HotkeyManager? _hotkeys;
    private PushToTalkHook? _pushToTalk;
    private TrayIcon? _tray;
    private BarController? _bar;
    private Sounds? _sounds;
    private SettingsWindow? _settingsWindow;
    private CalendarService? _calendar;
    private LensoWatcher? _lenso;
    private Updater? _updater;
    private CalendarState _calendarState = CalendarState.Disconnected;
    private Meeting? _nextMeeting;
    private readonly MeetingReminder _reminder = new();
    private readonly System.Windows.Threading.DispatcherTimer _meetingTick = new() { Interval = TimeSpan.FromSeconds(30) };
    private AppSettings _settings = new();
    private LiveSnapshot _live = LiveSnapshot.Empty;
    private MuteView _mic = new(MicStatus.NoMic, null, new MuteSettings(), []);
    private MicStatus? _lastStatus;
    private Hotkey? _toggleKey;

    private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Hush.exe");

    /// <summary>True when running from the installed location (Velopack: %LOCALAPPDATA%\Hush\current), not a dev build.</summary>
    private static bool IsInstalled =>
        ExePath.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hush"), StringComparison.OrdinalIgnoreCase);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A small bar doesn't need the GPU, and software rendering saves ~65 MB (docs/spikes/03-bar.md).
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        // Dev tool: Hush.exe --render-bar <folder> draws the real bar in every state to PNG, then exits.
        var render = Array.IndexOf(e.Args, "--render-bar");
        if (render >= 0)
        {
            var folder = render + 1 < e.Args.Length ? e.Args[render + 1] : "bar-screenshots";
            BarRenderer.RenderAll(folder);
            BarRenderer.RenderSettings(folder, Resources);
            Shutdown();
            return;
        }

        // Dev tool: Hush.exe --render-icon <file.ico> writes the app icon.
        var icon = Array.IndexOf(e.Args, "--render-icon");
        if (icon >= 0)
        {
            AppIcon.WriteIco(icon + 1 < e.Args.Length ? e.Args[icon + 1] : "hush.ico");
            Shutdown();
            return;
        }

        // Hush.exe --quit: ask the running Hush to quit cleanly (used by the installer too).
        if (e.Args.Contains("--quit"))
        {
            SingleInstance.AskRunningToQuit();
            Shutdown();
            return;
        }

        _instance = SingleInstance.TryClaim(
            () => Dispatcher.BeginInvoke(OpenSettings),
            () => Dispatcher.BeginInvoke(() =>
            {
                Log.Info("Asked to quit");
                Shutdown();
            }));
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

        Log.Info($"{AppInfo.Name} {AppInfo.Version} starting{(e.Args.Contains("--startup") ? " with Windows" : string.Empty)}");
        _settings = _store.Load();
        Theme.Apply(Resources, Theme.IsLight(_settings.Theme));
        _audio = new AudioThread();
        _detection = new DetectionService(_audio);
        _detection.SetIgnoredApps(_settings.IgnoredApps);
        _mute = new MuteService(_audio, _settings.Mute);
        _tray = new TrayIcon(BuildMenu, OnTrayActivate);
        _tray.CloseRequested += () =>
        {
            Log.Info("Asked to close");
            Shutdown();
        };
        if (_store.LoadProblem is not null)
        {
            _tray.Notify("Settings reset", _store.LoadProblem);
        }

        _bar = new BarController(_mute, DisplayName);
        _bar.Placed += placement => ApplySettings(s => s with { Placement = placement });
        _bar.JoinRequested += Join;
        _sounds = new Sounds();

        _detection.Changed += snapshot =>
        {
            _mute.SetInUse(snapshot.MicDeviceIdsInUse);
            Dispatcher.BeginInvoke(() => OnLiveChanged(snapshot));
        };
        _mute.Changed += view => Dispatcher.BeginInvoke(() => OnMicChanged(view));
        _mute.Notice += notice => Dispatcher.BeginInvoke(() => OnMuteNotice(notice));
        _mute.Applied += ms => Log.Info($"Key to mute applied: {ms:F1} ms");

        _calendar = new CalendarService();
        _calendar.Changed += state => Dispatcher.BeginInvoke(() => OnCalendarChanged(state));
        _meetingTick.Tick += (_, _) => OnMeetingTick();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;

        _lenso = new LensoWatcher();
        _lenso.Changed += state =>
        {
            // lenso's camera lives inside the app (DirectShow), so Windows' camera monitor may not see it.
            _detection.SetExtraCamera(state.CameraInUse ? new CameraUse("lenso", null, "lenso") : null);
            Dispatcher.BeginInvoke(() => _bar?.SetLenso(state.CameraInUse));
        };

        _detection.Start();
        _mute.Start();
        _calendar.Start();
        _lenso.Start();

        _updater = new Updater();
        _updater.Checked += (status, show) => Dispatcher.BeginInvoke(() =>
        {
            if (show)
            {
                _tray?.Notify(status.ReadyVersion is null ? "Updates" : "Update ready", status.Message, status.ReadyVersion is null ? null : () => _updater?.RestartToUpdate());
            }
        });
        _updater.Start(_settings.CheckForUpdates);
        RegisterMuteKey(fallBack: true);
        RegisterPushKey();
        _bar.Apply(_settings, _toggleKey?.ToString());

        // Keep "start with Windows" true to the setting, but never register a dev build.
        if (IsInstalled && _startup.IsRegistered(ExePath) != _settings.StartWithWindows)
        {
            _startup.Set(_settings.StartWithWindows, ExePath);
        }

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        UpdateTray();
    }

    /// <summary>Registers the mute key from settings. On startup, falls back to a free key if it's taken.</summary>
    private string? RegisterMuteKey(bool fallBack)
    {
        var wanted = Hotkey.Parse(_settings.MuteKey) ?? Hotkey.DefaultToggle;
        _hotkeys ??= new HotkeyManager();
        var problem = _hotkeys.RegisterToggle(wanted, OnTogglePressed);
        if (problem is null)
        {
            _toggleKey = wanted;
            Log.Info($"Mute key: {wanted}");
            return null;
        }

        Log.Warn(problem);
        var free = fallBack ? _hotkeys.SuggestFree(wanted) : null;
        if (free is not null && _hotkeys.RegisterToggle(free, OnTogglePressed) is null)
        {
            // For this run only: settings keep the key you chose, so it's tried again next time.
            _toggleKey = free;
            Log.Info($"Mute key fell back to {free}");
            _tray?.Notify($"Mute key is {free}", $"{wanted} is used by another app, so Hush uses {free}. You can change it in Settings.");
            return null;
        }

        _toggleKey = null;
        if (fallBack)
        {
            Log.Warn("No free mute key: mute from the tray menu");
            _tray?.Notify("No mute key", $"{wanted} is used by another app and no alternative is free. Mute from this icon's menu.");
        }

        return problem;
    }

    private void RegisterPushKey()
    {
        _pushToTalk?.Dispose();
        _pushToTalk = null;
        if (_settings.Mode != MuteMode.Toggle)
        {
            var push = Hotkey.Parse(_settings.PushKey) ?? Hotkey.DefaultPushToTalk;
            if (push.Modifiers != HotkeyModifiers.None)
            {
                // The hook watches one key; a saved "Ctrl+Space" would fire on plain Space. Use the bare key, and say so.
                Log.Warn($"Push key {push} has modifiers; using {Hotkey.KeyName(push.Key)} alone");
                push = push with { Modifiers = HotkeyModifiers.None };
            }

            _pushToTalk = new PushToTalkHook(push, t => _mute?.KeyDown(t), t => _mute?.KeyUp(t));
            Log.Info($"{(_settings.Mode == MuteMode.PushToTalk ? "Push to talk" : "Push to mute")} key: {push}");
        }
    }

    /// <summary>Settings asked for a new mute key: use it if it's free, else keep the old one and suggest another.</summary>
    private (string? Problem, Hotkey? Suggestion) TryMuteKey(Hotkey key)
    {
        _hotkeys ??= new HotkeyManager();
        var previous = _toggleKey; // the key that really works now (may be a startup fallback)
        var problem = _hotkeys.RegisterToggle(key, OnTogglePressed);
        if (problem is null)
        {
            _toggleKey = key;
            ApplySettings(s => s with { MuteKey = key.ToString() });
            Log.Info($"Mute key changed to {key}");
            return (null, null);
        }

        // Put back exactly the key that was working, not whatever settings say.
        _toggleKey = previous is not null && _hotkeys.RegisterToggle(previous, OnTogglePressed) is null ? previous : null;
        if (_toggleKey is null && previous is not null)
        {
            Log.Error($"Couldn't restore the mute key {previous}");
        }

        return (problem, _hotkeys.SuggestFree(key));
    }

    private void OnTogglePressed(long pressedAt)
    {
        _mute?.Toggle(pressedAt);
        if (_settings.PressAppShortcut)
        {
            _ = AppShortcuts.PressAsync();
        }
    }

    private void OnLiveChanged(LiveSnapshot snapshot)
    {
        _live = snapshot;
        RefreshMeetingHints();
        UpdateTray();
        _bar?.Update(_live, _mic.Status);
        UpdateCameraBorder();
    }

    private void OnMicChanged(MuteView view)
    {
        _mic = view;
        UpdateTray();
        _bar?.Update(_live, _mic.Status);

        // Feedback on every real change between live and muted (not on the first reading at startup).
        var changed = _lastStatus is not null && _lastStatus != view.Status && view.Status != MicStatus.NoMic && _lastStatus != MicStatus.NoMic;
        if (_lastStatus != view.Status)
        {
            Log.Info($"Mic: {view.Status}"); // read by scripts/live-check.ps1
        }

        _lastStatus = view.Status;
        if (changed)
        {
            if (_settings.Sounds)
            {
                _sounds?.Play(view.Status == MicStatus.Muted);
            }

            if (_settings.Flash)
            {
                _bar?.Flash();
            }
        }
    }

    private void OnMuteNotice(MuteNotice notice)
    {
        switch (notice)
        {
            case MuteNotice.ReMuted:
                _bar?.Notice("Kept you muted");
                _tray?.Notify("Hush kept you muted", $"Something unmuted your mic, so Hush muted it again. Press {_toggleKey?.ToString() ?? "the mute key"} to talk.");
                break;
            case MuteNotice.UnmutedElsewhere:
                _bar?.Notice("Unmuted outside Hush");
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

    private void OnCalendarChanged(CalendarState state)
    {
        _calendarState = state;
        _settingsWindow?.ShowCalendar(state, _calendar?.HasLink == true);
        if (state.Status == CalendarStatus.NotConnected)
        {
            _meetingTick.Stop();
        }
        else if (!_meetingTick.IsEnabled)
        {
            _meetingTick.Start();
        }

        OnMeetingTick();
    }

    /// <summary>Every 30 s while a calendar is connected: keep "in 2 min" true and fire the 1-minute reminder.</summary>
    private void OnMeetingTick()
    {
        var now = DateTimeOffset.Now;
        _nextMeeting = NextMeeting.Pick(_calendarState.Meetings, now);

        // The bar and the reminder care about meetings you can join, so a "Focus time" block can't hide them.
        _bar?.SetMeeting(NextMeeting.PickOnline(_calendarState.Meetings, now));

        // One reminder per online meeting, a minute before it starts.
        if (_reminder.Due(_calendarState.Meetings, now) is { Join: not null } m)
        {
            Log.Info($"Meeting reminder ({m.Join.Provider})");
            _tray?.Notify($"{m.Title} {NextMeeting.When(m, now)}", $"Click to join on {m.Join.Provider}.", () => Join(m));
        }
    }

    /// <summary>Opens the meeting's join link (https only, found by JoinLinks). The link isn't logged.</summary>
    private void Join(Meeting meeting)
    {
        if (meeting.Join is null || !JoinLinks.IsSafeToOpen(meeting.Join.Url))
        {
            Log.Warn("Refused to open a join link that isn't an https link on a known meeting host");
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(meeting.Join.Url) { UseShellExecute = true });
            Log.Info($"Opened a {meeting.Join.Provider} join link");
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't open the join link", ex);
            _tray?.Notify("Couldn't open the meeting", "Windows didn't open the link. Try joining from your calendar.");
        }
    }

    private void OnNetworkChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            _ = _calendar?.RefreshAsync();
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
            new TrayMenuItem("Show the bar", () => _bar?.Peek()),
            .. MeetingItems(),
            TrayMenuItem.Line,
            new TrayMenuItem("Settings…", OpenSettings),
            _updater?.ReadyVersion is { } ready
                ? new TrayMenuItem($"Restart to update to {ready}", () => _updater?.RestartToUpdate())
                : new TrayMenuItem("Check for updates", () => _ = _updater?.CheckAsync(manual: true)),
            new TrayMenuItem("Open log folder", () => OpenFolder(Log.Folder)),
            TrayMenuItem.Line,
            new TrayMenuItem("Quit Hush", Quit),
        ];
    }

    private IEnumerable<TrayMenuItem> MeetingItems()
    {
        if (_nextMeeting is not { } m)
        {
            yield break;
        }

        yield return TrayMenuItem.Line;
        yield return new TrayMenuItem($"Next: {NextMeeting.Describe(m, DateTimeOffset.Now)}", Enabled: false);
        if (NextMeeting.PickOnline(_calendarState.Meetings, DateTimeOffset.Now) is { Join: not null } online)
        {
            var label = online == m ? $"Join on {online.Join.Provider}" : $"Join {online.Title} on {online.Join.Provider}";
            yield return new TrayMenuItem(label, () => Join(online));
        }
    }

    /// <summary>Left click or Enter on the tray icon: show the bar for a few seconds.</summary>
    private void OnTrayActivate() => _bar?.Peek();

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, AppInfo.Version, ApplySettings, TryMuteKey, () => _toggleKey, () => OpenFolder(Log.Folder), ConnectCalendarAsync, () => _calendar?.Disconnect());
        _settingsWindow.ShowCalendar(_calendarState, _calendar?.HasLink == true);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async Task<(bool Ok, string Message)> ConnectCalendarAsync(string link) =>
        _calendar is null ? (false, "Calendar isn't ready.") : await _calendar.ConnectAsync(link);

    /// <summary>Change, save and apply settings in one place. Only what changed is re-applied.</summary>
    private AppSettings ApplySettings(Func<AppSettings, AppSettings> change)
    {
        var old = _settings;
        _settings = change(old);
        var saveProblem = _store.Save(_settings) ? null : "Hush couldn't save its settings file. Your change works until Hush restarts.";
        _settingsWindow?.ShowSaveProblem(saveProblem);

        if (_settings.Mute != old.Mute)
        {
            _mute?.UpdateSettings(_settings.Mute);
        }

        if (_settings.Mode != old.Mode || _settings.PushKey != old.PushKey)
        {
            RegisterPushKey();
        }

        if (!_settings.IgnoredApps.SequenceEqual(old.IgnoredApps))
        {
            _detection?.SetIgnoredApps(_settings.IgnoredApps);
        }

        if (_settings.StartWithWindows != old.StartWithWindows && !_startup.Set(_settings.StartWithWindows, ExePath))
        {
            _settingsWindow?.ShowSaveProblem("Windows didn't let Hush change its startup setting.");
        }

        if (_settings.CheckForUpdates != old.CheckForUpdates)
        {
            _updater?.Start(_settings.CheckForUpdates);
        }

        if (_settings.Theme != old.Theme)
        {
            Theme.Apply(Resources, Theme.IsLight(_settings.Theme));
        }

        _bar?.Apply(_settings, _toggleKey?.ToString());
        UpdateCameraBorder();
        return _settings;
    }

    private void UpdateCameraBorder()
    {
        if (_settings.CameraBorder && _live.CameraInUse)
        {
            _cameraBorder.Show();
        }
        else
        {
            _cameraBorder.Hide();
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(_cameraBorder.Refresh);

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_settings.Theme == ThemeChoice.System)
        {
            Dispatcher.BeginInvoke(() => Theme.Apply(Resources, Theme.IsLight(ThemeChoice.System)));
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Log.Info("Resumed from sleep: watching devices again");
            _detection?.Rebuild();
            _mute?.Rebuild();
            _ = _calendar?.RefreshAsync();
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

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Log.Info($"Windows session ending ({e.ReasonSessionEnding})");
        _mute?.ReleaseOnExit();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        _meetingTick.Stop();
        _calendar?.Dispose();
        _lenso?.Dispose();
        _updater?.ApplyOnExit();
        _updater?.Dispose();
        _settingsWindow?.Close();
        _cameraBorder.Dispose();
        _sounds?.Dispose();
        _pushToTalk?.Dispose();
        _hotkeys?.Dispose();
        _bar?.Dispose();
        _tray?.Dispose();
        _mute?.ReleaseOnExit();
        _mute?.Dispose();
        _detection?.Dispose();
        _audio?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
