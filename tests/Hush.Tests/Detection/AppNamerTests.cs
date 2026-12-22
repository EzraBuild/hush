using Hush.Core.Detection;

namespace Hush.Tests.Detection;

public class AppNamerTests
{
    [Fact]
    public void Same_process_is_looked_up_once()
    {
        var lookups = 0;
        var namer = new AppNamer(_ => 100, pid => { lookups++; return new AppIdentity("Zoom", "Zoom.exe", false); });
        namer.Identify(4120);
        namer.Identify(4120);
        Assert.Equal(1, lookups);
    }

    [Fact]
    public void An_app_that_just_exited_keeps_its_name()
    {
        // Second review: once a process has exited its start time can't be read, which missed the cache.
        long? started = 100;
        var lookups = 0;
        var namer = new AppNamer(_ => started, _ => { lookups++; return new AppIdentity(lookups == 1 ? "Zoom" : "?", null, false); });
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        started = null; // Zoom exited
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        Assert.Equal(1, lookups);
    }

    [Fact]
    public void A_reused_process_id_is_looked_up_again()
    {
        // Review finding: Discord inherited Zoom's cached name after Windows reused the PID.
        long? started = 100;
        var names = new Queue<string>(["Zoom", "Discord"]);
        var namer = new AppNamer(_ => started, _ => new AppIdentity(names.Dequeue(), null, false));
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        started = 200; // Zoom exited; a new process got PID 4120
        Assert.Equal("Discord", namer.Identify(4120).Name);
    }
}
