using System.Runtime.CompilerServices;
using Hush.Core.Diagnostics;

namespace Hush.Tests;

internal static class TestSetup
{
    /// <summary>Tests must never write into the real %LOCALAPPDATA%\Hush\logs of the person running them.</summary>
    [ModuleInitializer]
    internal static void KeepLogsOutOfTheUsersFolder() =>
        Log.UseFolder(Path.Combine(Path.GetTempPath(), "hush-tests-logs"));
}
