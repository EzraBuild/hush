using Hush.Core;

namespace Hush.Tests;

public class AppInfoTests
{
    [Fact]
    public void Version_is_a_plain_semver()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", AppInfo.Version);
    }
}
