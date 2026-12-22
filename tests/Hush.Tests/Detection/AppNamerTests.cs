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
        var namer = new AppNamer(_ => started, _ => { lookups++; return new AppIdentity(lookups == 1 ? "Zoom" : "?", null, false); }, _ => false);
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        started = null; // Zoom exited
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        Assert.Equal(1, lookups);
    }

    [Fact]
    public void A_live_process_whose_start_time_cannot_be_read_is_looked_up_again()
    {
        // Final review: a protected process on a reused PID must not inherit the old name.
        long? started = 100;
        var names = new Queue<string>(["Zoom", "Protected app"]);
        var namer = new AppNamer(_ => started, _ => new AppIdentity(names.Dequeue(), null, false), _ => true);
        Assert.Equal("Zoom", namer.Identify(4120).Name);
        started = null; // can't read it, but something is running on 4120
        Assert.Equal("Protected app", namer.Identify(4120).Name);
    }

    [Fact]
    public void A_protected_process_counts_as_running()
    {
        // #37: HasExited throws "access denied" for protected processes; that was read as "exited".
        var csrss = System.Diagnostics.Process.GetProcessesByName("csrss")[0];
        Assert.True(AppNamer.IsRunning((uint)csrss.Id));
        Assert.True(AppNamer.IsRunning((uint)Environment.ProcessId));
    }

    [Fact]
    public void An_exited_process_counts_as_gone()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit") { CreateNoWindow = true, UseShellExecute = false })!;
        process.WaitForExit();
        var id = (uint)process.Id;
        process.Dispose();
        Assert.False(AppNamer.IsRunning(id));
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
