using System.IO;

namespace StarCitizenMobiGlass.App;

internal static class UserData
{
    private static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string DirectoryPath => Path.Combine(LocalData, "SettWorx", "Azimuth");

    internal static void Migrate()
    {
        var legacy = Path.Combine(LocalData, "StarCitizenMobiGlass");
        if (Directory.Exists(DirectoryPath) || !Directory.Exists(legacy)) return;

        var staging = DirectoryPath + ".migration-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            var settings = Path.Combine(legacy, "settings.json");
            if (File.Exists(settings)) File.Copy(settings, Path.Combine(staging, "settings.json"));
            foreach (var name in new[] { "FleetLink", "Templates" })
            {
                var source = Path.Combine(legacy, name);
                if (!Directory.Exists(source)) continue;
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                    IgnoreInaccessible = false
                };
                foreach (var file in Directory.EnumerateFiles(source, "*", options))
                {
                    var target = Path.Combine(staging, name, Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
            }
            try { Directory.Move(staging, DirectoryPath); }
            catch (IOException) when (Directory.Exists(DirectoryPath)) { }
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
