using FleetLink.Contracts;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace StarCitizenMobiGlass.App;

// <fleetTiles>: one tile per fleet member with health, hull and shield bars. It reads the same
// member list as the fleetlink.telemetry text panels and sizes everything from the element's font size,
// so it suits large and touch displays. Members that do not fit are reached with Previous and Next.
public sealed partial class MfdPanelWindow
{
    private readonly List<(Grid Host, PanelElement Element)> _fleetTiles = [];
    private readonly Dictionary<PanelElement, int> _fleetTilePages = new();

    internal static bool IsFleetTileSource(string binding) =>
        binding is "fleetlink.members" or "fleetlink.telemetry" or "fleetlink.vipTelemetry";

    private IReadOnlyList<FleetMemberTelemetry> FleetTileMembers(string binding) =>
        (_joinedFleet?.Telemetry ?? []).Where(member => binding switch
        {
            "fleetlink.telemetry" => !member.IsVip,
            "fleetlink.vipTelemetry" => member.IsVip,
            _ => true
        }).ToArray();

    private void AddFleetTiles(PanelElement item)
    {
        var host = new Grid { Width = item.Width, Height = item.Height, ClipToBounds = true };
        Canvas.SetLeft(host, item.X);
        Canvas.SetTop(host, item.Y);
        _canvas.Children.Add(host);
        _fleetTiles.Add((host, item));
        RenderFleetTiles(host, item);
    }

    private void RefreshFleetTiles()
    {
        foreach (var (host, item) in _fleetTiles) RenderFleetTiles(host, item);
    }

    // Rows and members per page for a tile area. A pager row is reserved only when it is needed.
    internal static (int PerPage, int Pages) FleetTilePaging(int count, int columns, double height, double tileHeight, double gap, double pagerHeight)
    {
        int Rows(double available) => Math.Max(1, (int)((available + gap) / (tileHeight + gap)));
        int perPage = Rows(height) * columns;
        if (count > perPage) perPage = Rows(height - pagerHeight - gap) * columns;
        return (perPage, Math.Max(1, (count + perPage - 1) / perPage));
    }

    private void RenderFleetTiles(Grid host, PanelElement item)
    {
        host.Children.Clear();
        var members = FleetTileMembers(item.Binding);
        if (members.Count == 0)
        {
            if (item.Binding != "fleetlink.vipTelemetry")
                host.Children.Add(MakeText(_joinedFleet is null ? "No fleet joined" : "No fleet telemetry available", item.FontSize, "muted", false));
            return;
        }

        double font = item.FontSize, gap = Math.Round(font * 0.5), pad = Math.Round(font * 0.5);
        double tileHeight = Math.Round(font * 4.3 + pad * 2), pagerHeight = Math.Round(font * 2.2);
        int columns = Math.Max(1, item.Columns);
        var (perPage, pages) = FleetTilePaging(members.Count, columns, item.Height, tileHeight, gap, pagerHeight);
        int page = Math.Clamp(_fleetTilePages.GetValueOrDefault(item), 0, pages - 1);
        _fleetTilePages[item] = page;

        var tiles = new UniformGrid
        {
            Columns = columns, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, -gap, 0)
        };
        foreach (var member in members.Skip(page * perPage).Take(perPage))
            tiles.Children.Add(FleetTile(member, font, pad, gap, tileHeight));
        host.Children.Add(tiles);
        if (pages == 1) return;

