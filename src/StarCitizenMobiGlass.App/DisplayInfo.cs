namespace StarCitizenMobiGlass.App;

public sealed record DisplayInfo(
    string DeviceName,
    string Bounds,
    string Orientation,
    bool IsPrimary);

public static class DisplayDiscovery
{
    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        return System.Windows.Forms.Screen.AllScreens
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
                    $"{bounds.X}, {bounds.Y}  •  {bounds.Width} × {bounds.Height}",
                    orientation,
                    screen.Primary);
            })
            .ToArray();
    }
}
