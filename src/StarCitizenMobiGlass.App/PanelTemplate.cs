using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace StarCitizenMobiGlass.App;

public sealed record PanelTemplate(
    string Id,
    int DesignWidth,
    int DesignHeight,
    string Background,
    IReadOnlyList<PanelState> States)
{
    public Dictionary<string, string> DefaultPalette { get; init; } = new();
    private Dictionary<string, Dictionary<string, string>> ManufacturerPalettes { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Palette(string? maker, string? shipClass)
    {
        if (maker != null && ManufacturerPalettes.TryGetValue(maker.Trim(), out var palette)) return palette;
        return ManufacturerPalettes.GetValueOrDefault(shipClass?.Split('_', 2)[0] ?? "") ?? DefaultPalette;
    }

    public bool FullBleed { get; init; }
    public string Name { get; init; } = Id;
    public string DisplayLabel => $"{Name} ({DesignWidth} × {DesignHeight})";

    public string Accent(string? maker, string? shipClass) => Palette(maker, shipClass)["accent"];

    public static PanelTemplate Load(string path, string? sharedPalette = null)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(path, settings);
        var root = XDocument.Load(reader).Root ?? throw new InvalidDataException("Panel template has no root element.");
        if (root.Name != "panel") throw new InvalidDataException("Panel template root must be <panel>.");

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        XElement ReadReference(string relative, string expectedRoot)
        {
            var parts = relative.Replace('\\', '/').Split('/');
            if (parts.Any(part => part is "" or "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new InvalidDataException($"Expected a relative template filename: '{relative}'.");
            using var input = XmlReader.Create(Path.Combine(directory, relative), settings);
            var element = XDocument.Load(input).Root;
            return element?.Name == expectedRoot ? element :
                throw new InvalidDataException($"Expected <{expectedRoot}> in '{relative}'.");
        }

        var source = root;
        if ((string?)root.Attribute("catalog") is { } catalog)
        {
            if (catalog.Length == 0 || catalog != Path.GetFileName(catalog) || catalog.Contains(':'))
                throw new InvalidDataException("Catalog must name a file in the panel template directory.");
            source = ReadReference(catalog, "catalog");
        }
        var palettes = (string?)source.Attribute("palettes") is { } palettePath
            ? ReadReference(palettePath, "palettes")
            : sharedPalette != null && source.Element("palette") == null && !source.Elements("default").Any(e => e.Attribute("state") == null) && source.Attribute("defaultAccent") == null
                ? XElement.Load(sharedPalette) : source;
        var defaults = root.Elements("default").ToDictionary(item => Required(item, "state"), item => Required(item, "page"));
        var states = source.Elements("state").Select(state =>
        {
            var pages = state.Elements("page").Select(reference =>
            {
                var page = (string?)reference.Attribute("src") is { } file ? ReadReference(file, "page") : reference;
                var elements = page.Elements().Select(element =>
                {
                    var type = element.Name.LocalName;
                    if (type is not ("text" or "metric" or "gauge" or "rule" or "shipTopView" or "shieldRing" or "suitWireframe" or "fleetAction" or "lamp" or "pageButton"))
                        throw new InvalidDataException($"Unsupported panel element <{type}>.");
                    var style = (string?)element.Attribute("style") ?? string.Empty;
                    if (style.Length > 0 && !(type == "gauge" && style == "bar"))
                        throw new InvalidDataException($"<{type}> does not support style '{style}'.");
                    double? warnBelow = Threshold(element, "warnBelow"), badBelow = Threshold(element, "badBelow");
                    if (warnBelow < badBelow)
                        throw new InvalidDataException($"<{type}> warnBelow must not be lower than badBelow.");

                    return new PanelElement(
                        type,
                        (string?)element.Attribute("label") ?? string.Empty,
                        (string?)element.Attribute("bind") ?? string.Empty,
                        (string?)element.Attribute("value") ?? string.Empty,
                        Int(element, "x", 0),
                        Int(element, "y", 0),
                        Int(element, "width", 0),
                        Int(element, "height", 0),
                        Double(element, "fontSize", type is "metric" or "gauge" ? 20 : 16),
                        (string?)element.Attribute("color") ?? "text",
                        Bool(element, "bold", false))
                    {
                        AnimateMs = Math.Clamp(Int(element, "animateMs", 0), 0, 1000),
                        Style = style,
                        LabelSize = Math.Max(1, Double(element, "labelSize", 13)),
                        WarnBelow = warnBelow,
                        BadBelow = badBelow,
                        Page = type == "pageButton" ? Required(element, "page") : string.Empty,
                    };
                }).ToArray();

                int fadeInMs = Int(reference, "fadeInMs", Int(page, "fadeInMs", 0));
                if (fadeInMs is < 0 or > 1000)
                    throw new InvalidDataException("Page fadeInMs must be between 0 and 1000 milliseconds.");
                return new PanelPage(Required(page, "id"), Required(page, "title"), elements) { FadeInMs = fadeInMs };
            }).ToArray();

            if (pages.Length == 0) throw new InvalidDataException($"State '{Required(state, "id")}' has no pages.");
            var id = Required(state, "id");
            if (pages.SelectMany(page => page.Elements).FirstOrDefault(item => item.Type == "pageButton" && !pages.Any(page => page.Id == item.Page)) is { } stray)
                throw new InvalidDataException($"State '{id}' has no page '{stray.Page}' for <pageButton>.");
            var defaultPage = defaults.GetValueOrDefault(id) ?? pages[0].Id;
            if (!pages.Any(page => page.Id == defaultPage))
                throw new InvalidDataException($"State '{id}' has no page '{defaultPage}'.");
            return new PanelState(id, Required(state, "when"), Required(state, "title"), pages, defaultPage);
        }).ToArray();

        if (states.Length == 0) throw new InvalidDataException("Panel template must define at least one <state>.");
        // Defaults also support older standalone panels that only declare an accent.
        var defaultsByRole = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["accent"] = (string?)palettes.Attribute("defaultAccent") ?? "#FF55DCEC",
            ["background"] = (string?)root.Attribute("background") ?? "#FF07131D",
            ["surface"] = "#FF1A3340",
            ["text"] = "#FFE5F1F2",
            ["muted"] = "#FF86AAB5",
            ["line"] = "#FF31505C",
            ["positive"] = "#FF55F5B0",
            ["warning"] = "#FFFFD700",
            ["danger"] = "#FFFF8796",
            ["criticalBackground"] = "#FF8B0000",
            ["onCritical"] = "#FFFFFFFF",
            ["onAccent"] = "#FF000000",
            ["info"] = "#FFADD8E6",
            ["art"] = "#FFE5F1F2",
        };
        static void ApplyColors(Dictionary<string, string> colors, XElement? palette)
        {
            if (palette == null) return;
            foreach (var attr in palette.Attributes().Where(attr => attr.Name != "makers"))
                colors[attr.Name.LocalName] = attr.Value;
        }
        ApplyColors(defaultsByRole, palettes.Element("default"));
        var manufacturers = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var palette in palettes.Elements("palette"))
        {
            var colors = new Dictionary<string, string>(defaultsByRole, StringComparer.OrdinalIgnoreCase);
            ApplyColors(colors, palette);
            foreach (var alias in Required(palette, "makers").Split('|'))
                manufacturers.Add(alias.Trim(), colors);
        }
        return new PanelTemplate(
            Required(root, "id"),
            Int(root, "designWidth", 768),
            Int(root, "designHeight", 1024),
            (string?)root.Attribute("background") ?? "#FF07131D",
            states)
        {
            FullBleed = Bool(root, "fullBleed", false),
            Name = (string?)root.Attribute("name") ?? Required(root, "id"),
            DefaultPalette = defaultsByRole,
            ManufacturerPalettes = manufacturers
        };
    }

    private static string Required(XElement element, string attribute) =>
        (string?)element.Attribute(attribute) is { Length: > 0 } value
            ? value
            : throw new InvalidDataException($"<{element.Name}> requires a '{attribute}' attribute.");

    private static int Int(XElement element, string attribute, int fallback) =>
        int.TryParse((string?)element.Attribute(attribute), out var value) ? value : fallback;

    private static double Double(XElement element, string attribute, double fallback) =>
        double.TryParse((string?)element.Attribute(attribute), System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static double? Threshold(XElement element, string attribute)
    {
        if ((string?)element.Attribute(attribute) is not { } text) return null;
        return double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 100
            ? value : throw new InvalidDataException($"<{element.Name}> {attribute} must be a percentage from 0 to 100.");
    }

    private static bool Bool(XElement element, string attribute, bool fallback) =>
        bool.TryParse((string?)element.Attribute(attribute), out var value) ? value : fallback;
}

public sealed record PanelState(string Id, string When, string Title, IReadOnlyList<PanelPage> Pages, string DefaultPageId);
public sealed record PanelPage(string Id, string Title, IReadOnlyList<PanelElement> Elements)
{
    public int FadeInMs { get; init; }
}
public sealed record PanelElement(
    string Type, string Label, string Binding, string Value,
    int X, int Y, int Width, int Height, double FontSize, string Color, bool Bold)
{
    public int AnimateMs { get; init; }
    public string Style { get; init; } = string.Empty;
    public double LabelSize { get; init; } = 13;
    public double? WarnBelow { get; init; }
    public double? BadBelow { get; init; }
    public string Page { get; init; } = string.Empty;

    // Thresholds apply to bindings that report a percentage. Other readings keep the element's colour.
    public string Tone(float? percent) =>
        percent is not float value ? Color : value < BadBelow ? "danger" : value < WarnBelow ? "warning" : Color;
}
