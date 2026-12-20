using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Grpc.AspNetCore.Server;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using StarCitizenMobiGlass.App;
using StarCitizenMobiGlass.TelemetryHarness;

if (args.Contains("--probe-full-schema", StringComparer.OrdinalIgnoreCase))
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    using var client = new TelemetryClient();
    var ready = new TaskCompletionSource<TelemetrySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
    client.SnapshotReceived += snapshot => ready.TrySetResult(snapshot);
    var stream = client.RunAsync(deadline.Token);
    try
    {
        var sample = await ready.Task.WaitAsync(deadline.Token);
        if (sample.MasterMode != "SCM" || sample.AmbientRadiationRate != 0.25f || sample.Pressure != 0.75f ||
            sample.Gravity != 0.4f || sample.IntoxicationLevel != 2 || sample.HeartRate != "92 bpm")
            throw new InvalidOperationException("MobiGlass did not decode the expected full-schema simulator readings.");
        await using var frames = FleetLink.Telemetry.TelemetryDecoder.DecodeFrames(
            client.WatchRawFramesAsync(deadline.Token), deadline.Token).GetAsyncEnumerator(deadline.Token);
        if (!await frames.MoveNextAsync() || frames.Current.Vehicle?.State?.Shields?.Faces.Count != 4 ||
            frames.Current.Weapons?.Weapons.Count is not > 0 || frames.Current.Turret is null ||
            frames.Current.ForceFeedback?.Angular?.X is null)
            throw new InvalidOperationException("MobiGlass lost fields in the full-schema payload.");
        Console.WriteLine("MobiGlass decoded the full-schema simulator fixture and preserved the raw feed.");
    }
    finally
    {
        deadline.Cancel();
        await stream;
    }
    return;
}

if (args.Contains("--probe-simulator", StringComparer.OrdinalIgnoreCase))
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    using var client = new TelemetryClient();
    var first = new TaskCompletionSource<TelemetrySnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
    client.SnapshotReceived += snapshot => first.TrySetResult(snapshot);
    var stream = client.RunAsync(timeout.Token);
    try
    {
        var snapshot = await first.Task.WaitAsync(timeout.Token);
        if (snapshot.ViewState != "on-foot" || snapshot.Hunger == "—")
            throw new InvalidOperationException("Expected an on-foot simulator frame with vitals.");
    }
    finally
    {
        timeout.Cancel();
        await stream;
    }
    return;
}

if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
{
    await ParityScenarioCheck.RunAsync();
    string fixtureClass = $"Harness_{Guid.NewGuid():N}";
    string fixture = Path.Combine(ShipCatalog.DirectoryPath, "ships.json");
    var original = File.ReadAllBytes(fixture);
    var catalog = System.Text.Json.Nodes.JsonNode.Parse(original)!.AsObject();
    var stockImage = Path.GetFileName(Directory.EnumerateFiles(ShipCatalog.DirectoryPath, "*.png").First());
    try
    {
        catalog[fixtureClass] = new System.Text.Json.Nodes.JsonObject { ["name"] = "After-build ship", ["image"] = stockImage, ["shieldType"] = "quadrant" };
        File.WriteAllText(fixture, catalog.ToJsonString());
        await SelfTest.RunAsync(fixtureClass);
    }
    finally
    {
        File.WriteAllBytes(fixture, original);
    }
    return;
}

if (args.Length is 2 or 3 && args[0] == "--replay")
{
    var capture = new CapturePlayback(Path.GetFullPath(args[1]));
    if (!File.Exists(capture.Path)) throw new FileNotFoundException("Capture not found.", capture.Path);
    var port = args.Length == 3 ? int.Parse(args[2]) : 2943;
    await using var server = await ServerHost.StartAsync(port, capture);
    Console.WriteLine($"Capture playback on http://127.0.0.1:{port}. Each connection starts from the first frame.");
    await server.WaitForShutdownAsync();
    return;
}

if (args.Contains("--serve", StringComparer.OrdinalIgnoreCase))
{
    var port = args.Length > 1 && int.TryParse(args[1], out var requestedPort) ? requestedPort : 2943;
    int logArg = Array.IndexOf(args, "--parity-log");
    if (logArg >= 0 && logArg + 1 == args.Length)
        throw new ArgumentException("Use --parity-log with a new test Game.log path.");
    var parity = logArg >= 0 ? new ParityScenario(args[logArg + 1]) : null;
    var wallet = new SyntheticWallet();
    await using var server = await ServerHost.StartAsync(port, wallet: wallet);
    if (parity is not null)
    {
        _ = parity.PlayAsync(wallet.Change, server.Lifetime.ApplicationStopping);
        Console.WriteLine($"Synthetic Game.log at {Path.GetFullPath(args[logArg + 1])}");
    }
    Console.WriteLine($"Synthetic Star Citizen telemetry is streaming on http://127.0.0.1:{port}");
    Console.WriteLine("Set SCMOBIGLAS_TELEMETRY_ADDRESS to this URL before launching the app. Press Ctrl+C to stop.");
    await server.WaitForShutdownAsync();
    return;
}

Console.WriteLine("Usage:");
Console.WriteLine("  TelemetryHarness --self-test");
Console.WriteLine("  TelemetryHarness --serve [port] [--parity-log path]");
Console.WriteLine("  TelemetryHarness --replay file.jsonl.gz [port]");

