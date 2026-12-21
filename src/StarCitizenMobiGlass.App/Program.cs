using Velopack;
using System.IO;

namespace StarCitizenMobiGlass.App;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();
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
