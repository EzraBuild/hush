using System.Reflection;

namespace Hush.Core;

/// <summary>Facts about the running build.</summary>
public static class AppInfo
{
    public const string Name = "Hush";

    /// <summary>The product version, e.g. "0.1.0".</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";
}