internal static class ServerHost
{
    public static async Task<WebApplication> StartAsync(int port, CapturePlayback? capture = null, SyntheticWallet? wallet = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port, listen => listen.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(wallet ?? new SyntheticWallet());
        if (capture != null) builder.Services.AddSingleton(capture);
        var app = builder.Build();
        if (capture == null) app.MapGrpcService<SyntheticTelemetryService>();
        else app.MapGrpcService<CapturePlaybackService>();
        await app.StartAsync();
        return app;
    }

    public static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}

internal static class SelfTest
{
    public static async Task RunAsync(string fixtureClass)
    {
        Require(!TelemetrySnapshot.From(new()).HasGameplayData, "An empty frame must keep automatic panels idle.");
        VerifyGameLogReader();
        VerifyTemplates();
        VerifyPanelWindows(fixtureClass);
        var port = ServerHost.FindFreePort();
        var fixtureWallet = new SyntheticWallet();
        await using var server = await ServerHost.StartAsync(port, wallet: fixtureWallet);
        using var client = new TelemetryClient($"http://127.0.0.1:{port}");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var actions = await client.ListActionsAsync(cancellation.Token);
        Require(actions.Count == 1 && actions[0].ActionName == "test_action" && actions[0].Holdable &&
            actions[0].Category == "synthetic", "Action discovery must return the server's advertised metadata.");
        var received = new ConcurrentDictionary<string, TelemetrySnapshot>(StringComparer.OrdinalIgnoreCase);
        var allStates = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var capture = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.jsonl.gz");
        var recorder = new TelemetryRecorder();
        recorder.Start(capture);
        client.FrameReceived += recorder.Frame;
        client.SnapshotReceived += snapshot =>
        {
            if (received.IsEmpty) recorder.Mark("baseline");
            received[snapshot.ViewState] = snapshot;
            if (received.ContainsKey("on-foot") && received.ContainsKey("eva") && received.ContainsKey("ship"))
                allStates.TrySetResult();
        };

        var streaming = client.RunAsync(cancellation.Token);
        try
        {
            await allStates.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await using var pluginFeed = client.WatchRawFramesAsync(cancellation.Token).GetAsyncEnumerator();
            Require(await pluginFeed.MoveNextAsync(), "FleetLink subscriber must see an already running telemetry stream.");
            var forwarded = FleetLink.Core.Wire.TelemetryStreamResponse.Parser.ParseFrom(pluginFeed.Current.Span);
            Require(TelemetrySnapshot.From(forwarded).HasGameplayData, "FleetLink subscriber must receive the original game frame.");
            Require(fixtureWallet.StreamsOpened == 1, "MobiGlass and its FleetLink subscriber must share one game stream.");
        }
        finally
        {
            cancellation.Cancel();
            await streaming;
        }

        try
        {
            Require(received.Values.All(snapshot => snapshot.HasGameplayData), "On-foot, EVA and ship frames must activate automatic panels.");
            var vitalsReading = received["on-foot"];
            Require(vitalsReading.AmbientRadiationRate == 0 && vitalsReading.GetValue("environment.radiation") == "0" &&
                vitalsReading.Pressure == 1 && vitalsReading.Gravity == 0.5f && vitalsReading.IntoxicationLevel == 0 &&
                vitalsReading.HeartRate == "68 bpm", "The stream must preserve environmental readings and explicit zero values.");
            Require(vitalsReading.VitalPercent("environment.radiation") == 0 &&
                vitalsReading.VitalPercent("environment.pressure") == 50 &&
                vitalsReading.VitalPercent("environment.gravity") == 25 &&
                received["eva"].VitalPercent("environment.radiation") is null,
                "Provisional scales must distinguish zero from absent data.");
            Require(received["eva"].GetValue("environment.radiation") == "—" &&
                received["eva"].GetValue("environment.gravity") == "—" &&
                received["eva"].GetValue("player.intoxication") == "—", "Omitted telemetry must remain unavailable.");
            recorder.Stop();
            using var file = File.OpenRead(capture);
            using var gzip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            var states = new List<string>();
            var marked = false;
            while (reader.ReadLine() is string line)
            {
                using var record = System.Text.Json.JsonDocument.Parse(line);
                var entry = record.RootElement;
                Require(entry.GetProperty("utc").TryGetDateTimeOffset(out _), "Missing capture timestamp.");
                if (entry.GetProperty("kind").GetString() == "marker")
                {
                    Require(states.Count == 1 && entry.GetProperty("label").GetString() == "baseline", "Marker out of order.");
                    marked = true;
                    continue;
                }
                var bytes = entry.GetProperty("payload").GetBytesFromBase64();
                var frame = FleetLink.Core.Wire.TelemetryStreamResponse.Parser.ParseFrom(bytes);
                states.Add(TelemetrySnapshot.From(frame).ViewState);
            }
            Require(marked && states.ToHashSet().SetEquals(received.Keys), "Capture lost a state or marker.");
        }
        finally { File.Delete(capture); }

        var onFoot = received["on-foot"];
        Require(onFoot.Health == "100%", "On-foot health should be normalized.");
        Require(onFoot.GetValue("player.hunger") == "72%", "Template binding should resolve player hunger.");

        var eva = received["eva"];
        Require(eva.Environment == "NOT BREATHABLE", "EVA scenario should be non-breathable.");

        Require(eva.GetValue("environment.externalTemperature") == "-120 °C", "EVA should report the external temperature.");

        var ship = received["ship"];
        Require(ship.ShipName.StartsWith("ANVL_C8R_Pisces", StringComparison.Ordinal), "Ship name should be present.");
        Require(ship.Altitude == "—", "Invalid float.MaxValue altitude should be hidden.");
        Require(ship.SubsystemPower == "Weapons ON · Engines OFF\nShield generators OFF · Emitters ON",
            "The stream should preserve each primary subsystem switch independently.");
        Require(onFoot.SubsystemPower == "—", "On-foot frames have no vehicle power report.");
        var powerFrame = SyntheticScenarios.Frames().Single(frame => frame.Vehicle != null);
        powerFrame.Vehicle.State.Power = new();
        Require(TelemetrySnapshot.From(powerFrame).SubsystemPower == "Weapons OFF · Engines OFF\nShield generators OFF · Emitters OFF",
            "An empty power message reports all primary switches off.");
        powerFrame.Vehicle.State.Power = null;
        Require(TelemetrySnapshot.From(powerFrame).SubsystemPower == "—", "An omitted power message is unavailable.");
        Require(ship.RadarAltitude == "42 m", "Radar altitude should be retained as a separate value.");
        var spartan = ship with { ShipClass = "ANVL_Spartan" };
        Require(spartan.ViewState == "ground", "The seated Spartan driver needs ground panels.");
        Require((spartan with { PlayerMode = "OnFoot" }).ViewState == "on-foot", "Leaving the Spartan restores player panels.");
        Require(ship.ViewState == "ship", "Seated player with vehicle should select the ship state.");

        Console.WriteLine("PASS: XML templates load with pages and ship/on-foot/EVA states.");
        Console.WriteLine("PASS: gRPC harness streams telemetry; the app client receives and normalizes all three states.");
        Console.WriteLine("PASS: invalid altitude sentinel is filtered and radar altitude remains available.");
    }

