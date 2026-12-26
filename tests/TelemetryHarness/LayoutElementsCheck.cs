using System.Windows.Controls;
using System.Windows.Media;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// Optional layout additions: warning thresholds, the bar style for gauges, label sizes, lamps and page buttons.
internal static class LayoutElementsCheck
{
    private const string Panel = """
        <panel id="wide" designWidth="2560" designHeight="720" fullBleed="true">
          <state id="all" when="*" title="All">
            <page id="first" title="First">
              <gauge style="bar" label="FOOD" bind="player.hunger" x="40" y="40" width="300" height="12" fontSize="40" labelSize="24" warnBelow="80" badBelow="30" />
              <metric label="WATER" bind="player.thirst" x="400" y="40" fontSize="40" warnBelow="30" badBelow="15" />
              <gauge label="O2" bind="player.oxygen" x="700" y="40" />
              <lamp label="AIR" bind="environment.atmosphere" x="40" y="200" width="120" height="60" fontSize="24" />
              <lamp label="WPN" bind="ship.wpn" x="170" y="200" width="120" height="60" fontSize="24" />
              <pageButton page="second" label="MORE" x="40" y="300" width="200" height="80" fontSize="28" />
            </page>
            <page id="second" title="Second">
              <text value="SECOND PAGE" x="40" y="40" />
              <pageButton page="first" x="40" y="300" width="200" height="80" />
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
            void Rejects(string element, string reason)
            {
                try { Load($"""<panel id="bad"><state id="all" when="*" title="All"><page id="first" title="First">{element}</page></state></panel>"""); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException(reason);
            }

            var template = Load(Panel);
            var elements = template.States.Single().Pages[0].Elements;
            var bar = elements[0];
            Require(bar is { Style: "bar", LabelSize: 24, WarnBelow: 80, BadBelow: 30 } && elements[1] is { Style: "", LabelSize: 13 } &&
                elements[2] is { WarnBelow: null, BadBelow: null } && elements[5].Page == "second", "Optional attributes must parse with their defaults.");
            Require(bar.Tone(null) == "text" && bar.Tone(90) == "text" && bar.Tone(79) == "warning" && bar.Tone(30) == "warning" &&
                bar.Tone(29) == "danger" && elements[2].Tone(1) == "text", "Thresholds choose the warning and danger colours.");
            Rejects("""<metric style="bar" bind="player.hunger" />""", "Only a gauge has a bar style.");
            Rejects("""<gauge style="ring" bind="player.hunger" />""", "An unknown gauge style must be rejected.");
            Rejects("""<gauge bind="player.hunger" warnBelow="20" badBelow="40" />""", "The warning threshold must not sit below the danger threshold.");
            Rejects("""<gauge bind="player.hunger" warnBelow="140" />""", "Thresholds are percentages.");
            Rejects("""<pageButton page="missing" />""", "A page button must name a page in its state.");
            Rejects("""<pageButton />""", "A page button needs a page.");
            Require(MfdPanelWindow.LampLevel("MAJOR FLASH") == "major" && MfdPanelWindow.LampLevel("MINOR") == "minor" &&
                MfdPanelWindow.LampLevel("OFF") == "off" && MfdPanelWindow.LampLevel("—") == "off" &&
                MfdPanelWindow.LampLevel("NOMINAL") == "on" && MfdPanelWindow.LampLevel("ON") == "on", "Lamp readings map to four levels.");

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
        if (failure is not null) throw new InvalidOperationException("Layout element checks failed.", failure);
        Console.WriteLine("PASS: thresholds, bar gauges, lamps and page buttons render and existing gauges are unchanged.");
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
            var onFoot = SyntheticScenarios.Frames()[0];
            window.ApplySnapshot(TelemetrySnapshot.From(onFoot));
            window.UpdateLayout();

            System.Windows.Media.Color Role(string role) =>
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(template.DefaultPalette[role]);
            TextBlock After(string label)
            {
                var fields = canvas.Children.OfType<TextBlock>().ToList();
                return fields[fields.FindIndex(field => field.Text == label) + 1];
            }
            System.Windows.Media.Color Ink(TextBlock text) => ((SolidColorBrush)text.Foreground).Color;
            Border Lamp(string label) => canvas.Children.OfType<Border>().Single(cell => cell.Child is TextBlock { Text: var text } && text == label);
            string Level(Border cell) => System.Windows.Automation.AutomationProperties.GetItemStatus(cell);

            var gauges = canvas.Children.OfType<VitalGauge>().ToList();
            Require(gauges.Count == 2 && gauges[0] is { Width: 300, Height: 12 } && gauges[1] is { Width: 132, Height: 112 },
                "A bar gauge takes its own size and an arc gauge keeps its default.");
            Require(After("FOOD") is { Text: "72%", FontSize: 40 } food && Ink(food) == Role("warning") &&
                canvas.Children.OfType<TextBlock>().Single(field => field.Text == "FOOD").FontSize == 24,
                "Hunger at 72% sits under its warning threshold and the label takes its own size.");
            Require(After("WATER") is { Text: "61%" } water && Ink(water) == Role("text") &&
                canvas.Children.OfType<TextBlock>().Single(field => field.Text == "WATER").FontSize == 13,
                "Thirst at 61% is above its thresholds and the label keeps the stock size.");
            Require(Level(Lamp("AIR")) == "on" && Level(Lamp("WPN")) == "off", "Lamps follow their readings.");

            var hungry = PresetFrames.Apply(onFoot, AlertPreset.LowHunger);
            hungry.Actor.Vitals.Thirst.Current = 20;
            hungry.Actor.Environment.BreathableAtmosphere = false;
            window.ApplySnapshot(TelemetrySnapshot.From(hungry));
            Require(Ink(After("FOOD")) == Role("danger") && Ink(After("WATER")) == Role("warning"),
                "Readings that fall recolour without a page change.");
            Require(Level(Lamp("AIR")) == "on", "Any reading other than off, a dash or a warning lights the lamp.");
            window.ApplySnapshot(TelemetrySnapshot.From(PresetFrames.Apply(hungry, AlertPreset.Recover)));
            Require(Ink(After("FOOD")) == Role("text"), "A recovered reading returns to the element colour.");

            var more = canvas.Children.OfType<System.Windows.Controls.Button>().Single();
            Require((string)more.Content == "MORE" && more is { Width: 200, Height: 80 }, "A page button shows its label at its own size.");
            more.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(canvas.Children.OfType<TextBlock>().Any(field => field.Text == "SECOND PAGE"), "A page button opens its page.");
            var back = canvas.Children.OfType<System.Windows.Controls.Button>().Single();
            Require((string)back.Content == "First", "A page button without a label shows the page title.");
            back.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(canvas.Children.OfType<VitalGauge>().Count() == 2, "The first page returns.");
        }
        finally { window.Close(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
