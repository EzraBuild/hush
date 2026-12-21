using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Hush.App.Native;

/// <summary>One entry in the tray menu.</summary>
internal sealed record TrayMenuItem(string Text, Action? OnClick = null, bool Enabled = true, bool Checked = false, bool Separator = false)
{
    public static readonly TrayMenuItem Line = new(string.Empty, Separator: true);
}

/// <summary>
/// The notification-area icon, with Shell_NotifyIcon directly (no WinForms, to stay small).
/// Left click or Enter runs <c>onActivate</c>; right click, Shift+F10 or the menu key opens the menu.
/// Re-adds itself when Explorer restarts.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int WmApp = 0x8000;
    private const int CallbackMessage = WmApp + 1;
    private const int WmContextMenu = 0x007B;
    private const int WmLButtonUp = 0x0202;
    private const int NinSelect = 0x0400;
    private const int NinKeySelect = 0x0401;
    private const int NinBalloonTimeout = 0x0404;
    private const int NinBalloonUserClick = 0x0405;
    private const int WmSettingChange = 0x001A;
    private const int WmDpiChanged = 0x02E0;
    private const int WmClose = 0x0010;
    private const uint NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4;
    private const uint NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4, NifInfo = 0x10, NifShowTip = 0x80;

    private readonly HwndSource _window;
    private readonly uint _taskbarCreated;
    private readonly Func<IReadOnlyList<TrayMenuItem>> _menu;
    private readonly Action _onActivate;
    private IntPtr _icon;
    private TrayGlyph _glyph = TrayGlyph.Idle;
    private string _tip = "Hush";
    private bool _added;
    private Action? _onNotificationClick;

    /// <summary>Someone asked Hush to close (e.g. taskkill without /F, or an installer). Quit cleanly.</summary>
    public event Action? CloseRequested;

    public TrayIcon(Func<IReadOnlyList<TrayMenuItem>> menu, Action onActivate)
    {
        _menu = menu;
        _onActivate = onActivate;
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

        // A hidden top-level window (not message-only: those miss the TaskbarCreated broadcast).
        _window = new HwndSource(new HwndSourceParameters("Hush tray") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(WndProc);
        Add();
    }

    public void Update(TrayGlyph glyph, string tip)
    {
        _tip = tip.Length > 127 ? tip[..127] : tip;
        if (glyph != _glyph || _icon == IntPtr.Zero)
        {
            _glyph = glyph;
            RenderIcon();
        }

        var data = NewData(NifIcon | NifTip | NifShowTip);
        Shell_NotifyIcon(NimModify, ref data);
    }

    /// <summary>A Windows notification from the tray icon. Used sparingly. <paramref name="onClick"/> runs if it's clicked.</summary>
    public void Notify(string title, string text, Action? onClick = null)
    {
        _onNotificationClick = onClick;
        var data = NewData(NifInfo);
        data.InfoTitle = title.Length > 63 ? title[..63] : title;
        data.Info = text.Length > 255 ? text[..255] : text;
        data.InfoFlags = 0x1 | 0x20; // NIIF_INFO | NIIF_RESPECT_QUIET_TIME
        Shell_NotifyIcon(NimModify, ref data);
    }

    private void Add()
    {
        RenderIcon();
        var data = NewData(NifMessage | NifIcon | NifTip | NifShowTip);
        _added = Shell_NotifyIcon(NimAdd, ref data);
        data.VersionOrTimeout = 4; // NOTIFYICON_VERSION_4
        Shell_NotifyIcon(NimSetVersion, ref data);
    }

    private void RenderIcon()
    {
        var dpi = GetDpiForWindow(_window.Handle);
        var size = GetSystemMetricsForDpi(49 /* SM_CXSMICON */, dpi == 0 ? 96 : dpi);
        var next = IconRenderer.CreateIcon(_glyph, size <= 0 ? 16 : size, Theme.TaskbarIsLight());
        if (next == IntPtr.Zero)
        {
            return;
        }

        var old = _icon;
        _icon = next;
        if (old != IntPtr.Zero)
        {
            IconRenderer.DestroyIcon(old);
        }
    }

    private NotifyIconData NewData(uint flags) => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = _window.Handle,
        Id = 1,
        Flags = flags,
        CallbackMessage = CallbackMessage,
        Icon = _icon,
        Tip = _tip,
        Info = string.Empty,
        InfoTitle = string.Empty,
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            var evt = (int)((long)lParam & 0xFFFF);
            switch (evt)
            {
                case WmContextMenu:
                    ShowMenu((short)((long)wParam & 0xFFFF), (short)(((long)wParam >> 16) & 0xFFFF));
                    break;
                case NinSelect:
                case NinKeySelect:
                    _onActivate();
                    break;
                case WmLButtonUp:
                    break;
                case NinBalloonUserClick:
                    var click = _onNotificationClick;
                    _onNotificationClick = null;
                    click?.Invoke();
                    break;
                case NinBalloonTimeout:
                    _onNotificationClick = null;
                    break;
            }

            handled = true;
        }
        else if (msg == WmClose)
        {
            handled = true;
            CloseRequested?.Invoke();
        }
        else if (msg == _taskbarCreated)
        {
            // Explorer restarted: our icon is gone.
            _added = false;
            Add();
        }
        else if (msg == WmSettingChange || msg == WmDpiChanged)
        {
            RenderIcon();
            if (_added)
            {
                var data = NewData(NifIcon);
                Shell_NotifyIcon(NimModify, ref data);
            }
        }

        return IntPtr.Zero;
    }

    private void ShowMenu(int x, int y)
    {
        var items = _menu();
        var menu = CreatePopupMenu();
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Separator)
                {
                    AppendMenu(menu, 0x800 /* MF_SEPARATOR */, UIntPtr.Zero, null);
                    continue;
                }

                uint flags = 0;
                if (!item.Enabled || item.OnClick is null)
                {
                    flags |= 0x1; // MF_GRAYED
                }

                if (item.Checked)
                {
                    flags |= 0x8; // MF_CHECKED
                }

                AppendMenu(menu, flags, (UIntPtr)(uint)(i + 1), item.Text);
            }

            // Required so the menu closes when the user clicks elsewhere.
            SetForegroundWindow(_window.Handle);
            var chosen = TrackPopupMenuEx(menu, 0x0100 /* TPM_RETURNCMD */ | 0x0002 /* TPM_RIGHTBUTTON */, x, y, _window.Handle, IntPtr.Zero);
            PostMessage(_window.Handle, 0, IntPtr.Zero, IntPtr.Zero);
            if (chosen > 0 && chosen <= items.Count)
            {
                items[chosen - 1].OnClick?.Invoke();
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        var data = NewData(0);
        Shell_NotifyIcon(NimDelete, ref data);
        if (_icon != IntPtr.Zero)
        {
            IconRenderer.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }

        _window.RemoveHook(WndProc);
        _window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint VersionOrTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")]
    private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr parameters);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
