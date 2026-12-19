using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Hush.Core.Diagnostics;
using Hush.Core.Presentation;
using Hush.Core.Settings;

namespace Hush.App.Bar;

/// <summary>
/// The floating bar: always on top, never takes focus, not in Alt+Tab or the taskbar, hidden from screen
/// shares by default. Positioned in physical pixels with SetWindowPos, which stays correct across monitors
/// with different DPI.
/// </summary>
internal sealed class BarWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x80, WsExNoActivate = 0x08000000, WsExTransparent = 0x20, WsExLayered = 0x80000;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;
    private static readonly IntPtr HwndTopmost = new(-1);

    private IntPtr _hwnd;
    private bool _dragging;
    private bool _moved;
    private Native.Point _dragStartCursor;
    private Native.Rect _dragStartWindow;
    private bool _clickThrough;
    private bool _hideFromCapture = true;
    private BarPlacement? _placement;

    public BarWindow()
    {
        View = new BarView();
        Content = View;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Hush";
        Focusable = false;

        // Start off-screen; the real spot is set in pixels once the bar is laid out.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;

        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => ApplyPlacement();
        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue)
            {
                Dispatcher.BeginInvoke(ApplyPlacement, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        };
        PreviewMouseLeftButtonDown += OnMouseDown;
        PreviewMouseMove += OnMouseMove;
        PreviewMouseLeftButtonUp += OnMouseUp;
        LostMouseCapture += (_, _) => _dragging = false;
    }

    public BarView View { get; }

    public IntPtr Handle => _hwnd;

    /// <summary>The user dropped the bar somewhere new.</summary>
    public event Action<BarPlacement>? Placed;

    public void Configure(bool clickThrough, bool hideFromCapture, BarPlacement? placement)
    {
        _clickThrough = clickThrough;
        _hideFromCapture = hideFromCapture;
        _placement = placement;
        if (_hwnd != IntPtr.Zero)
        {
            ApplyStyles();
            ApplyPlacement();
        }
    }

    /// <summary>Put the bar back on top, without activating it (e.g. after another window went topmost).</summary>
    public void BringToTop()
    {
        if (_hwnd != IntPtr.Zero && IsVisible)
        {
            Native.SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
    }

    /// <summary>The monitor the bar is on (MONITORINFOEX device name), for the fullscreen check.</summary>
    public IntPtr Monitor => _hwnd == IntPtr.Zero ? IntPtr.Zero : Native.MonitorFromWindow(_hwnd, 2);

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        // Square corners and no accent border on Windows 11.
        var square = 1; // DWMWCP_DONOTROUND
        Native.DwmSetWindowAttribute(_hwnd, 33, ref square, sizeof(int));
        var noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        Native.DwmSetWindowAttribute(_hwnd, 34, ref noBorder, sizeof(int));
        ApplyStyles();
    }

    private void ApplyStyles()
    {
        var ex = Native.GetWindowLong(_hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate;
        ex = _clickThrough ? ex | WsExTransparent | WsExLayered : ex & ~WsExTransparent & ~WsExLayered;
        Native.SetWindowLong(_hwnd, GwlExStyle, ex);
        if (_clickThrough)
        {
            Native.SetLayeredWindowAttributes(_hwnd, 0, 255, 0x2 /* LWA_ALPHA */);
        }

        if (!Native.SetWindowDisplayAffinity(_hwnd, _hideFromCapture ? 0x11u /* WDA_EXCLUDEFROMCAPTURE */ : 0u))
        {
            Log.Warn($"Couldn't set screen-share visibility (error {Marshal.GetLastWin32Error()})");
        }
    }

    /// <summary>Places the bar at its saved spot, or top centre of the primary monitor.</summary>
    private void ApplyPlacement()
    {
        if (_hwnd == IntPtr.Zero || ActualWidth <= 0)
        {
            return;
        }

        var monitor = FindMonitor(_placement?.Monitor) ?? Native.MonitorFromPoint(new Native.Point(0, 0), 1);
        var (work, scale) = WorkArea(monitor);
        var (w, h) = (ActualWidth, ActualHeight);
        var (x, y) = _placement is null
            ? (work.Left + ((work.Width - w) / 2), work.Top + BarGeometry.Margin)
            : BarGeometry.FromFraction(_placement.X, _placement.Y, w, h, work);
        Native.SetWindowPos(_hwnd, HwndTopmost, (int)Math.Round(x * scale), (int)Math.Round(y * scale), 0, 0, SwpNoSize | SwpNoActivate);
        Native.GetWindowRect(_hwnd, out var placed);
        Log.Info($"Bar placed at {placed.Left},{placed.Top} {placed.Right - placed.Left}x{placed.Bottom - placed.Top} px on {Native.MonitorName(monitor)} (scale {scale:F2})");
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Let the status button work; drag from anywhere else.
        if (IsOverButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        Native.GetCursorPos(out _dragStartCursor);
        Native.GetWindowRect(_hwnd, out _dragStartWindow);
        _dragging = true;
        _moved = false;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        Native.GetCursorPos(out var now);
        var dx = now.X - _dragStartCursor.X;
        var dy = now.Y - _dragStartCursor.Y;
        if (!_moved && Math.Abs(dx) + Math.Abs(dy) < 3)
        {
            return;
        }

        _moved = true;
        Native.SetWindowPos(_hwnd, IntPtr.Zero, _dragStartWindow.Left + dx, _dragStartWindow.Top + dy, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        if (!_moved)
        {
            return;
        }

        // Snap on the monitor the bar was dropped on, then remember the spot as fractions of that monitor.
        var monitor = Native.MonitorFromWindow(_hwnd, 2);
        var (work, scale) = WorkArea(monitor);
        Native.GetWindowRect(_hwnd, out var r);
        var w = (r.Right - r.Left) / scale;
        var h = (r.Bottom - r.Top) / scale;
        var (x, y) = BarGeometry.Snap(r.Left / scale, r.Top / scale, w, h, work);
        Native.SetWindowPos(_hwnd, HwndTopmost, (int)Math.Round(x * scale), (int)Math.Round(y * scale), 0, 0, SwpNoSize | SwpNoActivate);
        var (fx, fy) = BarGeometry.ToFraction(x, y, w, h, work);
        _placement = new BarPlacement(Native.MonitorName(monitor), fx, fy);
        Placed?.Invoke(_placement);
    }

    private static bool IsOverButton(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is System.Windows.Controls.Primitives.ButtonBase)
            {
                return true;
            }

            element = element is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return false;
    }

    /// <summary>A monitor's work area in DIPs, and its scale (DIP to pixel).</summary>
    private static (ScreenRect Work, double Scale) WorkArea(IntPtr monitor)
    {
        var info = Native.Info(monitor);
        Native.GetDpiForMonitor(monitor, 0, out var dpi, out _);
        var scale = (dpi == 0 ? 96 : dpi) / 96.0;
        var w = info.Work;
        return (new ScreenRect(w.Left / scale, w.Top / scale, (w.Right - w.Left) / scale, (w.Bottom - w.Top) / scale), scale);
    }

    private static IntPtr? FindMonitor(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        IntPtr? found = null;
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            if (Native.MonitorName(m) == name)
            {
                found = m;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }
}
