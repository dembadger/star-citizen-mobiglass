using System.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace StarCitizenMobiGlass.App;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Startup += (_, _) => _ = Task.Run(CheckForUpdateAsync);
        app.Run();
    }

    private static async Task CheckForUpdateAsync()
    {
        try
        {
            var source = new GithubSource("https://github.com/dembadger/star-citizen-mobiglass", null, true);
            var manager = new UpdateManager(source);
            if (!manager.IsInstalled) return;
            var update = await manager.CheckForUpdatesAsync();
            if (update != null) await manager.DownloadUpdatesAsync(update);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Release candidate update check failed: {0}", error.Message);
        }
    }
}
