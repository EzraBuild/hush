using System.Windows.Threading;
using Hush.Core.Calendar;
using Hush.Core.Detection;
using Hush.Core.Mute;
using Hush.Core.Presentation;
using Hush.Core.Settings;
using Microsoft.Win32;

namespace Hush.App.Bar;

/// <summary>
/// Decides when the bar is on screen and keeps it current. Visible during a call (or always, if chosen),
/// hidden in fullscreen apps (if chosen). The clock and level meter only tick while it's visible.
/// </summary>
internal sealed class BarController : IDisposable
{
    private readonly BarWindow _window = new();
    private readonly FullscreenWatcher _fullscreen;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly MuteService _mute;
    private readonly Func<AppUse, string> _displayName;
    private AppSettings _settings = new();
    private LiveSnapshot _live = LiveSnapshot.Empty;
    private MicStatus _mic = MicStatus.NoMic;
    private string? _muteKey;
    private bool _readingLevel;
    private DateTimeOffset _peekUntil;
    private readonly DispatcherTimer _peekEnd = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly DispatcherTimer _noticeEnd = new() { Interval = TimeSpan.FromSeconds(4) };
    private string? _notice;
    private Meeting? _meeting;
    private bool _lenso;

    public BarController(MuteService mute, Func<AppUse, string> displayName)
    {
        _mute = mute;
        _displayName = displayName;
        _fullscreen = new FullscreenWatcher(() => _window.Handle, () => _window.Monitor);
        _fullscreen.FullscreenChanged += _ => UpdateVisibility();
        _fullscreen.ForegroundChanged += _window.BringToTop;
        _window.View.StatusClicked += () => _mute.Toggle();
        _window.View.JoinClicked += () =>
        {
            if (_meeting is not null)
            {
                JoinRequested?.Invoke(_meeting);
            }
        };
        _window.Placed += p => Placed?.Invoke(p);
        _clock.Tick += (_, _) =>
        {
            if (_live.CallStartedAt is { } start)
            {
                _window.View.SetTimer(StatusText.Clock(DateTimeOffset.Now - start));
            }
        };
        _noticeEnd.Tick += (_, _) =>
        {
            _noticeEnd.Stop();
            _notice = null;
            Render();
        };
        _peekEnd.Tick += (_, _) =>
        {
            _peekEnd.Stop();
            UpdateVisibility();
        };
        _meter.Tick += async (_, _) => await ReadLevelAsync();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>The user clicked JOIN for this meeting.</summary>
    public event Action<Meeting>? JoinRequested;

    /// <summary>The user dragged the bar to a new spot (save it).</summary>
    public event Action<BarPlacement>? Placed;

    public bool IsVisible => _window.IsVisible;

    public void Apply(AppSettings settings, string? muteKey)
    {
        _settings = settings;
        _muteKey = muteKey;
        ApplyTheme();
        _window.Configure(settings.ClickThrough, settings.HideFromScreenShare, settings.Placement);
        Render();
        UpdateVisibility();
    }

    /// <summary>Pulse the bar (and show it for a moment if it's hidden), e.g. after the mute changed.</summary>
    public void Flash()
    {
        if (!_window.IsVisible)
        {
            Peek(TimeSpan.FromSeconds(2.5));
        }

        _window.View.Flash();
    }

    /// <summary>Show a short message on the bar for a few seconds.</summary>
    public void Notice(string text)
    {
        _notice = text;
        _window.View.ShowNotice(text);
        _noticeEnd.Stop();
        _noticeEnd.Start();
        Flash();
    }

    /// <summary>Show the bar for a few seconds even outside a call (tray click, or a mute change).</summary>
    public void Peek() => Peek(TimeSpan.FromSeconds(6));

    private void Peek(TimeSpan duration)
    {
        _peekEnd.Interval = duration;
        _peekUntil = DateTimeOffset.Now + duration;
        _peekEnd.Stop();
        _peekEnd.Start();
        UpdateVisibility();
    }

    /// <summary>The next meeting (or none). Call again every so often so "in 2 min" stays true.</summary>
    public void SetMeeting(Meeting? meeting)
    {
        _meeting = meeting;
        Render();
        UpdateVisibility();
    }

    /// <summary>
    /// Before a call: from 2 minutes before an online meeting until 10 minutes after it starts, the bar shows it
    /// with a Join button. Once you're in the call the bar shows the call instead.
    /// </summary>
    private bool MeetingSoon(DateTimeOffset now) =>
        _meeting is { Join: not null } m && !_live.InCall && m.Start - now <= TimeSpan.FromMinutes(2) && now - m.Start <= NextMeeting.LateJoin && now < m.End;

    /// <summary>The lenso camera is in use: label the camera LENSO.</summary>
    public void SetLenso(bool inUse)
    {
        _lenso = inUse;
        Render();
    }

    public void Update(LiveSnapshot live, MicStatus mic)
    {
        _live = live;
        _mic = mic;
        Render();
        UpdateVisibility();
    }

    private void Render()
    {
        var now = DateTimeOffset.Now;
        var soon = MeetingSoon(now);
        var meetingText = soon ? $"{_meeting!.Title} · {NextMeeting.When(_meeting, now)}" : null;
        var state = BarState.Compute(_live, _mic, _displayName, now, _lenso && _live.CameraInUse, meetingText, soon);
        _window.View.Render(state, _muteKey);
        if (_notice is not null)
        {
            _window.View.ShowNotice(_notice);
        }
    }

    private void UpdateVisibility()
    {
        var wanted = _live.InCall || _settings.AlwaysShowBar || DateTimeOffset.Now < _peekUntil || MeetingSoon(DateTimeOffset.Now);

        // Watch for fullscreen only while the bar would be up.
        if (wanted && _settings.HideInFullscreen)
        {
            _fullscreen.Start();
        }
        else
        {
            _fullscreen.Stop();
        }

        var show = wanted && !(_settings.HideInFullscreen && _fullscreen.Fullscreen);
        if (show && !_window.IsVisible)
        {
            _window.Show();
            _window.BringToTop();
            Hush.Core.Diagnostics.Log.Info("Bar shown");
        }
        else if (!show && _window.IsVisible)
        {
            _window.Hide();
            Hush.Core.Diagnostics.Log.Info($"Bar hidden ({(wanted ? "fullscreen app in front" : "no call")})");
        }

        var ticking = show && _live.InCall;
        SetTimer(_clock, ticking);
        SetTimer(_meter, ticking && _mic == MicStatus.Live);
    }

    private async Task ReadLevelAsync()
    {
        if (_readingLevel)
        {
            return;
        }

        _readingLevel = true;
        try
        {
            _window.View.SetLevel(await _mute.ReadPeakAsync(_live.MicDeviceIdsInUse));
        }
        finally
        {
            _readingLevel = false;
        }
    }

    private void ApplyTheme()
    {
        var light = _settings.Theme switch
        {
            ThemeChoice.Light => true,
            ThemeChoice.Dark => false,
            _ => Theme.AppsUseLightTheme(),
        };
        _window.View.ApplyTheme(light);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_settings.Theme == ThemeChoice.System)
        {
            _window.Dispatcher.BeginInvoke(ApplyTheme);
        }
    }

    private static void SetTimer(DispatcherTimer timer, bool on)
    {
        if (on && !timer.IsEnabled)
        {
            timer.Start();
        }
        else if (!on && timer.IsEnabled)
        {
            timer.Stop();
        }
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _clock.Stop();
        _meter.Stop();
        _peekEnd.Stop();
        _noticeEnd.Stop();
        _fullscreen.Dispose();
        _window.Close();
    }
}
