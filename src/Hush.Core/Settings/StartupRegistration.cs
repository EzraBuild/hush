using Microsoft.Win32;

namespace Hush.Core.Settings;

/// <summary>Start with Windows, through the user's own Run key (no admin, easy to see in Task Manager > Startup).</summary>
public sealed class StartupRegistration
{
    public const string ValueName = "Hush";
    private readonly string _keyPath;

    public StartupRegistration(string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run")
    {
        _keyPath = keyPath;
    }

    /// <summary>The Run value for an exe: quoted, so paths with spaces work.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" --startup";

    public bool IsRegistered(string exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(ValueName) is string value && string.Equals(value, CommandFor(exePath), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Adds or removes Hush from startup. Returns false if the registry refused.</summary>
    public bool Set(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);
            if (enabled)
            {
                key.SetValue(ValueName, CommandFor(exePath), RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Diagnostics.Log.Error("Couldn't change 'start with Windows'", ex);
            return false;
        }
    }
}
