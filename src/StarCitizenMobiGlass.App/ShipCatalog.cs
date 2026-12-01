using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public sealed record ShipDefinition(string Name, string? Image, string? ShieldLayout = null, string? ShieldType = null, string? Kind = null)
{
    public string ResolvedShieldLayout => (ShieldType ?? ShieldLayout)?.ToLowerInvariant() switch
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
        void Add(string classId, JsonElement element)
        {
            try
            {
                var ship = element.Deserialize<ShipDefinition>(options);
                if (ship == null || string.IsNullOrWhiteSpace(ship.Name) || string.IsNullOrWhiteSpace(classId))
                    throw new JsonException("A class ID and display name are required.");
                if (ship.Image is string image && (Path.GetFileName(image) != image ||
                    image.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !Path.GetExtension(image).Equals(".png", StringComparison.OrdinalIgnoreCase)))
                    throw new JsonException("Use a PNG filename from the same folder.");
                ships[classId] = ship;
            }
            catch (JsonException ex)
            {
                Trace.TraceWarning("Skipping ship {0}: {1}", classId, ex.Message);
            }
        }

        // Load the central catalog last so an upgrade wins over old stock files.
        foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json")
            .OrderBy(path => string.Equals(Path.GetFileName(path), "ships.json", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(path));
                if (string.Equals(Path.GetFileName(path), "ships.json", StringComparison.OrdinalIgnoreCase))
                {
                    if (json.RootElement.ValueKind != JsonValueKind.Object)
                        throw new JsonException("Expected an object keyed by telemetry class.");
                    foreach (var entry in json.RootElement.EnumerateObject())
                        Add(entry.Name, entry.Value);
                }
                else
                {
                    Add(Path.GetFileNameWithoutExtension(path), json.RootElement);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Skipping ship file {0}: {1}", path, ex.Message);
            }
        }
        return ships;
    }
}
