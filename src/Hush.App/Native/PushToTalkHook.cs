using System.Diagnostics;
using System.Runtime.InteropServices;
using Hush.Core.Diagnostics;
using Hush.Core.Mute;

namespace Hush.App.Native;

/// <summary>
/// Watches one key going down and up anywhere in Windows (WH_KEYBOARD_LL), for push-to-talk. Only observes:
/// the key still reaches the app you're typing in. The callback must return fast or Windows drops the hook,
/// so it only forwards.
/// </summary>
internal sealed class PushToTalkHook : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100, WmKeyUp = 0x0101, WmSysKeyDown = 0x0104, WmSysKeyUp = 0x0105;
    private readonly HookProc _proc; // keep alive: the hook holds only a native pointer to it
    private readonly IntPtr _hook;
    private readonly int _key;
    private readonly Action<long> _down;
    private readonly Action<long> _up;
    private bool _isDown;

    public PushToTalkHook(Hotkey key, Action<long> down, Action<long> up)
    {
        _key = key.Key;
        _down = down;
        _up = up;
        _proc = Callback;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            Log.Error($"Push-to-talk key couldn't be watched (error {Marshal.GetLastWin32Error()})");
        }
    }

    public bool Working => _hook != IntPtr.Zero;

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var vk = Marshal.ReadInt32(lParam);
            if (vk == _key)
            {
                var msg = (int)wParam;
                if ((msg == WmKeyDown || msg == WmSysKeyDown) && !_isDown)
                {
                    _isDown = true;
                    _down(Stopwatch.GetTimestamp());
                }
                else if ((msg == WmKeyUp || msg == WmSysKeyUp) && _isDown)
                {
                    _isDown = false;
                    _up(Stopwatch.GetTimestamp());
                }
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
        }
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
