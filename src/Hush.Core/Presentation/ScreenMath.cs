namespace Hush.Core.Presentation;

/// <summary>A rectangle in screen units (DIPs for the bar, pixels for window checks).</summary>
public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;
}

/// <summary>Where the bar goes: snapping to edges, and remembering a spot that survives resolution and DPI changes.</summary>
public static class BarGeometry
{
    public const double Margin = 8;
    public const double SnapDistance = 24;

    /// <summary>Keeps the bar inside the work area and snaps it to an edge (or the top centre) when it's close.</summary>
    public static (double X, double Y) Snap(double x, double y, double width, double height, ScreenRect work)
    {
        var minX = work.Left + Margin;
        var maxX = Math.Max(minX, work.Right - width - Margin);
        var minY = work.Top + Margin;
        var maxY = Math.Max(minY, work.Bottom - height - Margin);
        x = Math.Clamp(x, minX, maxX);
        y = Math.Clamp(y, minY, maxY);

        var centredX = work.Left + ((work.Width - width) / 2);
        if (Math.Abs(x - centredX) < SnapDistance)
        {
            x = centredX;
        }

        if (x - minX < SnapDistance)
        {
            x = minX;
        }
        else if (maxX - x < SnapDistance)
        {
            x = maxX;
        }

        if (y - minY < SnapDistance)
        {
            y = minY;
        }
        else if (maxY - y < SnapDistance)
        {
            y = maxY;
        }

        return (x, y);
    }

    /// <summary>The position as fractions (0..1) of the free space in the work area.</summary>
    public static (double FX, double FY) ToFraction(double x, double y, double width, double height, ScreenRect work)
    {
        var spanX = work.Width - width - (2 * Margin);
        var spanY = work.Height - height - (2 * Margin);
        var fx = spanX <= 0 ? 0.5 : (x - work.Left - Margin) / spanX;
        var fy = spanY <= 0 ? 0 : (y - work.Top - Margin) / spanY;
        return (Math.Clamp(fx, 0, 1), Math.Clamp(fy, 0, 1));
    }

    public static (double X, double Y) FromFraction(double fx, double fy, double width, double height, ScreenRect work)
    {
        var spanX = Math.Max(0, work.Width - width - (2 * Margin));
        var spanY = Math.Max(0, work.Height - height - (2 * Margin));
        return (work.Left + Margin + (Math.Clamp(fx, 0, 1) * spanX), work.Top + Margin + (Math.Clamp(fy, 0, 1) * spanY));
    }
}

/// <summary>Decides whether the foreground window is a fullscreen app or slideshow (see docs/spikes/03-bar.md).</summary>
public static class FullscreenRule
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",

        // The Alt+Tab / Task View overlay covers the monitor while you switch windows (Windows 11, then Windows 10).
        "XamlExplorerHostIslandWindow", "MultitaskingViewFrame",
    };

    /// <param name="notificationState">SHQueryUserNotificationState: 2 busy, 3 D3D fullscreen, 4 presentation mode.</param>
    public static bool IsFullscreen(int notificationState, ScreenRect foreground, ScreenRect monitor, bool foregroundMaximized, string foregroundClass, bool foregroundIsHush)
    {
        if (notificationState is 2 or 3 or 4)
        {
            return true;
        }

        if (foregroundIsHush || ShellClasses.Contains(foregroundClass))
        {
            return false;
        }

        var covers = foreground.Left <= monitor.Left && foreground.Top <= monitor.Top
            && foreground.Right >= monitor.Right && foreground.Bottom >= monitor.Bottom;

        // A maximized window with an auto-hiding taskbar also covers the monitor; that isn't fullscreen.
        return covers && !foregroundMaximized;
    }
}
