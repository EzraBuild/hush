namespace Hush.Core.Mute;

/// <summary>Modifier keys, with the same values as RegisterHotKey's MOD_ flags.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Ctrl = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>A key combination, e.g. Win+Shift+A. <see cref="Key"/> is a Windows virtual-key code.</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, int Key)
{
    /// <summary>
    /// Ctrl+Alt+Shift+M: "M" for mute, and free on a stock Windows 11 25H2 PC, where Win+Shift+A,
    /// Win+Alt+K (Windows' own call mute), Ctrl+Alt+M and Win+Alt+M are already registered.
    /// Four keys is deliberate: an accidental unmute is worse than a slightly longer chord.
    /// </summary>
    public static readonly Hotkey DefaultToggle = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'M');

    /// <summary>Right Ctrl: easy to hold, rarely used alone.</summary>
    public static readonly Hotkey DefaultPushToTalk = new(HotkeyModifiers.None, 0xA3);

    /// <summary>Offered in order when the chosen hotkey is taken.</summary>
    public static readonly IReadOnlyList<Hotkey> Alternatives =
    [
        new(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'M'),
        new(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x7B), // F12
        new(HotkeyModifiers.Win, 0x73), // F4
        new(HotkeyModifiers.None, 0x13), // Pause
        new(HotkeyModifiers.Win | HotkeyModifiers.Shift, 'A'),
    ];

    private static readonly Dictionary<int, string> Names = BuildNames();

    public override string ToString()
    {
        // Windows' own order: "Win+Shift+S", "Ctrl+Alt+Del".
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    public static string KeyName(int key) => Names.TryGetValue(key, out var name) ? name : $"Key {key}";

    /// <summary>Parses "Win+Shift+A", "Ctrl+Alt+F9", "Right Ctrl". Returns null when it isn't a valid hotkey.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Key names can contain spaces ("Right Ctrl") but never '+', so split on '+'.
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control":
                    modifiers |= HotkeyModifiers.Ctrl;
                    break;
                case "alt":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "shift":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case "win" or "windows":
                    modifiers |= HotkeyModifiers.Win;
                    break;
                default:
                    return null;
            }
        }

        var keyText = parts.Length > 0 ? parts[^1] : string.Empty;
        foreach (var (code, name) in Names)
        {
            if (string.Equals(name, keyText, StringComparison.OrdinalIgnoreCase))
            {
                return new Hotkey(modifiers, code);
            }
        }

        return null;
    }

    private static Dictionary<int, string> BuildNames()
    {
        var names = new Dictionary<int, string>();
        for (var c = 'A'; c <= 'Z'; c++)
        {
            names[c] = c.ToString();
        }

        for (var d = '0'; d <= '9'; d++)
        {
            names[d] = d.ToString();
        }

        for (var f = 1; f <= 24; f++)
        {
            names[0x6F + f] = $"F{f}";
        }

        names[0x13] = "Pause";
        names[0x20] = "Space";
        names[0x91] = "Scroll Lock";
        names[0x2D] = "Insert";
        names[0x24] = "Home";
        names[0x23] = "End";
        names[0x21] = "Page Up";
        names[0x22] = "Page Down";
        names[0xC0] = "`";
        names[0xA2] = "Left Ctrl";
        names[0xA3] = "Right Ctrl";
        names[0xA4] = "Left Alt";
        names[0xA5] = "Right Alt";
        names[0xA0] = "Left Shift";
        names[0xA1] = "Right Shift";
        names[0x14] = "Caps Lock";
        return names;
    }
}
