using System.Runtime.InteropServices;
using Hush.App.Bar;
using Hush.Core.Diagnostics;

namespace Hush.App.Feedback;

/// <summary>
/// A red frame around every screen while a camera is live. Four thin plain Win32 strips per monitor
/// (a full-screen see-through window would cost ~8 MB per monitor). Click-through, never focused,
/// and hidden from screen shares.
/// </summary>
internal sealed class CameraBorder : IDisposable
{
    private const string ClassName = "HushCameraBorder";
    private const uint WsPopup = 0x80000000;
    private const uint ExTopmost = 0x8, ExToolWindow = 0x80, ExNoActivate = 0x08000000, ExLayered = 0x80000, ExTransparent = 0x20;
    private static bool _registered;
    private readonly List<IntPtr> _strips = new();

    public bool Showing => _strips.Count > 0;

    public void Show()
    {
        if (Showing)
        {
            return;
        }

        if (!Register())
        {
            return;
        }

        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var m = Win32.Info(monitor).Monitor;
            Win32.GetDpiForMonitor(monitor, 0, out var dpi, out _);
            var t = Math.Max(2, (int)Math.Round(3 * (dpi == 0 ? 96 : dpi) / 96.0));
            var w = m.Right - m.Left;
            var h = m.Bottom - m.Top;
            Strip(m.Left, m.Top, w, t);
            Strip(m.Left, m.Bottom - t, w, t);
            Strip(m.Left, m.Top, t, h);
            Strip(m.Right - t, m.Top, t, h);
            return true;
        }, IntPtr.Zero);
        Log.Info($"Camera border on ({_strips.Count} strips)");
    }

    public void Hide()
    {
        foreach (var strip in _strips)
        {
            DestroyWindow(strip);
        }

        if (_strips.Count > 0)
        {
            Log.Info("Camera border off");
        }

        _strips.Clear();
    }

    /// <summary>Monitors changed: redraw on the new layout.</summary>
    public void Refresh()
    {
        if (Showing)
        {
            Hide();
            Show();
        }
    }

    private void Strip(int x, int y, int w, int h)
    {
        var hwnd = CreateWindowEx(ExTopmost | ExToolWindow | ExNoActivate | ExLayered | ExTransparent, ClassName, string.Empty, WsPopup, x, y, w, h, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
        {
            Log.Warn($"Couldn't draw the camera border (error {Marshal.GetLastWin32Error()})");
            return;
        }

        SetLayeredWindowAttributes(hwnd, 0, 255, 0x2 /* LWA_ALPHA */);
        Win32.SetWindowDisplayAffinity(hwnd, 0x11 /* WDA_EXCLUDEFROMCAPTURE */);
        ShowWindow(hwnd, 4 /* SW_SHOWNOACTIVATE */);
        _strips.Add(hwnd);
    }

    private static bool Register()
    {
        if (_registered)
        {
            return true;
        }

        var wc = new WndClassEx
        {
            Size = (uint)Marshal.SizeOf<WndClassEx>(),
            WndProc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"),
            Instance = GetModuleHandle(null),
            Background = CreateSolidBrush(0x2E4FFF), // COLORREF is 0x00BBGGRR: #FF4F2E
            ClassName = ClassName,
        };
        _registered = RegisterClassEx(ref wc) != 0;
        if (!_registered)
        {
            Log.Warn($"Couldn't set up the camera border (error {Marshal.GetLastWin32Error()})");
        }

        return _registered;
    }

    public void Dispose() => Hide();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint Size;
        public uint Style;
        public IntPtr WndProc;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr IconSmall;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);
}
