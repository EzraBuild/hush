using System.Text;
using Hush.Core.Presentation;

namespace Hush.App.Bar;

/// <summary>
/// Tells the bar when a fullscreen app or slideshow is in front on the bar's monitor. Foreground changes
/// arrive by event; a browser going F11 doesn't change the foreground, so the front window is also
/// rechecked once a second. Runs only while the bar would be on screen. (Hooking window moves instead
/// cost ~0.5% CPU with a chatty app in front; this costs a few system calls a second.)
/// </summary>
internal sealed class FullscreenWatcher : IDisposable
{
    private const uint EventSystemForeground = 0x0003;
    private const uint OutOfContext = 0x0, SkipOwnProcess = 0x2;

    private readonly Func<IntPtr> _barWindow;
    private readonly Func<IntPtr> _barMonitor;
    private readonly Native.WinEventProc _onForeground;
    private readonly System.Windows.Threading.DispatcherTimer _recheck = new() { Interval = TimeSpan.FromSeconds(1) };
    private IntPtr _foregroundHook;
    private bool _fullscreen;

    public FullscreenWatcher(Func<IntPtr> barWindow, Func<IntPtr> barMonitor)
    {
        _barWindow = barWindow;
        _barMonitor = barMonitor;
        _onForeground = (_, _, _, _, _, _, _) => OnForeground();
        _recheck.Tick += (_, _) => Evaluate();
    }

    /// <summary>True when a fullscreen window is in front on the bar's monitor.</summary>
    public event Action<bool>? FullscreenChanged;

    /// <summary>Another window came to the front (used to put the bar back on top).</summary>
    public event Action? ForegroundChanged;

    public bool Fullscreen => _fullscreen;

    public bool Running => _foregroundHook != IntPtr.Zero;

    public void Start()
    {
        if (Running)
        {
            return;
        }

        _foregroundHook = Native.SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _onForeground, 0, 0, OutOfContext | SkipOwnProcess);
        _recheck.Start();
        OnForeground();
    }

    public void Stop()
    {
        if (_foregroundHook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }

        _recheck.Stop();
        Set(false);
    }

    private void OnForeground()
    {
        Evaluate();
        ForegroundChanged?.Invoke();
    }

    private void Evaluate()
    {
        var fg = Native.GetForegroundWindow();
        Native.SHQueryUserNotificationState(out var state);
        if (fg == IntPtr.Zero)
        {
            Set(state is 3 or 4);
            return;
        }

        var monitor = Native.MonitorFromWindow(fg, 2);
        var info = Native.Info(monitor);
        Native.GetWindowRect(fg, out var r);
        var cls = new StringBuilder(256);
        Native.GetClassName(fg, cls, cls.Capacity);
        var isFullscreen = FullscreenRule.IsFullscreen(
            state,
            new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
            new ScreenRect(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top),
            Native.IsZoomed(fg),
            cls.ToString(),
            fg == _barWindow());

        // A fullscreen app on another monitor doesn't hide the bar (presentation mode hides it everywhere).
        var result = isFullscreen && (state is 2 or 3 or 4 || monitor == _barMonitor());
        if (result != _fullscreen)
        {
            Hush.Core.Diagnostics.Log.Info($"Fullscreen {(result ? "in front" : "gone")}: state={state} class={cls} rect={r.Left},{r.Top},{r.Right},{r.Bottom} maximized={Native.IsZoomed(fg)}");
        }

        Set(result);
    }

    private void Set(bool fullscreen)
    {
        if (fullscreen != _fullscreen)
        {
            _fullscreen = fullscreen;
            FullscreenChanged?.Invoke(fullscreen);
        }
    }

    public void Dispose() => Stop();
}
