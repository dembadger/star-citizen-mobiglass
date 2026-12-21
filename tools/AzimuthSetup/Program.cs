using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using StarCitizenMobiGlass.App;

var silent = args.Contains("--silent", StringComparer.Ordinal);
try
{
    UserData.Migrate();
    var setup = Path.Combine(Path.GetTempPath(), $"Azimuth-{Guid.NewGuid():N}-Setup.exe");
    try
    {
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("VelopackSetup.exe")!)
        using (var output = new FileStream(setup, FileMode.CreateNew))
            source.CopyTo(output);

        var start = new ProcessStartInfo(setup) { UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Windows could not launch the installer.");
        process.WaitForExit();
        return process.ExitCode;
    }
    finally
    {
        if (File.Exists(setup))
        {
            try { File.Delete(setup); }
            catch (IOException) { }
        }
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    if (!silent) MessageBox(IntPtr.Zero, error.Message, "Azimuth Setup", 0x10);
    return 1;
}

[DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
static extern int MessageBox(IntPtr window, string text, string caption, uint type);
