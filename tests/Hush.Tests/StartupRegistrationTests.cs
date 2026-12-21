using Hush.Core.Settings;
using Microsoft.Win32;

namespace Hush.Tests;

public sealed class StartupRegistrationTests : IDisposable
{
    private readonly string _key = @"Software\HushTests\" + Guid.NewGuid().ToString("N");
    private const string Exe = @"C:\Users\Someone\AppData\Local\Hush\current\Hush.exe";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    [Fact]
    public void Command_is_quoted_and_marked_as_startup()
    {
        Assert.Equal("\"C:\\Program Files\\Hush\\Hush.exe\" --startup", StartupRegistration.CommandFor(@"C:\Program Files\Hush\Hush.exe"));
    }

    [Fact]
    public void Turning_on_and_off_writes_and_removes_the_value()
    {
        var startup = new StartupRegistration(_key);
        Assert.False(startup.IsRegistered(Exe));
        Assert.True(startup.Set(true, Exe));
        Assert.True(startup.IsRegistered(Exe));
        using (var key = Registry.CurrentUser.OpenSubKey(_key))
        {
            Assert.Equal(StartupRegistration.CommandFor(Exe), key!.GetValue("Hush"));
        }

        Assert.True(startup.Set(false, Exe));
        Assert.False(startup.IsRegistered(Exe));
        Assert.True(startup.Set(false, Exe)); // already off: still fine
    }

    [Fact]
    public void A_stale_path_counts_as_not_registered()
    {
        var startup = new StartupRegistration(_key);
        startup.Set(true, @"C:\Old\Hush.exe");
        Assert.False(startup.IsRegistered(Exe));
    }
}