    private static void VerifyPanelWindows(string fixtureClass)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var monitor = new DisplayInfo("test", "", "Landscape", System.Windows.Visibility.Hidden,
                    -1920, 0, 1920, 1080, false);
                var mfd = monitor with { Width = 768, Height = 1024 };
                VerifyFleetViewPaging(monitor);
                Require(!PanelPlacement.DefaultFullscreen(monitor, null), "Desktop monitors should float by default.");
                Require(PanelPlacement.DefaultFullscreen(mfd, null), "The portrait MFD should fill its display.");
                var left = PanelPlacement.Resolve(monitor, null, false, 0, 2);
                var right = PanelPlacement.Resolve(monitor, null, false, 1, 2);
                Require(left.X >= monitor.X && left.Width < monitor.Width && left.X + left.Width <= right.X,
                    "Floating panels should start separately on their assigned monitor.");
                var migrated = AppSettingsStore.Parse("""{"RightDisplay":"test","RightRotation":90}""");
                Require(migrated.Slots.Length == 5 && migrated.Resolve([monitor]).Single().Index == 1 &&
                    migrated.Slots[1].Rotation == 90, "Migrate the existing slot assignments without renumbering.");
                var fit = new ApertureFit(12, 16, 4, 24);
                Require(fit.Nudge(TabAction.OffsetLeft).Nudge(TabAction.OffsetRight) == fit &&
                    fit.Nudge(TabAction.OffsetUp).Nudge(TabAction.OffsetDown) == fit,
                    "Opposing nudges must preserve all four bezel insets.");
                var moved = fit.Nudge(TabAction.OffsetRight).Transform(384, 384, 2, 2);
                Require(moved.Transform(new System.Windows.Point(0, 0)) == new System.Windows.Point(6.5, 2) &&
                    moved.Transform(new System.Windows.Point(384, 384)) == new System.Windows.Point(376.5, 372),
                    "The right nudge must move both edges by exactly one physical pixel.");
                var oldSlot = AppSettingsStore.Parse("""{"Slots":[{"Enabled":true}]}""").Slots[0];
                Require(oldSlot.Fit == new ApertureFit(), "Existing installations must retain the original aperture.");
                var settings = new AppSettings();
                Require(settings.Resolve([]).Count == 0, "All MFDs can be disabled.");
                Array.Fill(settings.Slots, new MfdSlot(true, monitor.DeviceName, false));
                settings.Slots[1] = settings.Slots[1] with { AlwaysOnTop = true };
                settings = AppSettingsStore.Parse(System.Text.Json.JsonSerializer.Serialize(settings));
                var windows = new List<MfdPanelWindow>();
                try
                {
                    foreach (var assignment in settings.Resolve([monitor]))
                    {
                        var panel = LayoutCatalog.Discover().Resolve("default").Resolve("standard");
                        var window = new MfdPanelWindow(panel, assignment.Bounds, 0, false,
                            alwaysOnTop: settings.Slots[assignment.Index].AlwaysOnTop);
                        windows.Add(window);
                        window.Show();
                        Require(window.Topmost == (assignment.Index == 1), "Only the pinned floating slot should reopen on top.");
                    }
                    Require(windows.Count == 5 && windows.All(w => w.IsVisible), "Five floating MFDs should open together.");
                }
                finally { foreach (var window in windows) window.Close(); }
                settings.Slots[1] = settings.Slots[1] with { Enabled = false };
                settings.Slots[3] = settings.Slots[3] with { Enabled = false };
                Require(settings.Resolve([monitor]).Select(a => a.Index).SequenceEqual(new[] { 0, 2, 4 }),
                    "Sparse slots must retain their identities.");
                var template = LayoutCatalog.Discover().Resolve("default").Resolve("standard");
                var remoteSettings = new AppSettings();
                remoteSettings.Slots[2] = new MfdSlot(true) { RemoteAddress = "192.168.1.20" };
                Require(remoteSettings.Resolve([]).Count == 0, "A remote slot needs no desktop display.");
                Require(RemoteScreenServer.Url("192.168.1.20", 2).EndsWith("/mfd3"), "Remote URLs preserve slot numbers.");
                byte[] uniformRemoteFrame;
                var remotePages = new Dictionary<string, string>();
                var remote = new MfdPanelWindow(template, mfd, 0, false, remotePages);
                try
                {
                    remote.PrepareRemote();
                    var frame = remote.RemoteFrame();
                    uniformRemoteFrame = frame;
                    Require(frame.Length > 1000 && frame[0] == 137, "A remote slot must render a PNG without showing a window.");
                    remote.TapRemote(0.30, 0.06);
                    Require(remotePages.GetValueOrDefault("on-foot") == "environment", "A browser tap must select the second rendered tab.");
                }
                finally { remote.Close(); }
                var fillPages = new Dictionary<string, string>();
                var filled = new MfdPanelWindow(template, mfd, 0, false, fillPages);
                try
                {
                    filled.PrepareRemote(fillPageWidth: true);
                    Require(!filled.RemoteFrame().SequenceEqual(uniformRemoteFrame),
                        "Filling the remote page must change the rendered content.");
                    filled.TapRemote(0.30, 0.06);
                    Require(fillPages.GetValueOrDefault("on-foot") == "environment",
                        "Filling the page must preserve remote tab hit testing.");
                }
                finally { filled.Close(); }
                foreach (var fullscreen in new[] { false, true })
                {
                    var pageSettings = new AppSettings();
                    var window = new MfdPanelWindow(template, fullscreen ? mfd : left, 0, fullscreen, pageSettings.Slots[0].SelectedPages);
                    window.Show();
                    try
                    {
                        var pageView = (System.Windows.Controls.Viewbox)((System.Windows.Controls.Grid)
                            ((System.Windows.Controls.Viewbox)window.Content).Child).Children[1];
                        var aperture = (System.Windows.Controls.Grid)((System.Windows.Controls.Viewbox)window.Content).Child;
                        var tabs = (System.Windows.Controls.Primitives.UniformGrid)aperture.Children[0];
                        window.UpdateLayout();
                        Require(tabs.Columns == 5 && tabs.Children.Count == 2, "On foot should show two real tabs in a five-column row.");
                        var second = (System.Windows.FrameworkElement)tabs.Children[1];
                        var secondCenter = second.TranslatePoint(new System.Windows.Point(second.ActualWidth / 2, 0), tabs).X;
                        Require(Math.Abs(secondCenter - tabs.ActualWidth * 0.3) < 2, "The second tab should stay in the second bezel position.");
                        var canvas = (System.Windows.Controls.Canvas)pageView.Child;
                        string ActiveTab() => (string)tabs.Children.OfType<System.Windows.Controls.Button>()
                            .Single(button => System.Windows.Automation.AutomationProperties.GetItemStatus(button) == "Selected").Content;
                        var initialTitle = ActiveTab();
                        window.Navigate(TabAction.Previous);
                        var secondTitle = ActiveTab();
                        Require(secondTitle != initialTitle, "Previous should wrap.");
                        window.Navigate(TabAction.Tab5);
                        Require(ActiveTab() == secondTitle, "Blank positions must leave the page unchanged.");
                        window.Navigate(TabAction.Tab1);
                        Require(ActiveTab() == initialTitle, "Direct selection should return to tab 1.");
                        window.Navigate(TabAction.Next);
                        Require(ActiveTab() != initialTitle, "Page cycling must show the next page.");
                        for (int i = 1; i < template.States.Single(state => state.When == "on-foot").Pages.Count; i++)
                            window.Navigate(TabAction.Next);
                        Require(ActiveTab() == initialTitle, "Page cycling must wrap.");
                        var strip = aperture.Children.OfType<PlayerAlertStrip>().Single();
                        string[] ActiveAlerts() => strip.Children.OfType<System.Windows.Controls.TextBlock>()
                            .Where(item => item.Visibility == System.Windows.Visibility.Visible).Select(item => item.Text).ToArray();
                        var alertFrame = SyntheticScenarios.Frames()[0];
                        foreach (var preset in new[] { AlertPreset.Recover, AlertPreset.LowHunger, AlertPreset.LowThirst,
                            AlertPreset.LowOxygen, AlertPreset.Unbreathable })
                            alertFrame = PresetFrames.Apply(alertFrame, preset);
                        window.ApplySnapshot(TelemetrySnapshot.From(alertFrame));
                        window.Navigate(TabAction.Tab2);
                        Require(ActiveAlerts().SequenceEqual(new[] { "LOW OXYGEN", "ATMO NOT BREATHABLE", "EAT", "DRINK" }),
                            "Alerts must persist across tabs with oxygen first.");
                        var alertPage = ActiveTab();
                        alertFrame.Actor.Vitals.Oxygen.Current = 21;
                        window.ApplySnapshot(TelemetrySnapshot.From(alertFrame));
                        Require(ActiveAlerts().Contains("LOW OXYGEN"), "Hold the oxygen warning near its threshold.");
                        window.ApplySnapshot(TelemetrySnapshot.From(PresetFrames.Apply(alertFrame, AlertPreset.Recover)));
                        Require(ActiveAlerts().Length == 0 && ActiveTab() == alertPage, "Recovery should clear alerts on the selected tab.");
                        window.ApplySnapshot(TelemetrySnapshot.From(PresetFrames.Apply(SyntheticScenarios.Frames()[1], AlertPreset.Recover)));
                        Require(ActiveAlerts().SequenceEqual(new[] { "ATMO NOT BREATHABLE" }), "EVA recovery should retain the atmosphere indicator.");
                        window.ClearAlerts();
                        Require(ActiveAlerts().Length == 0, "Disconnect should clear stale alerts.");
                        var shipFrame = SyntheticScenarios.Frames().Single(frame => frame.Vehicle != null);
                        window.ApplySnapshot(TelemetrySnapshot.From(shipFrame));
                        foreach (var action in new[] { TabAction.Tab1, TabAction.Tab2, TabAction.Tab3, TabAction.Tab4, TabAction.Tab5 })
                        {
                            window.Navigate(action);
                            int position = (int)action - (int)TabAction.Tab1 + 1;
                            Require(ActiveTab() == template.States.Single(state => state.When == "ship").Pages[position - 1].Title, $"Wrong ship page for {action}.");
                        }
                        window.Navigate(TabAction.Tab3);
                        System.Windows.Controls.Image Art() => canvas.Children.OfType<System.Windows.Controls.Image>().Single();
                        var snapshot = TelemetrySnapshot.From(shipFrame);
                        Require(template.Accent("Drake Interplanetary", null) == "#FFFFAB64" &&
                            template.Accent("", "ANVL_C8R_Pisces") == "#FF30D8AE" &&
                            template.Accent("other", "other") == "#FF55DCEC" &&
                            template.Palette("Drake", null)["background"] == "#FF170F08" &&
                            template.Palette(null, "ANVL_Liberator")["art"] == "#FF4AFFC3", "Manufacturer palettes must resolve with fallback.");
                        // Wire excerpts from the two Gladius LIVE captures retain only annunciators and power.
                        const string enginesOff = "GigSJjoUCAEQBBgCIAEoAjACOAFAAUgBUAFKDggBGAEgASgBOAFAAUgB";
                        const string starting = "GigSJjoUCAEQBBgGIAEoAjACOAFAAUgBUAFKDggBGAEgASgBOAFAAUgB";
                        const string lowerPips = "GioSKDoUCAEQBBgBIAEoAjACOAFAAUgBUAFKEAgBEAEYASABKAE4AUABSAE=";
                        const string fourPips = "GioSKDoUCAEQARgBIAEoAjACOAFAAUgBUAFKEAgBEAEYASABKAE4AUABSAE=";
                        string ReadMetric(string label)
                        {
                            var fields = canvas.Children.OfType<System.Windows.Controls.TextBlock>().ToList();
                            var index = fields.FindIndex(field => field.Text == label);
                            Require(index >= 0, $"Self Status missing {label}.");
                            return fields[index + 1].Text;
                        }
                        void CheckFrame(string encoded, string wpn, string thr, string engines)
                        {
                            var frame = FleetLink.Core.Wire.TelemetryStreamResponse.Parser
                                .ParseFrom(Convert.FromBase64String(encoded));
                            frame.Vehicle.State.ClassName = "AEGS_Gladius";
                            frame.Vehicle.State.Name = "Gladius";
                            window.ApplySnapshot(TelemetrySnapshot.From(frame));
                            window.Navigate(TabAction.Tab3);
                            Require(ReadMetric("WPN") == wpn && ReadMetric("THR") == thr &&
                                ReadMetric("WEAPONS") == "ON" && ReadMetric("ENGINES") == engines &&
                                ReadMetric("SHIELD GENERATORS") == "ON" && ReadMetric("SHIELD EMITTERS") == "ON",
                                "Gladius telemetry must update the visible lamps and independent switches.");
                        }
                        CheckFrame(enginesOff, "MINOR", "OFF", "OFF");
                        CheckFrame(starting, "MINOR", "MAJOR", "OFF");
                        CheckFrame(lowerPips, "MINOR", "NOMINAL", "ON");
                        CheckFrame(fourPips, "NOMINAL", "NOMINAL", "ON");
                        CheckFrame(lowerPips, "MINOR", "NOMINAL", "ON");
                        // The lower sweep had identical annunciator and power bytes at every setting.
                        foreach (var pips in new[] { 3, 2, 1, 2, 3 })
                            CheckFrame(lowerPips, "MINOR", "NOMINAL", "ON");
                        window.ApplySnapshot(snapshot);
                        window.Navigate(TabAction.Tab3);
                        // Minimal LIVE wire fragments: vehicle.state.annunciators.6 and flight.instruments.2.
                        foreach (var (hex, mode, hydrogen) in new[]
                        {
                            ("1A0F120D3A02300242071A05150000803F", "SCM", "100%"),
                            ("1A0F120D3A02300142071A05150000003F", "NAV", "50%"),
                            ("1A0F120D3A02300242071A051500000000", "SCM", "0%"),
                            ("1A0612043A02307F", "—", "—"),
                            ("1A06120462020801", "NAV", "—")
                        })
                        {
                            var liveFrame = FleetLink.Core.Wire.TelemetryStreamResponse.Parser
                                .ParseFrom(Convert.FromHexString(hex));
                            var live = TelemetrySnapshot.From(liveFrame);
                            Require(live.MasterMode == mode && live.HydrogenFuel == hydrogen && live.QuantumFuel == "—",
                                "Decode LIVE master mode and fractional hydrogen, preserving unavailable fuel.");
                        }
                        var indicatorFrame = shipFrame.Clone();
                        foreach (int percent in new[] { 0, 25, 75, 100 })
                        {
                            indicatorFrame.Vehicle.State.Shields.Level = percent;
                            var update = TelemetrySnapshot.From(indicatorFrame);
                            window.ApplySnapshot(update);
                            Require(update.ShieldPercent == percent && update.Shields == $"{percent}%" &&
                                ActiveTab() == "SELF STATUS", "Shield charge should update on the active systems page.");
                        }
                        indicatorFrame.Vehicle.State.Shields = null;
                        Require(TelemetrySnapshot.From(indicatorFrame).ShieldPercent == null, "Missing shields must remain unknown.");
                        Require(ShipCatalog.Find(fixtureClass.ToUpperInvariant())?.Name == "After-build ship", "External catalog entry missing.");
                        Require((snapshot with { ShipClass = fixtureClass }).GetValue("ship.shieldLayout") == "quadrant" &&
                            (snapshot with { ShipClass = "unknown" }).GetValue("ship.shieldLayout") == "unknown",
                            "Shield layout must resolve from metadata and support unclassified ships.");
                        foreach (var (shipClass, definition) in ShipCatalog.Ships)
                        {
                            window.ApplySnapshot(snapshot with { ShipClass = shipClass });
                            window.Navigate(TabAction.Tab3);
                            Require((snapshot with { ShipClass = shipClass }).GetValue("ship.name") == definition.Name,
                                $"Catalog display name missing for {shipClass}.");
                            Require(definition.Image == null ? Art().Source == null : Art().Source is System.Windows.Media.Imaging.BitmapSource,
                                $"Systems must load the configured artwork for {shipClass}.");
                        }
                        window.ApplySnapshot(snapshot with { ShipClass = "unknown" });
                        window.Navigate(TabAction.Tab3);
                        Require(Art().Source == null, "An unknown hull must clear the previous ship image.");
                        var foot = TelemetrySnapshot.From(SyntheticScenarios.Frames().First(frame => frame.Actor.State.Locomotion.ToString() == "OnFoot"));
                        window.ApplySnapshot(foot);
                        window.Navigate(TabAction.Tab2);
                        window.ApplySnapshot(snapshot);
                        Require(ActiveTab() == "SELF STATUS", "Returning to the Pisces must restore Systems.");
                        window.ApplySnapshot(snapshot with { ShipClass = "DRAK_Vulture" });
                        window.Navigate(TabAction.Tab5);
                        window.ApplySnapshot(foot);
                        Require(ActiveTab() == "ENVIRONMENT", "Returning on foot must restore Environment.");
                        window.ApplySnapshot(snapshot with { ShipClass = "DRAK_Vulture" });
                        Require(ActiveTab() == "LANDING", "Reboarding the Vulture must restore Landing.");
                        window.ApplySnapshot(snapshot);
                        Require(ActiveTab() == "SELF STATUS", "Switching directly between ships must restore each ship's page.");
                        var restored = AppSettingsStore.Parse(System.Text.Json.JsonSerializer.Serialize(pageSettings));
                        Require(restored.Slots[0].SelectedPages["ship/DRAK_VULTURE"] == "landing" &&
                            restored.Slots[1].SelectedPages.Count == 0, "Restart must retain selections independently per MFD slot.");
                        Require(window.Topmost == fullscreen && window.ShowInTaskbar != fullscreen, "Wrong panel window mode.");
                        Require(window.ResizeMode == (fullscreen ? System.Windows.ResizeMode.NoResize : System.Windows.ResizeMode.CanResize),
                            "Floating panels should support resizing.");
                        Require(window.WindowStyle == (fullscreen ? System.Windows.WindowStyle.None : System.Windows.WindowStyle.SingleBorderWindow),
                            "Only floating panels should have a title bar.");
                    }
                    finally { window.Close(); }
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException("Panel window checks failed.", failure);
    }

