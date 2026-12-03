using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace StarCitizenMobiGlass.App;

public sealed record LayoutPack(string Id, string Name, IReadOnlyList<PanelTemplate> Templates)
{
    public PanelTemplate Resolve(string? id) => Templates.FirstOrDefault(t => t.Id == id) ?? Templates[0];
}

public sealed class LayoutCatalog
{
    public static string UserDirectory => Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "Templates");
    public List<LayoutPack> Packs { get; } = [];
    public List<string> Warnings { get; } = [];

    public LayoutPack Resolve(string? id) => Packs.FirstOrDefault(p => p.Id == id) ?? Packs[0];

    public static LayoutCatalog Discover() => Discover(Path.Combine(AppContext.BaseDirectory, "Templates"), UserDirectory);

    public static LayoutCatalog Discover(string bundled, string user)
    {
        var catalog = new LayoutCatalog();
        var palette = Path.Combine(bundled, "palettes.xml");
        catalog.Packs.Add(ReadPack(Path.Combine(bundled, "default"), palette));
        catalog.Packs.Add(ReadPack(Path.Combine(bundled, "calibration"), palette));
        try
        {
            if (Directory.Exists(user))
                foreach (var folder in Directory.GetDirectories(user).Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (!File.Exists(Path.Combine(folder, "pack.xml"))) continue;
                    try
                    {
                        var pack = ReadPack(folder, palette);
                        if (catalog.Packs.Any(p => p.Id == pack.Id))
                            throw new InvalidDataException($"Duplicate pack ID '{pack.Id}'.");
                        catalog.Packs.Add(pack);
                    }
                    catch (Exception ex) when (IsPackError(ex))
                    {
                        catalog.Warnings.Add($"{Path.GetFileName(folder)}: {ex.Message}");
                    }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            catalog.Warnings.Add(ex.Message);
        }
        return catalog;
    }

    private static bool IsPackError(Exception ex) => ex is IOException or InvalidDataException or XmlException
        or ArgumentException or UnauthorizedAccessException;

    private static LayoutPack ReadPack(string folder, string palette)
    {
        var root = XElement.Load(Path.Combine(folder, "pack.xml"));
        if (root.Name != "pack" || (string?)root.Attribute("id") is not { Length: > 0 } id ||
            (string?)root.Attribute("name") is not { Length: > 0 } name)
            throw new InvalidDataException("pack.xml requires a pack ID and name.");
        var templates = new List<PanelTemplate>();
        foreach (var entry in root.Elements("template"))
        {
            var file = (string?)entry.Attribute("src") ?? "";
            if (file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !file.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Template src must name an XML file inside the pack folder.");
            var template = PanelTemplate.Load(Path.Combine(folder, file), palette);
            if (template.DesignWidth <= 0 || template.DesignHeight <= 0 || templates.Any(t => t.Id == template.Id))
                throw new InvalidDataException($"Invalid dimensions or duplicate template ID in {file}.");
            templates.Add(template);
        }
        if (templates.Count == 0) throw new InvalidDataException("A pack needs at least one base template.");
        return new LayoutPack(id, name, templates);
    }
}
