using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Hush.Core.Mute;

namespace Hush.App.Native;

/// <summary>Registers system-wide hotkeys with RegisterHotKey, and finds out when one is taken.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private const int ToggleId = 1;
    private readonly HwndSource _window;
    private Action<long>? _onToggle;

    public HotkeyManager()
    {
        _window = new HwndSource(new HwndSourceParameters("Hush hotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(WndProc);
    }

    public Hotkey? Current { get; private set; }

    /// <summary>Registers the toggle hotkey. Returns null on success, or a reason it failed.</summary>
    public string? RegisterToggle(Hotkey hotkey, Action<long> onPressed)
    {
        UnregisterToggle();
        _onToggle = onPressed;
        if (RegisterHotKey(_window.Handle, ToggleId, (uint)hotkey.Modifiers | ModNoRepeat, (uint)hotkey.Key))
        {
            Current = hotkey;
            return null;
        }

        var error = Marshal.GetLastWin32Error();
        return error == ErrorHotkeyAlreadyRegistered
            ? $"{hotkey} is already used by another app or by Windows."
            : $"{hotkey} couldn't be registered (error {error}).";
    }

    public void UnregisterToggle()
    {
        if (Current is not null)
        {
            UnregisterHotKey(_window.Handle, ToggleId);
            Current = null;
        }
    }

    /// <summary>The first alternative hotkey that is free right now, or null.</summary>
    public Hotkey? SuggestFree(Hotkey? except)
    {
        const int probeId = 99;
        foreach (var candidate in Hotkey.Alternatives)
        {
            if (candidate == except || candidate == Current)
            {
                continue;
            }

            if (RegisterHotKey(_window.Handle, probeId, (uint)candidate.Modifiers | ModNoRepeat, (uint)candidate.Key))
            {
                UnregisterHotKey(_window.Handle, probeId);
                return candidate;
            }
        }

        return null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && (int)wParam == ToggleId)
        {
            handled = true;
            _onToggle?.Invoke(Stopwatch.GetTimestamp());
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterToggle();
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
