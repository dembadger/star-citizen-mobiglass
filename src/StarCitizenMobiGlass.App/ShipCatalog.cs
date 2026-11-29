using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public sealed record ShipDefinition(string Name, string? Image, string? ShieldLayout = null)
{
    public string ResolvedShieldLayout => ShieldLayout?.ToLowerInvariant() switch
    {
        "bubble" => "bubble",
        "quadrant" => "quadrant",
        _ => "unknown"
    };
}

public static class ShipCatalog
{
    public static string DirectoryPath { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "Ships");
    private static readonly Lazy<IReadOnlyDictionary<string, ShipDefinition>> Catalog = new(Load);
    public static IReadOnlyDictionary<string, ShipDefinition> Ships => Catalog.Value;

    public static ShipDefinition? Find(string? classId) =>
        classId != null && Ships.TryGetValue(classId, out var ship) ? ship : null;

    private static IReadOnlyDictionary<string, ShipDefinition> Load()
    {
        var ships = new Dictionary<string, ShipDefinition>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(DirectoryPath)) return ships;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json"))
        {
            try
            {
                var ship = JsonSerializer.Deserialize<ShipDefinition>(File.ReadAllText(path), options);
                if (ship == null || string.IsNullOrWhiteSpace(ship.Name))
                    throw new JsonException("A display name is required.");
                if (ship.Image is string image && (Path.GetFileName(image) != image ||
                    image.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !Path.GetExtension(image).Equals(".png", StringComparison.OrdinalIgnoreCase)))
                    throw new JsonException("Use a PNG filename from the same folder.");
                ships[Path.GetFileNameWithoutExtension(path)] = ship;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Skipping ship definition {0}: {1}", path, ex.Message);
            }
        }
        return ships;
    }
}
