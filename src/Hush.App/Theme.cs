using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Hush.App;

/// <summary>Hush's palette: near-black and white, with one accent that means "you're live".</summary>
internal static class Theme
{
    public static readonly Color Ink = Color.FromRgb(0x05, 0x05, 0x05);
    public static readonly Color Paper = Color.FromRgb(0xFA, 0xFA, 0xFA);
    public static readonly Color Accent = Color.FromRgb(0xFF, 0x4F, 0x2E);

    /// <summary>Switches the shared window brushes (Styles.xaml) between dark and light.</summary>
    public static void Apply(ResourceDictionary resources, bool light)
    {
        void Set(string key, string color) => resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        Set("Bg", light ? "#FAFAFA" : "#050505");
        Set("Panel", light ? "#FFFFFF" : "#0C0C0C");
        Set("Hair", light ? "#DCDCDC" : "#262626");
        Set("Text", light ? "#050505" : "#FFFFFF");
        Set("Dim", light ? "#5F5F5F" : "#8A8A8A");
        Set("Accent", light ? "#C8341A" : "#FF4F2E");
        Set("Inverse", light ? "#FAFAFA" : "#050505");
    }

    public static bool IsLight(Hush.Core.Settings.ThemeChoice choice) => choice switch
    {
        Hush.Core.Settings.ThemeChoice.Light => true,
        Hush.Core.Settings.ThemeChoice.Dark => false,
        _ => AppsUseLightTheme(),
    };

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
