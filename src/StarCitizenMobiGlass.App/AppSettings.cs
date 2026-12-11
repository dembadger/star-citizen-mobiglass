using System.IO;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public enum TabAction { Next, Previous, Tab1, Tab2, Tab3, Tab4, Tab5, OffsetLeft, OffsetRight, OffsetUp, OffsetDown, FleetNext, FleetJoin }

public sealed record MfdSlot(bool Enabled = false, string? Display = null, bool? Fullscreen = null,
    int Rotation = 0, PanelPlacement? Placement = null, PageBinding? NextPage = null,
    Dictionary<TabAction, PageBinding>? Bindings = null)
{
    public string? RemoteAddress { get; init; }
    public bool RemoteFillPageWidth { get; init; }
    public ApertureFit Fit { get; init; } = new();
    public bool AlwaysOnTop { get; init; }
    public string PackId { get; init; } = "default";
    public string TemplateId { get; init; } = "standard";
    public Dictionary<string, string> SelectedPages { get; init; } = new();

    public PageBinding? BindingFor(TabAction action) =>
        Bindings?.GetValueOrDefault(action) ?? (action == TabAction.Next ? NextPage : null);
}

public sealed class AppSettings
{
    public bool MinimiseOnClose { get; set; }
    public bool MinimiseToTray { get; set; }
    public AlertThresholds Alerts { get; set; } = new();
    public const int SlotCount = 5;
    public string FleetPanelPackId { get; set; } = "default";
    public string FleetPanelTemplateId { get; set; } = "fleet-view";
    public bool FleetPanelOnly { get; set; }
    public int? FleetBreakInSlot { get; set; }
    public MfdSlot[] Slots { get; set; } = Enumerable.Range(0, SlotCount).Select(_ => new MfdSlot()).ToArray();

    public List<(int Index, DisplayInfo Bounds, bool Fullscreen)> Resolve(IReadOnlyList<DisplayInfo> displays)
    {
        var result = new List<(int Index, DisplayInfo Bounds, bool Fullscreen)>();
        var enabled = Slots.Select((slot, index) => (slot, index)).Where(item => item.slot.Enabled);
        var assigned = new List<PageBinding>();
        foreach (var (slot, index) in enabled)
        {
            foreach (var action in Enum.GetValues<TabAction>())
            {
                if (slot.BindingFor(action) is not { } binding) continue;
                if (assigned.Any(binding.Matches))
                    throw new ArgumentException($"MFD {index + 1}: {action} uses an already assigned input.");
                assigned.Add(binding);
            }
        }
        foreach (var group in enabled.Where(item => item.slot.RemoteAddress is null).GroupBy(item => item.slot.Display))
        {
            var display = displays.FirstOrDefault(item => item.DeviceName == group.Key)
                ?? throw new ArgumentException($"Choose an available display for MFD {group.First().index + 1}.");
            var members = group.ToArray();
            for (int i = 0; i < members.Length; i++)
            {
                var (slot, index) = members[i];
                bool fullscreen = slot.Fullscreen ?? PanelPlacement.DefaultFullscreen(display, slot.Placement);
                if (fullscreen && members.Length > 1)
                    throw new ArgumentException($"MFD {index + 1} needs its own display in fullscreen mode.");
                result.Add((index, PanelPlacement.Resolve(display, slot.Placement, fullscreen, i, members.Length), fullscreen));
            }
        }
        return result;
    }
}

public sealed record PanelPlacement(int X, int Y, int Size)
{
    public static bool DefaultFullscreen(DisplayInfo display, PanelPlacement? placement) =>
        placement is null && Math.Min(display.Width, display.Height) == 768 && Math.Max(display.Width, display.Height) == 1024;

    public static DisplayInfo Resolve(DisplayInfo display, PanelPlacement? placement, bool fullscreen, int ordinal, int count)
    {
        if (fullscreen) return display;
        if (placement is null)
        {
            int columns = count <= 2 ? count : (int)Math.Ceiling(Math.Sqrt(count));
            int rows = (count + columns - 1) / columns;
            int width = display.Width / columns;
            int height = display.Height / rows;
            int side = Math.Max(1, Math.Min(600, Math.Min(width, height * 3 / 4)));
            placement = new PanelPlacement(ordinal % columns * width + (width - side) / 2,
                ordinal / columns * height + (height - side) / 2, side);
        }
        var (x, y, size) = placement;
        if (size <= 0 || x < 0 || y < 0 || x > display.Width - size || y > display.Height - size)
            throw new ArgumentException($"Panel must fit within {display.DisplayLabel}.");
        return display with { X = display.X + x, Y = display.Y + y, Width = size, Height = size };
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
                ? Parse(File.ReadAllText(SettingsPath))
                : new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static AppSettings Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var settings = new AppSettings();
        settings.MinimiseOnClose = root.TryGetProperty(nameof(AppSettings.MinimiseOnClose), out var close) && close.ValueKind == JsonValueKind.True;
        settings.MinimiseToTray = root.TryGetProperty(nameof(AppSettings.MinimiseToTray), out var tray) && tray.ValueKind == JsonValueKind.True;
        if (root.TryGetProperty("Alerts", out var alerts) && alerts.Deserialize<AlertThresholds>() is { Valid: true } thresholds)
            settings.Alerts = thresholds;
        if (root.TryGetProperty(nameof(AppSettings.FleetPanelPackId), out var fleetPack) && fleetPack.ValueKind == JsonValueKind.String)
            settings.FleetPanelPackId = fleetPack.GetString()!;
        if (root.TryGetProperty(nameof(AppSettings.FleetPanelTemplateId), out var fleetTemplate) && fleetTemplate.ValueKind == JsonValueKind.String)
            settings.FleetPanelTemplateId = fleetTemplate.GetString()!;
        settings.FleetPanelOnly = root.TryGetProperty(nameof(AppSettings.FleetPanelOnly), out var fleetOnly) &&
            fleetOnly.ValueKind == JsonValueKind.True;
        if (root.TryGetProperty(nameof(AppSettings.FleetBreakInSlot), out var breakIn) &&
            breakIn.ValueKind == JsonValueKind.Number && breakIn.TryGetInt32(out var indexOfSlot) && indexOfSlot >= 0 && indexOfSlot < AppSettings.SlotCount)
            settings.FleetBreakInSlot = indexOfSlot;
        if (root.TryGetProperty("Slots", out var slots))
        {
            int index = 0;
            foreach (var slot in slots.EnumerateArray().Take(AppSettings.SlotCount))
            {
                var saved = slot.Deserialize<MfdSlot>() ?? new MfdSlot();
                if (saved.PackId == "default" && saved.TemplateId is
                    ("winwing-alignment" or "landscape-1280-alignment" or "landscape-1280x780-alignment"))
                    saved = saved with { PackId = "calibration" };
                settings.Slots[index++] = saved;
            }
            return settings;
        }
        for (int i = 0; i < 2; i++)
        {
            var prefix = i == 0 ? "Left" : "Right";
            T? Read<T>(string field) => root.TryGetProperty(prefix + field, out var value) ? value.Deserialize<T>() : default;
            var display = Read<string>("Display");
            settings.Slots[i] = new MfdSlot(display != null, display, Read<bool?>("Fullscreen"),
                Read<int>("Rotation"), Read<PanelPlacement>("Placement"), Read<PageBinding>("NextPage"));
        }
        return settings;
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporary, SettingsPath, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
