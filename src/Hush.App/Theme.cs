using System.Windows.Media;
using Microsoft.Win32;

namespace Hush.App;

/// <summary>Hush's palette: near-black and white, with one accent that means "you're live".</summary>
internal static class Theme
{
    public static readonly Color Ink = Color.FromRgb(0x05, 0x05, 0x05);
    public static readonly Color Paper = Color.FromRgb(0xFA, 0xFA, 0xFA);
    public static readonly Color Accent = Color.FromRgb(0xFF, 0x4F, 0x2E);

    /// <summary>True when apps use the light theme (Settings > Personalization > Colors).</summary>
    public static bool AppsUseLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
    }

    /// <summary>True when the taskbar uses the light theme (tray icons must then be dark).</summary>
    public static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
    }
}
