using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FleetLink.Contracts;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// <fleetTiles>: one tile per fleet member, paged when they do not fit.
internal static class FleetTilesCheck
{
    private const string Panel = """
        <panel id="fleet" designWidth="2560" designHeight="720" fullBleed="true">
          <state id="all" when="*" title="All">
            <page id="fleet" title="Fleet">
              <fleetTiles x="0" y="0" width="600" height="400" fontSize="20" columns="2" />
              <fleetTiles bind="fleetlink.vipTelemetry" x="700" y="0" width="300" height="400" fontSize="20" />
            </page>
          </state>
        </panel>
        """;

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory();
        Exception? failure = null;
        try
        {
            PanelTemplate Load(string xml)
            {
                var path = Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.xml");
                File.WriteAllText(path, xml);
                return PanelTemplate.Load(path);
            }
            var template = Load(Panel);
            var elements = template.States.Single().Pages.Single().Elements;
            Require(elements[0] is { Type: "fleetTiles", Binding: "fleetlink.members", Columns: 2 } &&
                elements[1] is { Binding: "fleetlink.vipTelemetry", Columns: 1 }, "Fleet tiles default to every member in one column.");
            try
            {
                Load("""<panel id="bad"><state id="all" when="*" title="All"><page id="p" title="P"><fleetTiles bind="ship.speed" /></page></state></panel>""");
                throw new InvalidOperationException("Fleet tiles must reject a binding that is not a member list.");
            }
            catch (InvalidDataException) { }
            // At font size 20 a tile is 106 high with a gap of 10, and the pager takes 44.
            Require(MfdPanelWindow.FleetTilePaging(6, 2, 400, 106, 10, 44) == (6, 1) &&
                MfdPanelWindow.FleetTilePaging(7, 2, 400, 106, 10, 44) == (6, 2) &&
                MfdPanelWindow.FleetTilePaging(5, 1, 250, 106, 10, 44) == (1, 5) &&
                MfdPanelWindow.FleetTilePaging(1, 1, 50, 106, 10, 44) == (1, 1), "Tiles page only when they overflow.");
            Require(MfdPanelWindow.FleetBarTone(null, 0.6, 0.3) == "muted" && MfdPanelWindow.FleetBarTone(0.9, 0.6, 0.3) == "accent" &&
                MfdPanelWindow.FleetBarTone(0.59, 0.6, 0.3) == "warning" && MfdPanelWindow.FleetBarTone(0.1, 0.6, 0.3) == "danger",
                "Bars turn amber and then red as a reading falls.");

            var thread = new Thread(() =>
            {
                try { VerifyWindow(template); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
        finally { folder.Delete(true); }
        if (failure is not null) throw new InvalidOperationException("Fleet tile checks failed.", failure);
        Console.WriteLine("PASS: fleet tiles show each member, mark critical members and page when they overflow.");
    }

    private static void VerifyWindow(PanelTemplate template)
    {
        var display = new DisplayInfo("test", "", "Landscape", System.Windows.Visibility.Hidden, -2560, 0, 2560, 720, false);
        var window = new MfdPanelWindow(template, display, 0, false);
        window.Show();
        try
        {
            var aperture = (Grid)((Viewbox)window.Content).Child;
            var canvas = (Canvas)((Viewbox)aperture.Children[0]).Child;
            window.ApplySnapshot(TelemetrySnapshot.From(SyntheticScenarios.Frames()[0]));
            Grid[] Hosts() => canvas.Children.OfType<Grid>().ToArray();
            Border[] Tiles(Grid host) => host.Children.OfType<UniformGrid>().SingleOrDefault()?.Children.OfType<Border>().ToArray() ?? [];
            System.Windows.Controls.Button[] Pager(Grid host) =>
                host.Children.OfType<StackPanel>().SingleOrDefault()?.Children.OfType<System.Windows.Controls.Button>().ToArray() ?? [];
            string Status(Border tile) => System.Windows.Automation.AutomationProperties.GetItemStatus(tile);
            string Name(Border tile) => System.Windows.Automation.AutomationProperties.GetName(tile);
            void Click(System.Windows.Controls.Button button) =>
                button.RaiseEvent(new System.Windows.RoutedEventArgs(ButtonBase.ClickEvent));

            Require(Hosts().Length == 2 && Tiles(Hosts()[0]).Length == 0 &&
                Hosts()[0].Children.OfType<TextBlock>().Single().Text == "No fleet joined" && Hosts()[1].Children.Count == 0,
                "Without a fleet the member area says so and the VIP area stays empty.");

            var members = Enumerable.Range(1, 6).Select(index =>
                new FleetMemberTelemetry($"Member {index}", "Test ship", 100 + index, 90, 1) { Role = "pilot", Hull = 0.9, Shields = 0.8 }).ToList();
            members[2] = members[2] with { Status = "downed", Health = 0 };
            members.Add(new FleetMemberTelemetry("Escort", null, null, null) { IsVip = true });
            var fleet = new DiscoverableFleet("fleet", "Test fleet") { Membership = "joined", Telemetry = members };
            window.SetFleetPanel([fleet], null, fleet);
            window.UpdateLayout();

            var all = Hosts()[0];
            Require(Tiles(all).Length == 6 && Pager(all).Length == 2 && !Pager(all)[0].IsEnabled && Pager(all)[1].IsEnabled,
                "Seven members in a six-tile area show the first six and a pager.");
            Require(Tiles(all).Count(tile => Status(tile) == "Critical") == 1 && Status(Tiles(all)[2]) == "Critical" &&
                Name(Tiles(all)[2]).StartsWith("Member 3 · Down", StringComparison.Ordinal), "A downed member is marked critical.");
            Require(Tiles(Hosts()[1]) is [var vip] && Name(vip).StartsWith("Escort", StringComparison.Ordinal) && Pager(Hosts()[1]).Length == 0,
                "The VIP list shows only VIPs and needs no pager.");

            Click(Pager(all)[1]);
            Require(Tiles(all) is [var last] && Name(last).StartsWith("Escort", StringComparison.Ordinal) &&
                Pager(all)[0].IsEnabled && !Pager(all)[1].IsEnabled, "Next shows the remaining member.");

            // A fleet update keeps the page the viewer chose, and a shorter list falls back to a page that exists.
            window.SetFleetPanel([fleet], null, fleet with { Telemetry = members.ToList() });
            Require(Tiles(Hosts()[0]) is [_], "A fleet update must keep the selected page.");
            window.SetFleetPanel([fleet], null, fleet with { Telemetry = members.Take(3).ToList() });
            Require(Tiles(Hosts()[0]).Length == 3 && Pager(Hosts()[0]).Length == 0, "A shorter list returns to a single page.");
        }
        finally { window.Close(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