        var pager = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal, Height = pagerHeight,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        void AddPagerButton(string label, int destination)
        {
            var button = new System.Windows.Controls.Button
            {
                Content = label, FontSize = font, MinWidth = font * 6, IsEnabled = destination >= 0 && destination < pages,
                Background = BrushFrom("surface"), Foreground = BrushFrom("text"), BorderThickness = new Thickness(0)
            };
            button.Click += (_, _) =>
            {
                _fleetTilePages[item] = destination;
                RenderFleetTiles(host, item);
            };
            pager.Children.Add(button);
        }
        AddPagerButton("Previous", page - 1);
        var position = MakeText($"{page + 1} / {pages}", font, "muted", false);
        position.Margin = new Thickness(font, 0, font, 0);
        position.VerticalAlignment = VerticalAlignment.Center;
        pager.Children.Add(position);
        AddPagerButton("Next", page + 1);
        host.Children.Add(pager);
    }

    private Border FleetTile(FleetMemberTelemetry member, double font, double pad, double gap, double height)
    {
        var condition = member.Status switch
        {
            "downed" => "Down",
            "dead" => "Dead",
            _ when member.Health is < 0.75 => "Injured",
            _ => null
        };
        var name = MakeText(member.Name.ReplaceLineEndings(" "), font, "text", true);
        var state = MakeText(condition ?? Capitalise(member.Role) ?? "", font * 0.8, member.IsCritical ? "danger" : "muted", member.IsCritical);
        state.Margin = new Thickness(pad, 0, 0, 0);
        state.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(state, Dock.Right);
        var heading = new DockPanel { Height = Math.Round(font * 1.3) };
        heading.Children.Add(state);
        heading.Children.Add(name);

        var ship = ShipCatalog.Find(member.Ship)?.Name ?? member.Ship?.ReplaceLineEndings(" ");
        var detail = MakeText(string.Join(" · ", new[] { ship, member.Speed is double speed ? $"{speed:0} m/s" : null }
            .Where(value => !string.IsNullOrWhiteSpace(value))), font * 0.8, "muted", false);
        detail.Height = Math.Round(font * 1.1);

        var bars = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -pad, 0) };
        bars.Children.Add(FleetBar("HP", member.Health, 0.6, 0.3, font, pad));
        bars.Children.Add(FleetBar("HULL", member.Hull, 0.6, 0.3, font, pad));
        bars.Children.Add(FleetBar("SHLD", member.Shields, 0.5, 0.2, font, pad));

        var body = new StackPanel();
        body.Children.Add(heading);
        body.Children.Add(detail);
        body.Children.Add(bars);
        var tile = new Border
        {
            Height = height, Margin = new Thickness(0, 0, gap, gap), Padding = new Thickness(pad - 2),
            Background = BrushFrom("surface"), BorderThickness = new Thickness(2),
            BorderBrush = member.IsCritical ? BrushFrom("danger") : System.Windows.Media.Brushes.Transparent,
            CornerRadius = new CornerRadius(Math.Round(font * 0.4)), Child = body, ToolTip = member.Format(ship)
        };
        System.Windows.Automation.AutomationProperties.SetName(tile, member.Format(ship));
        System.Windows.Automation.AutomationProperties.SetItemStatus(tile, member.IsCritical ? "Critical" : "");
        return tile;
    }

    // Colour follows the KFSC Live board: amber then red as the reading falls.
    internal static string FleetBarTone(double? ratio, double warnBelow, double badBelow) =>
        ratio is not double value ? "muted" : value < badBelow ? "danger" : value < warnBelow ? "warning" : "accent";

    private FrameworkElement FleetBar(string label, double? ratio, double warnBelow, double badBelow, double font, double pad)
    {
        var tone = FleetBarTone(ratio, warnBelow, badBelow);
        double? shown = ratio is double value && double.IsFinite(value) ? Math.Clamp(value, 0, 1) : null;
        var caption = MakeText(label, font * 0.7, "muted", true);
        var reading = MakeText(shown is double percent ? $"{percent * 100:0}" : "—", font * 0.8, tone == "accent" ? "text" : tone, tone is "warning" or "danger");
        reading.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        var header = new Grid { Height = Math.Round(font * 1.1) };
        header.Children.Add(caption);
        header.Children.Add(reading);

        var track = new Grid { Height = Math.Max(3, Math.Round(font * 0.3)), Background = BrushFrom("line") };
        if (shown is > 0)
        {
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(shown.Value, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - shown.Value, GridUnitType.Star) });
            track.Children.Add(new Border { Background = BrushFrom(tone) });
        }
        var bar = new StackPanel { Margin = new Thickness(0, 0, pad, 0) };
        bar.Children.Add(header);
        bar.Children.Add(track);
        return bar;
    }

    private static string? Capitalise(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : char.ToUpperInvariant(text[0]) + text[1..];
}
