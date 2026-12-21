using Hush.App.Native;
using Hush.Core.Settings;
using Velopack;

namespace Hush.App;

public static class Program
{
    /// <summary>
    /// Velopack must run first: install, update and uninstall hooks run here and exit before any UI.
    /// See https://docs.velopack.io (WPF: App.xaml is a Page and Main is our own).
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                // Quit a running Hush and take it out of startup, so nothing points at deleted files.
                SingleInstance.AskRunningToQuit();
                new StartupRegistration().Set(false, Environment.ProcessPath ?? string.Empty);
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
