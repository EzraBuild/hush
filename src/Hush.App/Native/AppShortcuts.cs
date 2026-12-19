using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Hush.Core.Diagnostics;

namespace Hush.App.Native;

/// <summary>
/// Optional and off by default: after Hush mutes the mic, also press the meeting app's own mute shortcut so
/// its button matches. These shortcuts toggle and only work in the focused window, so this can drift out of
/// step; the system mute stays the source of truth. Only windows whose title clearly says "meeting" are used,
/// so a stray Ctrl+D never lands in an ordinary tab.
/// </summary>
internal static class AppShortcuts
{
    private const ushort VkControl = 0x11, VkShift = 0x10, VkMenu = 0x12, VkSpace = 0x20, VkLWin = 0x5B, VkRWin = 0x5C;

    // Documented shortcuts: Zoom Alt+A, Teams Ctrl+Shift+M, Meet Ctrl+D, Slack huddle Ctrl+Shift+Space.
    private static readonly (string Exe, Func<string, bool> IsMeetingWindow, ushort[] Keys)[] Targets =
    [
        ("zoom.exe", t => t.Contains("Zoom Meeting", StringComparison.OrdinalIgnoreCase), [VkMenu, 'A']),
        ("ms-teams.exe", t => t.Contains("Meeting", StringComparison.OrdinalIgnoreCase) || t.Contains("Call", StringComparison.OrdinalIgnoreCase), [VkControl, VkShift, 'M']),
        ("chrome.exe", t => t.StartsWith("Meet - ", StringComparison.Ordinal), [VkControl, 'D']),
        ("msedge.exe", t => t.StartsWith("Meet - ", StringComparison.Ordinal), [VkControl, 'D']),
        ("slack.exe", t => t.Contains("Huddle", StringComparison.OrdinalIgnoreCase), [VkControl, VkShift, VkSpace]),
    ];

    /// <summary>Presses the mute shortcut in each open meeting window. Returns how many windows got it.</summary>
    public static async Task<int> PressAsync()
    {
        // The user's hotkey (e.g. Win+Shift+A) may still be held; wait for its modifiers to come up.
        var waited = Stopwatch.StartNew();
        while (AnyModifierDown() && waited.ElapsedMilliseconds < 1500)
        {
            await Task.Delay(15);
        }

        if (AnyModifierDown())
        {
            Log.Warn("Skipped the app's own mute key: modifier keys were still held");
            return 0;
        }

        var previous = GetForegroundWindow();
        var sent = 0;
        foreach (var (window, keys) in FindMeetingWindows())
        {
            if (!SetForegroundWindow(window))
            {
                continue;
            }

            await Task.Delay(40);
            if (GetForegroundWindow() == window)
            {
                Send(keys);
                sent++;
                await Task.Delay(40);
            }
        }

        if (previous != IntPtr.Zero)
        {
            SetForegroundWindow(previous);
        }

        Log.Info($"Pressed the app's own mute key in {sent} window(s)");
        return sent;
    }

    private static List<(IntPtr Window, ushort[] Keys)> FindMeetingWindows()
    {
        var found = new List<(IntPtr, ushort[])>();
        var exeByPid = new Dictionary<uint, string>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
            {
                return true;
            }

            GetWindowThreadProcessId(hwnd, out var pid);
            if (!exeByPid.TryGetValue(pid, out var exe))
            {
                try
                {
                    exe = Path.GetFileName(Process.GetProcessById((int)pid).MainModule?.FileName ?? string.Empty);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    exe = string.Empty;
                }

                exeByPid[pid] = exe;
            }

            var sb = new StringBuilder(512);
            GetWindowText(hwnd, sb, sb.Capacity);
            var title = sb.ToString();
            foreach (var target in Targets)
            {
                if (string.Equals(exe, target.Exe, StringComparison.OrdinalIgnoreCase) && target.IsMeetingWindow(title))
                {
                    found.Add((hwnd, target.Keys));
                    break;
                }
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool AnyModifierDown() =>
        new[] { VkControl, VkShift, VkMenu, VkLWin, VkRWin }.Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0);

    private static void Send(ushort[] keys)
    {
        var inputs = new List<Input>();
        inputs.AddRange(keys.Select(k => Key(k, up: false)));
        inputs.AddRange(keys.Reverse().Select(k => Key(k, up: true)));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Input>());
    }

    private static Input Key(ushort vk, bool up) => new()
    {
        Type = 1, // INPUT_KEYBOARD
        Keyboard = new KeyboardInput { VirtualKey = vk, Flags = up ? 0x2u : 0u },
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public KeyboardInput Keyboard;
        private readonly long _padding; // INPUT's union is as big as MOUSEINPUT
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
