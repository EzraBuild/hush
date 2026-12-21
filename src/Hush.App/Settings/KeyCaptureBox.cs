using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Hush.Core.Mute;

namespace Hush.App.Settings;

/// <summary>
/// Click (or Enter/Space), then press the key combination. Esc cancels. Letters, digits and Space alone
/// are refused for the mute key, because they'd stop you typing them.
/// </summary>
internal sealed class KeyCaptureBox : Button
{
    private Hotkey? _value;
    private bool _capturing;

    public KeyCaptureBox()
    {
        // Implicit styles don't reach subclasses, so take the shared Button look explicitly.
        Style = (System.Windows.Style)FindResource(typeof(Button));
        MinWidth = 180;
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        FontFamily = (System.Windows.Media.FontFamily)FindResource("Mono");
        Click += (_, _) => Start();
        PreviewKeyDown += OnPreviewKeyDown;
        LostKeyboardFocus += (_, _) => Stop();
    }

    /// <summary>A single key (e.g. Right Ctrl) is allowed: for push-to-talk.</summary>
    public bool AllowSingleKey { get; init; }

    /// <summary>The user picked a key. Raised once per capture.</summary>
    public event Action<Hotkey>? Picked;

    /// <summary>The user pressed something that can't be used, with the reason.</summary>
    public event Action<string>? Refused;

    public Hotkey? Value
    {
        get => _value;
        set
        {
            _value = value;
            Show();
        }
    }

    private void Start()
    {
        _capturing = true;
        Content = "Press keys… (Esc to cancel)";
        AutomationProperties.SetHelpText(this, "Press the key combination you want, or Escape to cancel.");
    }

    private void Stop()
    {
        if (_capturing)
        {
            _capturing = false;
            Show();
        }
    }

    private void Show() => Content = _value?.ToString() ?? "Not set";

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturing)
        {
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            Stop();
            return;
        }

        var isModifier = key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
        if (isModifier && !AllowSingleKey)
        {
            return; // wait for the main key
        }

        var vk = KeyInterop.VirtualKeyFromKey(key);
        // Push keys are single keys (the hook watches one key), so modifiers are only read for the mute key.
        var modifiers = HotkeyModifiers.None;
        if (!isModifier && !AllowSingleKey)
        {
            var m = Keyboard.Modifiers;
            if (m.HasFlag(ModifierKeys.Control))
            {
                modifiers |= HotkeyModifiers.Ctrl;
            }

            if (m.HasFlag(ModifierKeys.Alt))
            {
                modifiers |= HotkeyModifiers.Alt;
            }

            if (m.HasFlag(ModifierKeys.Shift))
            {
                modifiers |= HotkeyModifiers.Shift;
            }

            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
            {
                modifiers |= HotkeyModifiers.Win;
            }
        }

        var hotkey = new Hotkey(modifiers, vk);
        if (Hotkey.KeyName(vk).StartsWith("Key ", StringComparison.Ordinal))
        {
            Refused?.Invoke("That key can't be used. Try a letter or F-key with Ctrl, Alt, Shift or Win.");
            return;
        }

        var typingKey = (vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9') || vk == 0x20 || vk == 0xC0;
        if (!AllowSingleKey && modifiers == HotkeyModifiers.None && typingKey)
        {
            Refused?.Invoke($"{hotkey} alone would stop you typing it. Add Ctrl, Alt, Shift or Win.");
            return;
        }

        _capturing = false;
        Value = hotkey;
        Picked?.Invoke(hotkey);
    }
}
