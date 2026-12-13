using System.Runtime.InteropServices;
using System.Text;
using Hush.Core.Interop;

namespace Hush.Core.Detection;

/// <summary>Reads browser window titles to tell Meet, Teams or Zoom apart from "Chrome". Titles are never stored or logged.</summary>
public static class BrowserTabs
{
    /// <summary>"Meet", "Teams", "Zoom" or null, from the visible windows of processes running <paramref name="exeName"/>.</summary>
    public static string? MeetingIn(string exeName)
    {
        var titles = new List<string>();
        var exeByPid = new Dictionary<uint, string?>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindowTextLength(hwnd) == 0)
            {
                return true;
            }

            GetWindowThreadProcessId(hwnd, out var pid);
            if (!exeByPid.TryGetValue(pid, out var exe))
            {
                var (path, _) = Win32Process.Query(pid);
                exe = path is null ? null : Path.GetFileName(path);
                exeByPid[pid] = exe;
            }

            if (string.Equals(exe, exeName, StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder(512);
                if (GetWindowText(hwnd, sb, sb.Capacity) > 0)
                {
                    titles.Add(sb.ToString());
                }
            }

            return true;
        }, IntPtr.Zero);

        return MeetingHints.FromWindowTitles(titles);
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
}
