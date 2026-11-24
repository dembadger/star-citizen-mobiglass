using System.IO;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public sealed class AppSettings
{
    public PageBinding? LeftNextPage { get; set; }
    public PageBinding? RightNextPage { get; set; }
    public string? LeftDisplay { get; set; }
    public string? RightDisplay { get; set; }
    public PanelPlacement? LeftPlacement { get; set; }
    public PanelPlacement? RightPlacement { get; set; }
    public bool? LeftFullscreen { get; set; }
    public bool? RightFullscreen { get; set; }
    public int LeftRotation { get; set; }
    public int RightRotation { get; set; }
}

public sealed record PanelPlacement(int X, int Y, int Size)
{
    public static bool DefaultFullscreen(DisplayInfo display, PanelPlacement? placement) =>
        placement is null && Math.Min(display.Width, display.Height) == 768 && Math.Max(display.Width, display.Height) == 1024;

    public static DisplayInfo Resolve(DisplayInfo display, PanelPlacement? placement, bool fullscreen, bool rightPanel)
    {
        if (fullscreen) return display;
        if (placement is null)
        {
            int side = Math.Max(1, Math.Min(600, Math.Min(display.Width / 2, display.Height * 3 / 4)));
            placement = new PanelPlacement(rightPanel ? display.Width - side : 0, (display.Height - side) / 2, side);
        }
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
