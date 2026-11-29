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
    public Dictionary<string, string> Accents { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public string DefaultAccent { get; init; } = "#FF55DCEC";

    public string Accent(string? maker, string? shipClass)
    {
        if (maker != null && Accents.TryGetValue(maker.Trim(), out var accent)) return accent;
        var prefix = shipClass?.Split('_', 2)[0] ?? "";
        return Accents.GetValueOrDefault(prefix, DefaultAccent);
    }

    public static PanelTemplate Load(string path)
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
            ? ReadReference(palettePath, "palettes") : source;
        var defaults = root.Elements("default").ToDictionary(item => Required(item, "state"), item => Required(item, "page"));
        var states = source.Elements("state").Select(state =>
        {
            var pages = state.Elements("page").Select(reference =>
            {
                var page = (string?)reference.Attribute("src") is { } file ? ReadReference(file, "page") : reference;
                var elements = page.Elements().Select(element =>
                {
                    var type = element.Name.LocalName;
                    if (type is not ("text" or "metric" or "rule" or "shipTopView" or "shieldRing" or "suitWireframe"))
                        throw new InvalidDataException($"Unsupported panel element <{type}>.");

                    return new PanelElement(
                        type,
                        (string?)element.Attribute("label") ?? string.Empty,
                        (string?)element.Attribute("bind") ?? string.Empty,
                        (string?)element.Attribute("value") ?? string.Empty,
                        Int(element, "x", 0),
                        Int(element, "y", 0),
                        Int(element, "width", 0),
                        Int(element, "height", 0),
                        Double(element, "fontSize", type == "metric" ? 20 : 16),
                        (string?)element.Attribute("color") ?? "#FFE5F1F2",
                        Bool(element, "bold", false));
                }).ToArray();

                return new PanelPage(Required(page, "id"), Required(page, "title"), elements);
            }).ToArray();

            if (pages.Length == 0) throw new InvalidDataException($"State '{Required(state, "id")}' has no pages.");
            var id = Required(state, "id");
            var defaultPage = defaults.GetValueOrDefault(id) ?? pages[0].Id;
            if (!pages.Any(page => page.Id == defaultPage))
                throw new InvalidDataException($"State '{id}' has no page '{defaultPage}'.");
            return new PanelState(id, Required(state, "when"), Required(state, "title"), pages, defaultPage);
        }).ToArray();

        if (states.Length == 0) throw new InvalidDataException("Panel template must define at least one <state>.");
        return new PanelTemplate(
            Required(root, "id"),
            Int(root, "designWidth", 768),
            Int(root, "designHeight", 1024),
            (string?)root.Attribute("background") ?? "#FF07131D",
            states)
        {
            DefaultAccent = (string?)palettes.Attribute("defaultAccent") ?? "#FF55DCEC",
            Accents = palettes.Elements("palette").SelectMany(palette => Required(palette, "makers").Split('|')
                .Select(key => new KeyValuePair<string, string>(key.Trim(), Required(palette, "accent"))))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase)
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

    private static bool Bool(XElement element, string attribute, bool fallback) =>
        bool.TryParse((string?)element.Attribute(attribute), out var value) ? value : fallback;
}

public sealed record PanelState(string Id, string When, string Title, IReadOnlyList<PanelPage> Pages, string DefaultPageId);
public sealed record PanelPage(string Id, string Title, IReadOnlyList<PanelElement> Elements);
public sealed record PanelElement(
    string Type, string Label, string Binding, string Value,
    int X, int Y, int Width, int Height, double FontSize, string Color, bool Bold);
