using System.IO;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public sealed class AppSettings
{
    public string? LeftDisplay { get; set; }
    public string? RightDisplay { get; set; }
    public PanelPlacement? LeftPlacement { get; set; }
    public PanelPlacement? RightPlacement { get; set; }
    public int LeftRotation { get; set; }
    public int RightRotation { get; set; }
}

public sealed record PanelPlacement(int X, int Y, int Size)
{
    public static DisplayInfo Resolve(DisplayInfo display, PanelPlacement? placement)
    {
        if (placement is null) return display;
        var (x, y, size) = placement;
        if (size <= 0 || x < 0 || y < 0 || x > display.Width - size || y > display.Height - size)
            throw new ArgumentException($"Panel must fit within {display.DisplayLabel}.");
        return display with { X = display.X + x, Y = display.Y + y, Width = size, Height = size };
    }

    public static void CheckPair(DisplayInfo left, DisplayInfo right)
    {
        if (left.DeviceName == right.DeviceName && left.X < right.X + right.Width &&
            right.X < left.X + left.Width && left.Y < right.Y + right.Height && right.Y < left.Y + left.Height)
            throw new ArgumentException("Choose separate panel areas when sharing a display.");
    }
}

public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StarCitizenMobiGlass",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
