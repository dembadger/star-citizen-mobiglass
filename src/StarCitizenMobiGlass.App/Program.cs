using Velopack;
using System.IO;

namespace StarCitizenMobiGlass.App;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();
        using var instance = new Mutex(initiallyOwned: true, @"Local\SettWorx.Azimuth", out var firstInstance);
        if (!firstInstance)
        {
            System.Windows.MessageBox.Show("Azimuth is already running. If the window is hidden, open it from the system tray.",
                "Azimuth");
            return;
        }

        try { UserData.Migrate(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show($"Azimuth could not migrate your settings.\n\n{error.Message}", "Azimuth");
            return;
        }
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
