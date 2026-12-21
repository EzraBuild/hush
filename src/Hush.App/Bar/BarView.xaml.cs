using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Hush.Core.Presentation;

namespace Hush.App.Bar;

/// <summary>What the bar draws. No window logic here, so the same control renders the real UI to PNG for docs.</summary>
public partial class BarView : UserControl
{
    // Level thresholds (peak 0..1) for the five meter bars.
    private static readonly float[] Steps = [0.02f, 0.05f, 0.1f, 0.2f, 0.35f];
    private bool _live;
    private int _lit = -1;

    public BarView()
    {
        InitializeComponent();
        StatusButton.Click += (_, _) => StatusClicked?.Invoke();
        JoinButton.Click += (_, _) => JoinClicked?.Invoke();
    }

    /// <summary>The user clicked LIVE / MUTED.</summary>
    public event Action? StatusClicked;

    /// <summary>The user clicked JOIN.</summary>
    public event Action? JoinClicked;

    public void Render(BarState state, string? muteKey)
    {
        _live = state.Tone == BarTone.Live;
        _lit = -1;
        var muted = state.Tone == BarTone.Muted;
        LiveDot.Visibility = _live ? Visibility.Visible : Visibility.Collapsed;
        MutedGlyph.Visibility = _live ? Visibility.Collapsed : Visibility.Visible;
        SlashGlyph.Visibility = MutedGlyph.Visibility;
        StatusText.Text = state.Status;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, _live ? "Accent" : "Dim");
        StatusButton.SetResourceReference(BackgroundProperty, _live ? "AccentSoft" : "Bg");
        var action = state.Tone == BarTone.NoMic ? "No microphone" : muted ? "Unmute" : "Mute";
        StatusButton.ToolTip = muteKey is null ? action : $"{action} ({muteKey})";
        StatusButton.IsEnabled = state.Tone != BarTone.NoMic;

        AppsText.Text = state.Apps;
        AppsSegment.Visibility = state.Apps.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        AppsText.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        CameraSegment.Visibility = state.CameraOn ? Visibility.Visible : Visibility.Collapsed;
        CameraText.Text = state.CameraLabel;
        MeterSegment.Visibility = _live && state.InCall ? Visibility.Visible : Visibility.Collapsed;
        TimerSegment.Visibility = state.Timer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        MeetingSegment.Visibility = state.Meeting is null ? Visibility.Collapsed : Visibility.Visible;
        MeetingText.Text = state.Meeting ?? string.Empty;
        JoinButton.Visibility = state.CanJoin ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(JoinButton, state.Meeting is null ? "Join" : $"Join {state.Meeting}");
        TimerText.Text = state.Timer;

        // Screen readers: the status button speaks the whole state, and changes are announced.
        AutomationProperties.SetName(StatusButton, state.Spoken);
        AutomationProperties.SetName(this, "Hush bar");
    }

    /// <summary>Two quick pulses of the outline. Brief, so software rendering costs nothing lasting.</summary>
    public void Flash()
    {
        var pulse = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(700) };
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60))));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))));
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(700))));
        FlashRing.BeginAnimation(OpacityProperty, pulse);
    }

    /// <summary>A short message in place of the app names, e.g. "Kept you muted".</summary>
    public void ShowNotice(string text)
    {
        AppsText.Text = text;
        AppsText.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        AutomationProperties.SetName(StatusButton, text);
    }

    public void SetTimer(string timer)
    {
        if (TimerText.Text != timer)
        {
            TimerText.Text = timer;
        }
    }

    public void SetLevel(float peak)
    {
        // Redraw only when the number of lit bars changes: the bar is software-rendered.
        var lit = _live ? Steps.Count(step => peak >= step) : 0;
        if (lit == _lit)
        {
            return;
        }

        _lit = lit;
        for (var i = 0; i < Meter.Children.Count; i++)
        {
            if (Meter.Children[i] is Rectangle bar)
            {
                bar.SetResourceReference(Shape.FillProperty, i < lit ? "Text" : "Off");
            }
        }
    }

    public void ApplyTheme(bool light)
    {
        Set("Bg", light ? "#FAFAFA" : "#050505");
        Set("Hair", light ? "#DCDCDC" : "#2A2A2A");
        Set("Text", light ? "#050505" : "#FFFFFF");
        Set("Dim", light ? "#5F5F5F" : "#8A8A8A");
        Set("Off", light ? "#D0D0D0" : "#333333");

        // #FF4F2E is ~6.2:1 on near-black but only ~3.1:1 on white; the light theme uses a deeper red (~5.1:1).
        Set("Accent", light ? "#C8341A" : "#FF4F2E");
        Set("AccentSoft", light ? "#1FC8341A" : "#26FF4F2E");
    }

    private void Set(string key, string color) =>
        Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
}