    private static void VerifyGameLogReader()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "Game.log");
            var events = new List<GameLogEvent>();
            var reader = new GameLogReader(path);
            File.WriteAllText(path, "<Quantum Drive Arrived - old event>\n");
            reader.ReadAvailable(events.Add);
            Require(events.Count == 0, "Existing log history must not surface as live events.");

            File.AppendAllText(path, "<Unrelated player event>\n<Quantum Drive ");
            reader.ReadAvailable(events.Add);
            Require(events.Count == 0, "Ignore unrelated and partial lines.");
            File.AppendAllText(path, "Arrived - Arrived at Final Destination>\r\n");
            reader.ReadAvailable(events.Add);
            reader.ReadAvailable(events.Add);
            Require(events.SequenceEqual([GameLogEvent.QuantumArrival]), "A complete arrival should be emitted once.");

            File.WriteAllText(path, "<Quantum Drive Arrived - " + new string('x', 200) + ">\n");
            reader.ReadAvailable(events.Add);
            Require(events.Count == 2, "A replaced log can already be larger than the previous file.");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void VerifyTemplates()
    {
        var custom = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(custom.FullName, "custom.xml"), """
                <panel id="custom" palettes="colours.xml"><state id="ship" when="ship" title="Ship">
                  <page src="cargo.xml" />
                </state></panel>
                """);
            File.WriteAllText(Path.Combine(custom.FullName, "cargo.xml"), """<page id="cargo" title="Cargo" />""");
            File.WriteAllText(Path.Combine(custom.FullName, "colours.xml"), """<palettes defaultAccent="#FFFF00FF" />""");
            var folder = Directory.CreateDirectory(Path.Combine(custom.FullName, "my-pack")).FullName;
            File.WriteAllText(Path.Combine(folder, "pack.xml"), """<pack id="crew" name="Crew"><template src="engineer.xml"/></pack>""");
            File.WriteAllText(Path.Combine(folder, "engineer.xml"), """<panel id="engineer" designWidth="1200"><state id="all" when="*" title="Engineering"><page id="power" title="Power"/></state></panel>""");
            var stock = Path.Combine(AppContext.BaseDirectory, "Templates");
            var catalog = LayoutCatalog.Discover(stock, custom.FullName);
            var slot = new SlotEditor(0, new MfdSlot(), Array.Empty<DisplayInfo>(), catalog);
            slot.Pack = catalog.Resolve("crew");
            slot.RefreshPacks(LayoutCatalog.Discover(stock, custom.FullName));
            var saved = slot.Save();
            Require(saved.PackId == "crew" && saved.TemplateId == "engineer", "Pack selection must survive refresh and save.");
            Require(slot.Template.Accent("DRAK", null) == catalog.Packs[0].Templates[0].Accent("DRAK", null), "Packs inherit manufacturer colours.");
            File.WriteAllText(Path.Combine(folder, "pack.xml"), "<broken");
            var recovered = LayoutCatalog.Discover(stock, custom.FullName);
            Require(recovered.Resolve("crew").Id == "default" && recovered.Warnings.Count == 1, "Invalid user pack must leave the stock pack available.");
            var customPanel = PanelTemplate.Load(Path.Combine(custom.FullName, "custom.xml"));
            Require(customPanel.States.Single().Pages.Single().Id == "cargo" &&
                customPanel.Accent("unknown", "unknown") == "#FFFF00FF",
                "A standalone MFD must resolve page references and its configured palette fallback.");
        }
        finally
        {
            custom.Delete(true);
        }

        var directory = Path.Combine(AppContext.BaseDirectory, "Templates");
        var catalogues = LayoutCatalog.Discover(directory, Path.Combine(directory, "missing"));
        var pack = catalogues.Resolve("default");
        var calibration = catalogues.Resolve("calibration");
        Require(calibration.Id == "calibration" && calibration.Templates.Count == 6 &&
            calibration.Templates.All(t => t.FullBleed),
            "All six diagnostic layouts belong in Calibration.");
        var migrated = AppSettingsStore.Parse("""{"Slots":[{"PackId":"default","TemplateId":"winwing-alignment"}]}""");
        Require(migrated.Slots[0].PackId == "calibration" && migrated.Slots[0].TemplateId == "winwing-alignment",
            "Keep a previously selected edge test when its pack moves.");
        Require(pack.Templates.Select(t => t.Id).SequenceEqual(new[] { "standard", "wide", "landscape-1280", "landscape-1280x780", "fleet-view" }) &&
            pack.Resolve("missing").Id == "standard", "Default pack and fallback");
        var systems = pack.Resolve("standard").States.Single(state => state.When == "ship").Pages.Single(page => page.Id == "systems");
        Require(systems.Elements.Single(element => element.Type == "shieldRing").AnimateMs == 200,
            "The standard shield gauge must opt in to telemetry animation.");
        var fleetView = pack.Resolve("fleet-view");
        var discovery = fleetView.States.Single(state => state.When == "fleet-discovery").Pages.Single().Elements;
        var joinedPage = fleetView.States.Single(state => state.When == "fleet-joined").Pages.Single();
        Require(joinedPage.FadeInMs == 180 && fleetView.States.Single(state => state.When == "fleet-discovery").Pages.Single().FadeInMs == 0,
            "Page entry animation must be opt-in.");
        var joined = joinedPage.Elements;
        Require(fleetView.FullBleed && discovery.Any(e => e.Binding == "fleetlink.actions" && e.Type == "fleetAction") &&
            joined.Any(e => e.Binding == "fleetlink.ack" && e.Type == "fleetAction") &&
            joined.Any(e => e.Binding == "fleetlink.squad") &&
            joined.Any(e => e.Binding == "fleetlink.sharingNotice") &&
            joined.Any(e => e.Binding == "fleetlink.telemetry") &&
            joined.Any(e => e.Binding == "fleetlink.leave" && e.Type == "fleetAction") &&
            joined.All(e => e.Binding != "fleetlink.actions"),
            "FleetView needs separate discovery and joined panels with the appropriate actions.");
        var fleetSettings = AppSettingsStore.Parse("""{"FleetBreakInSlot":2,"FleetPanelOnly":true,"FleetPanelPackId":"custom","FleetPanelTemplateId":"fleet-wide"}""");
        fleetSettings = AppSettingsStore.Parse(System.Text.Json.JsonSerializer.Serialize(fleetSettings));
        Require(fleetSettings.FleetBreakInSlot == 2 && fleetSettings.FleetPanelOnly && fleetSettings.FleetPanelPackId == "custom" &&
            fleetSettings.FleetPanelTemplateId == "fleet-wide" && new AppSettings().FleetBreakInSlot is null,
            "The fleet break-in is opt-in and remembers its slot and layout.");
        var alignment = calibration.Resolve("winwing-alignment");
        Require(alignment.FullBleed && alignment.DesignWidth == 768 && alignment.DesignHeight == 768 &&
            alignment.States.Single().When == "*" && alignment.States.Single().Pages.Single().Elements.Count == 4,
            "Winwing alignment needs the full square aperture in every telemetry state.");
        foreach (var (id, height) in new[] { ("landscape-1280-alignment", 800), ("landscape-1280x780-alignment", 780) })
        {
            var edgeTest = calibration.Resolve(id);
            Require(edgeTest.FullBleed && edgeTest.DesignWidth == 1280 && edgeTest.DesignHeight == height &&
                edgeTest.States.Single().Pages.Single().Elements.Select(e => (e.X, e.Y, e.Width, e.Height))
                    .SequenceEqual(new[] { (0, 0, 1280, 2), (0, height - 2, 1280, 2), (0, 0, 2, height), (1278, 0, 2, height) }),
                $"{id} must mark all four inside edges.");
        }
        foreach (var template in pack.Templates.Where(t => t.Id != fleetView.Id))
        {
            var name = template.Id;
            Require(!template.FullBleed, $"{name} must keep the standard page controls.");
            var defaultPage = template.States.Single(state => state.When == "on-foot").DefaultPageId;
            Require(defaultPage == "vitals",
                $"{name} must restore its assigned on-foot page.");
            var ship = template.States.Single(state => state.When == "ship");
            Require(ship.Pages.Select(page => page.Id).SequenceEqual(new[] { "flight", "navigation", "systems", "fuel", "landing" }),
                $"{name} must offer all ship tabs in the same order.");
            Require(ship.DefaultPageId == "flight", "Incorrect ship default.");
            var eva = template.States.Single(state => state.When == "eva");
            Require(eva.DefaultPageId == defaultPage, $"{name} should retain its on-foot default in EVA.");
            foreach (var state in template.States.Where(state => state.When is "on-foot" or "eva"))
            {
                var page = state.Pages.Single(page => page.Id == "vitals");
                Require(state.Pages.Single(p => p.Id == "environment").Elements.Any(e => e.Binding == "environment.externalTemperature"), "Environment needs the ambient temperature binding.");
                foreach (var vital in new[] { "health", "hunger", "thirst", "bodyTemperature", "heartRate", "intoxication" })
                        Require(page.Elements.Any(element => element.Type == "gauge" && element.Binding == $"player.{vital}"),
                            $"{name} needs an on-foot gauge for {vital}.");
                foreach (var binding in new[] { "player.oxygen", "environment.externalTemperature", "environment.radiation", "environment.pressure", "environment.gravity" })
                    Require(state.Pages.Single(p => p.Id == "environment").Elements.Any(e => e.Type == "gauge" && e.Binding == binding),
                        $"{name} needs an Environment dial for {binding}.");
                var suit = page.Elements.Single(element => element.Type == "suitWireframe");
                Require(suit.Width > 0 && suit.Height > 0 && suit.X >= 0 && suit.Y >= 0
                    && suit.X + suit.Width <= template.DesignWidth && suit.Y + suit.Height <= template.DesignHeight,
                    $"{name} needs a visible suit diagram inside its {state.Id} canvas.");
            }
            var vitals = eva.Pages.Single(page => page.Id == "vitals");
            foreach (var binding in new[] { "player.health", "player.oxygen", "player.hunger", "player.thirst", "player.bodyTemperature", "player.heartRate" })
                Require(vitals.Elements.Any(element => element.Binding == binding), $"Missing EVA vital {binding}.");
            Require(eva.Pages.Any(page => page.Id == "environment"), $"{name} needs an EVA environment page.");
            Require((template.DesignWidth, template.DesignHeight) == (name switch { "standard" => (768, 768), "wide" => (1366, 768), "landscape-1280" => (1280, 800), "landscape-1280x780" => (1280, 780), _ => (0, 0) }), $"{name} design dimensions.");
            Require(template.States.Any(state => state.When == "ship"), $"{name} must define a ship state.");
            Require(template.States.Any(state => state.When == "on-foot"), $"{name} must define an on-foot state.");
            Require(template.States.Any(state => state.When == "eva"), $"{name} must define an EVA state.");
            Require(template.States.All(state => state.Pages.Count > 0), $"{name} states must contain pages.");
        }
    }

    private static void VerifyFleetViewPaging(DisplayInfo display)
    {
        var template = LayoutCatalog.Discover().Resolve("default").Resolve("fleet-view");
        var window = new MfdPanelWindow(template, display, 0, false);
        try
        {
            window.JoinFleet = _ => Task.CompletedTask;
            var upcoming = Enumerable.Range(1, 20).Select(index => new FleetLink.Contracts.DiscoverableFleet($"fleet-{index}", $"Fleet {index}")
                { Membership = "none", FleetTelemetryAvailable = true }).ToArray();
            window.SetFleetPanel(upcoming, template);
            window.ApplySnapshot(TelemetrySnapshot.From(SyntheticScenarios.Frames()[0]));
            Require(!Elements(window).OfType<System.Windows.Controls.ScrollViewer>().Any(), "Fleet discovery must paginate without scrollbars.");
            var next = Elements(window).OfType<System.Windows.Controls.Button>().Single(button => Equals(button.Content, "Next"));
            next.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(Elements(window).OfType<System.Windows.Controls.TextBlock>().Any(text => text.Text.Contains("Fleet 20")),
                "Discovery paging must make fleets beyond the first screen reachable.");

            var joined = upcoming[0] with
            {
                Membership = "joined",
                Telemetry = Enumerable.Range(1, 16)
                    .Select(index => new FleetLink.Contracts.FleetMemberTelemetry($"Pilot {index}", null, null, null)).ToArray(),
            };
            window.SetFleetPanel([joined], template, joined);
            Require(!Elements(window).OfType<System.Windows.Controls.ScrollViewer>().Any(), "Fleet telemetry must paginate without scrollbars.");
            next = Elements(window).OfType<System.Windows.Controls.Button>().Single(button => Equals(button.Content, "Next"));
            next.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(Elements(window).OfType<System.Windows.Controls.TextBlock>().Any(text => text.Text.Contains("Pilot 16")),
                "Squad telemetry paging must keep later members reachable.");
        }
        finally { window.Close(); }

        static IEnumerable<System.Windows.DependencyObject> Elements(System.Windows.DependencyObject node) =>
            System.Windows.LogicalTreeHelper.GetChildren(node).OfType<System.Windows.DependencyObject>()
                .SelectMany(child => new[] { child }.Concat(Elements(child)));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
