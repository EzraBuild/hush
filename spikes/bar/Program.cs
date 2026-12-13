using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// barspike: --layered --software --clickthrough --noexclude --seconds N --log path
static class Program
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint a);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
    [StructLayout(LayoutKind.Sequential)] struct PMC2 { public uint cb, PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage, PrivateWorkingSetSize; public ulong SharedCommitUsage; }
    [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr h, ref PMC2 c, uint cb);
    static double PrivateWsMb() { var c = new PMC2 { cb = (uint)Marshal.SizeOf<PMC2>() }; GetProcessMemoryInfo(Process.GetCurrentProcess().Handle, ref c, c.cb); return (ulong)c.PrivateWorkingSetSize / 1048576.0; }
    static TimeSpan _lastCpu; static DateTime _lastT = DateTime.Now;
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    static StreamWriter? _log;
    static void Log(string s) { var l = $"{DateTime.Now:HH:mm:ss.fff} {s}"; _log?.WriteLine(l); _log?.Flush(); }

    [STAThread]
    static void Main(string[] args)
    {
        bool layered = args.Contains("--layered"), software = args.Contains("--software"),
             click = args.Contains("--clickthrough"), noexclude = args.Contains("--noexclude");
        var seconds = int.Parse(Arg(args, "--seconds") ?? "20");
        _log = new StreamWriter(Arg(args, "--log") ?? "barspike.log", false);
        if (software) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var w = new Window
        {
            Width = 320, Height = 40, Left = (SystemParameters.PrimaryScreenWidth - 320) / 2, Top = 8,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false,
            ShowActivated = false, AllowsTransparency = layered,
            Background = new SolidColorBrush(Color.FromRgb(255, 0, 255)), // magenta: easy to find in screenshots
            Content = new System.Windows.Controls.TextBlock { Text = "barspike", Foreground = Brushes.White, Margin = new Thickness(12, 10, 0, 0) },
        };
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            var ex = GetWindowLong(h, -20);
            ex |= 0x80 | 0x08000000; // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            if (click) ex |= 0x20 | 0x80000; // WS_EX_TRANSPARENT | WS_EX_LAYERED
            SetWindowLong(h, -20, ex);
            if (!noexclude)
            {
                var ok = SetWindowDisplayAffinity(h, 0x11); // WDA_EXCLUDEFROMCAPTURE
                Log($"SetWindowDisplayAffinity(EXCLUDEFROMCAPTURE) ok={ok} err={(ok ? 0 : Marshal.GetLastWin32Error())}");
            }
            GetWindowDisplayAffinity(h, out var a);
            Log($"hwnd=0x{h:x} affinity=0x{a:x} exstyle=0x{GetWindowLong(h, -20):x} layered={layered} software={software} clickthrough={click}");
        };
        w.Show();

        var start = DateTime.Now;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += (_, _) =>
        {
            SHQueryUserNotificationState(out var quns);
            var fg = GetForegroundWindow();
            GetWindowRect(fg, out var r);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(MonitorFromWindow(fg, 2), ref mi);
            var covers = r.L <= mi.rcMonitor.L && r.T <= mi.rcMonitor.T && r.R >= mi.rcMonitor.R && r.B >= mi.rcMonitor.B;
            var sb = new System.Text.StringBuilder(256); GetWindowText(fg, sb, 256);
            var cls = new System.Text.StringBuilder(256); GetClassName(fg, cls, 256);
            var p = Process.GetCurrentProcess(); p.Refresh();
            var cpu = p.TotalProcessorTime; var now = DateTime.Now;
            var pct = (cpu - _lastCpu).TotalMilliseconds / (now - _lastT).TotalMilliseconds / Environment.ProcessorCount * 100; _lastCpu = cpu; _lastT = now;
            Log($"quns={quns} fgCoversMonitor={covers} fg=\"{sb}\" class={cls} privateWS={PrivateWsMb():F1}MB ws={p.WorkingSet64 / 1048576.0:F1}MB privateBytes={p.PrivateMemorySize64 / 1048576.0:F1}MB cpu={pct:F2}%");
            if ((DateTime.Now - start).TotalSeconds >= seconds) app.Shutdown();
        };
        t.Start();
        app.Run();
        _log.Dispose();
    }

    static string? Arg(string[] a, string k) { var i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
}
