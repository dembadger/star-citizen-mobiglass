using System.Windows;
using System.Windows.Forms;

namespace StarCitizenMobiGlass.App;

public sealed record DisplayInfo(
    string DeviceName,
    string Details,
    string Orientation,
    Visibility PrimaryVisibility,
    int X,
    int Y,
    int Width,
    int Height,
    bool IsPrimary)
{
    public string DisplayLabel => $"{DeviceName} · {Width} × {Height} · {Orientation}";
}

public static class DisplayDiscovery
{
    public static IReadOnlyList<DisplayInfo> GetDisplays() =>
        Screen.AllScreens
            .OrderByDescending(screen => screen.Primary)
            .ThenBy(screen => screen.DeviceName, StringComparer.OrdinalIgnoreCase)
            .Select(screen =>
            {
                var bounds = screen.Bounds;
                var orientation = bounds.Width == bounds.Height
                    ? "Square"
                    : bounds.Width > bounds.Height ? "Landscape" : "Portrait";
                return new DisplayInfo(
                    screen.DeviceName,
                    $"{bounds.Width} × {bounds.Height} · {orientation} · origin {bounds.X}, {bounds.Y}",
                    orientation,
                    screen.Primary ? Visibility.Visible : Visibility.Collapsed,
                    bounds.X, bounds.Y, bounds.Width, bounds.Height, screen.Primary);
            })
            .ToArray();
}
