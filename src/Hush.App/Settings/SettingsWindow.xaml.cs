using System.Windows;
using System.Windows.Controls;
using Hush.Core.Calendar;
using Hush.Core.Mute;
using Hush.Core.Settings;

namespace Hush.App.Settings;

/// <summary>
/// Every change applies at once and is saved; there's no OK button. The app owns the settings: this window
/// only asks it to change them through <c>update</c>.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly Func<Func<AppSettings, AppSettings>, AppSettings> _update;
    private readonly Func<Hotkey, (string? Problem, Hotkey? Suggestion)> _tryMuteKey;
    private readonly Func<Hotkey?> _activeMuteKey;
    private AppSettings _settings;
    private Hotkey? _suggestion;
    private bool _loading;

    internal SettingsWindow(
        AppSettings settings,
        string version,
        Func<Func<AppSettings, AppSettings>, AppSettings> update,
        Func<Hotkey, (string? Problem, Hotkey? Suggestion)> tryMuteKey,
        Func<Hotkey?> activeMuteKey,
        Action openLogs,
        Func<string, Task<(bool Ok, string Message)>> connectCalendar,
        Action removeCalendar)
    {
        InitializeComponent();
        _settings = settings;
        _update = update;
        _tryMuteKey = tryMuteKey;
        _activeMuteKey = activeMuteKey;
        VersionText.Text = $"v{version}";

        MuteKeyBox.Picked += OnMuteKeyPicked;
        MuteKeyBox.Refused += ShowKeyProblem;
        PushKeyBox.Picked += key => Change(s => s with { PushKey = key.ToString() });
        PushKeyBox.Refused += ShowKeyProblem;
        UseSuggestion.Click += (_, _) =>
        {
            if (_suggestion is not null)
            {
                OnMuteKeyPicked(_suggestion);
            }
        };

        ModeToggle.Checked += (_, _) => Change(s => s with { Mode = MuteMode.Toggle });
        ModePushToTalk.Checked += (_, _) => Change(s => s with { Mode = MuteMode.PushToTalk });
        ModePushToMute.Checked += (_, _) => Change(s => s with { Mode = MuteMode.PushToMute });
        TargetAll.Checked += (_, _) => Change(s => s with { Target = MuteTarget.AllMics });
        TargetDefault.Checked += (_, _) => Change(s => s with { Target = MuteTarget.DefaultMic });
        ThemeSystem.Checked += (_, _) => Change(s => s with { Theme = ThemeChoice.System });
        ThemeDark.Checked += (_, _) => Change(s => s with { Theme = ThemeChoice.Dark });
        ThemeLight.Checked += (_, _) => Change(s => s with { Theme = ThemeChoice.Light });

        Bind(KeepMuted, (s, v) => s with { KeepMuted = v });
        Bind(PressAppShortcut, (s, v) => s with { PressAppShortcut = v });
        Bind(AlwaysShowBar, (s, v) => s with { AlwaysShowBar = v });
        Bind(HideInFullscreen, (s, v) => s with { HideInFullscreen = v });
        Bind(HideFromScreenShare, (s, v) => s with { HideFromScreenShare = v });
        Bind(ClickThrough, (s, v) => s with { ClickThrough = v });
        Bind(Sounds, (s, v) => s with { Sounds = v });
        Bind(Flash, (s, v) => s with { Flash = v });
        Bind(CameraBorder, (s, v) => s with { CameraBorder = v });
        Bind(StartWithWindows, (s, v) => s with { StartWithWindows = v });
        Bind(CheckForUpdates, (s, v) => s with { CheckForUpdates = v });

        ResetPosition.Click += (_, _) => Change(s => s with { Placement = null });
        OpenLogs.Click += (_, _) => openLogs();
        IgnoredApps.LostKeyboardFocus += (_, _) =>
        {
            var names = IgnoredApps.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (!names.SequenceEqual(_settings.IgnoredApps))
            {
                Change(s => s with { IgnoredApps = names });
            }
        };

        ConnectCalendar.Click += async (_, _) =>
        {
            ConnectCalendar.IsEnabled = false;
            ConnectCalendar.Content = "Checking…";
            CalendarStatusText.Text = "Checking the link…";
            try
            {
                var (ok, message) = await connectCalendar(CalendarLink.Password);
                if (ok)
                {
                    CalendarLink.Clear();
                }
                else
                {
                    ShowCalendarText(message, problem: true);
                }
            }
            catch (Exception ex)
            {
                Hush.Core.Diagnostics.Log.Error("Connecting the calendar failed", ex);
                ShowCalendarText($"Something went wrong connecting the calendar ({ex.Message}).", problem: true);
            }
            finally
            {
                // Never leave the button stuck on "Checking…".
                ConnectCalendar.IsEnabled = true;
                ConnectCalendar.Content = "Connect";
            }
        };
        RemoveCalendar.Click += (_, _) => removeCalendar();

        Load(settings);
        Loaded += (_, _) => MuteKeyBox.Focus();
    }

    /// <summary>Shows the settings as they are now (also after a change made elsewhere, e.g. the tray).</summary>
    internal void Load(AppSettings settings)
    {
        _loading = true;
        _settings = settings;
        // Show the key that really works; if it isn't the one you chose (taken at startup), say why.
        var chosen = Hotkey.Parse(settings.MuteKey);
        var active = _activeMuteKey();
        MuteKeyBox.Value = active ?? chosen;
        if (chosen is not null && active != chosen)
        {
            _suggestion = null;
            ShowKeyProblem(active is null
                ? $"{chosen} is used by another app, so no mute key is working. Pick another key."
                : $"{chosen} was used by another app when Hush started, so it's using {active} for now. Hush tries {chosen} again next time.");
        }
        else if (KeyProblem.Visibility == Visibility.Visible && UseSuggestion.Visibility != Visibility.Visible)
        {
            KeyProblem.Visibility = Visibility.Collapsed; // the warning above no longer applies
        }
        PushKeyBox.Value = Hotkey.Parse(settings.PushKey);
        ModeToggle.IsChecked = settings.Mode == MuteMode.Toggle;
        ModePushToTalk.IsChecked = settings.Mode == MuteMode.PushToTalk;
        ModePushToMute.IsChecked = settings.Mode == MuteMode.PushToMute;
        PushKeyRow.Visibility = settings.Mode == MuteMode.Toggle ? Visibility.Collapsed : Visibility.Visible;
        TargetAll.IsChecked = settings.Target == MuteTarget.AllMics;
        TargetDefault.IsChecked = settings.Target == MuteTarget.DefaultMic;
        ThemeSystem.IsChecked = settings.Theme == ThemeChoice.System;
        ThemeDark.IsChecked = settings.Theme == ThemeChoice.Dark;
        ThemeLight.IsChecked = settings.Theme == ThemeChoice.Light;
        KeepMuted.IsChecked = settings.KeepMuted;
        PressAppShortcut.IsChecked = settings.PressAppShortcut;
        AlwaysShowBar.IsChecked = settings.AlwaysShowBar;
        HideInFullscreen.IsChecked = settings.HideInFullscreen;
        HideFromScreenShare.IsChecked = settings.HideFromScreenShare;
        ClickThrough.IsChecked = settings.ClickThrough;
        Sounds.IsChecked = settings.Sounds;
        Flash.IsChecked = settings.Flash;
        CameraBorder.IsChecked = settings.CameraBorder;
        StartWithWindows.IsChecked = settings.StartWithWindows;
        CheckForUpdates.IsChecked = settings.CheckForUpdates;
        if (!IgnoredApps.IsKeyboardFocused)
        {
            IgnoredApps.Text = string.Join(Environment.NewLine, settings.IgnoredApps);
        }

        _loading = false;
    }

    /// <summary>Shows the calendar's state: connected or not, and any problem in plain words.</summary>
    internal void ShowCalendar(CalendarState state, bool hasLink)
    {
        var connected = hasLink && state.Status != CalendarStatus.LinkProblem;
        CalendarConnect.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        RemoveCalendar.Visibility = hasLink ? Visibility.Visible : Visibility.Collapsed;
        var problem = state.Status is CalendarStatus.LinkProblem or CalendarStatus.NotACalendar or CalendarStatus.Offline;
        var text = state.Status switch
        {
            CalendarStatus.NotConnected => "Not connected. Connect a calendar to see your next meeting with a Join button.",
            CalendarStatus.Ready => $"Connected. {state.Message}",
            _ => state.Message,
        };
        ShowCalendarText(text, problem);
    }

    private void ShowCalendarText(string text, bool problem)
    {
        CalendarStatusText.Text = text;
        CalendarStatusText.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Accent" : "Text");
    }

    /// <summary>Shown when saving failed (the change still works until Hush restarts).</summary>
    internal void ShowSaveProblem(string? problem)
    {
        SaveProblem.Text = problem ?? string.Empty;
        SaveProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Bind(CheckBox box, Func<AppSettings, bool, AppSettings> set)
    {
        box.Checked += (_, _) => Change(s => set(s, true));
        box.Unchecked += (_, _) => Change(s => set(s, false));
    }

    private void Change(Func<AppSettings, AppSettings> change)
    {
        if (_loading)
        {
            return;
        }

        Load(_update(change));
    }

    private void OnMuteKeyPicked(Hotkey key)
    {
        var (problem, suggestion) = _tryMuteKey(key);
        if (problem is null)
        {
            KeyProblem.Visibility = Visibility.Collapsed;
            Load(_update(s => s));
            return;
        }

        // Keep the old key and offer a free one.
        MuteKeyBox.Value = Hotkey.Parse(_settings.MuteKey);
        _suggestion = suggestion;
        ShowKeyProblem(suggestion is null ? problem : $"{problem} Try {suggestion}.");
        UseSuggestion.Content = suggestion is null ? string.Empty : $"Use {suggestion}";
        UseSuggestion.Visibility = suggestion is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowKeyProblem(string text)
    {
        KeyProblemText.Text = text;
        KeyProblem.Visibility = Visibility.Visible;
        UseSuggestion.Visibility = _suggestion is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
