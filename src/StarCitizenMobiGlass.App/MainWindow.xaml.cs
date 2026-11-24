using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow : Window
{
    private readonly TelemetryClient _telemetry = new(Environment.GetEnvironmentVariable("SCMOBIGLAS_TELEMETRY_ADDRESS") ?? "http://127.0.0.1:2942");
    private readonly CancellationTokenSource _cancellation = new();
    private readonly DispatcherTimer _displayTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly List<MfdPanelWindow> _mfdWindows = [];
    private PanelControls? _controls;
    private AppSettings _settings = AppSettingsStore.Load();
    private TelemetrySnapshot? _latestSnapshot;

    public MainWindow()
    {
        InitializeComponent();
        RefreshDisplays();
        _displayTimer.Tick += (_, _) => RefreshDisplays();
        _displayTimer.Start();
        Loaded += (_, _) =>
        {
            _controls = new PanelControls(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            _controls.SetBindings(_settings.LeftNextPage, _settings.RightNextPage);
            _controls.NextPage += id => _mfdWindows.FirstOrDefault(window => window.PanelId == id)?.CyclePage();
            if (_settings.LeftDisplay is not null && _settings.RightDisplay is not null)
                LaunchMfds();
        };

        _telemetry.StatusChanged += status =>
            Dispatcher.InvokeAsync(() => ConnectionText.Text = status, DispatcherPriority.DataBind);
        _telemetry.SnapshotReceived += snapshot =>
            Dispatcher.InvokeAsync(() => ApplySnapshot(snapshot), DispatcherPriority.DataBind);

        _ = _telemetry.RunAsync(_cancellation.Token);
    }

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e) => RefreshDisplays();

    private void ConfigureMfds_Click(object sender, RoutedEventArgs e)
    {
        if (_controls is null) return;
        using var pause = _controls.PauseActions();
        var setup = new MfdSetupWindow(_settings, _controls) { Owner = this };
        if (setup.ShowDialog() == true && setup.SavedSettings is not null)
        {
            _settings = setup.SavedSettings;
            _controls.SetBindings(_settings.LeftNextPage, _settings.RightNextPage);
            LaunchMfds();
        }
    }

    private void OpenMfds_Click(object sender, RoutedEventArgs e) => LaunchMfds();

    private void LaunchMfds()
    {
        var displays = DisplayDiscovery.GetDisplays();
        var leftDisplay = displays.FirstOrDefault(display => display.DeviceName == _settings.LeftDisplay);
        var rightDisplay = displays.FirstOrDefault(display => display.DeviceName == _settings.RightDisplay);
        if (leftDisplay is null || rightDisplay is null)
        {
            System.Windows.MessageBox.Show(this, "The saved MFD display assignment is unavailable. Open SET UP and choose the displays again.",
                "MFD display not found", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        bool leftFullscreen = _settings.LeftFullscreen ?? PanelPlacement.DefaultFullscreen(leftDisplay, _settings.LeftPlacement);
        bool rightFullscreen = _settings.RightFullscreen ?? PanelPlacement.DefaultFullscreen(rightDisplay, _settings.RightPlacement);
        try
        {
            leftDisplay = PanelPlacement.Resolve(leftDisplay, _settings.LeftPlacement, leftFullscreen, false);
            rightDisplay = PanelPlacement.Resolve(rightDisplay, _settings.RightPlacement, rightFullscreen, true);
            if (leftFullscreen || rightFullscreen)
                PanelPlacement.CheckPair(leftDisplay, rightDisplay);
        }
        catch (ArgumentException ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message + " Open SET UP to adjust placement.",
                "MFD placement", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            CloseMfds();
            var templateDirectory = Path.Combine(AppContext.BaseDirectory, "Templates");
            var leftTemplate = PanelTemplate.Load(Path.Combine(templateDirectory, "left-mfd.xml"));
            var rightTemplate = PanelTemplate.Load(Path.Combine(templateDirectory, "right-mfd.xml"));
            var left = new MfdPanelWindow(leftTemplate, leftDisplay, _settings.LeftRotation, leftFullscreen);
            var right = new MfdPanelWindow(rightTemplate, rightDisplay, _settings.RightRotation, rightFullscreen);
            _mfdWindows.Add(left);
            _mfdWindows.Add(right);
            left.Closed += (_, _) => _mfdWindows.Remove(left);
            right.Closed += (_, _) => _mfdWindows.Remove(right);
            left.Show();
            right.Show();
            if (_latestSnapshot is not null)
            {
                left.ApplySnapshot(_latestSnapshot);
                right.ApplySnapshot(_latestSnapshot);
            }
        }
        catch (Exception ex)
        {
            CloseMfds();
            System.Windows.MessageBox.Show(this, $"Could not open the MFD templates. {ex.Message}",
                "MFD template error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CloseMfds()
    {
        foreach (var window in _mfdWindows.ToArray())
            window.Close();
        _mfdWindows.Clear();
    }

    private void RefreshDisplays() => DisplaysList.ItemsSource = DisplayDiscovery.GetDisplays();

    private void ApplySnapshot(TelemetrySnapshot snapshot)
    {
        _latestSnapshot = snapshot;
        foreach (var window in _mfdWindows.ToArray())
            window.ApplySnapshot(snapshot);

        PlayerModeText.Text = snapshot.PlayerMode;
        HealthMetric.Value = snapshot.Health;
        OxygenMetric.Value = snapshot.Oxygen;
        HungerMetric.Value = snapshot.Hunger;
        ThirstMetric.Value = snapshot.Thirst;
        BodyTempMetric.Value = snapshot.BodyTemperature;
        HeartRateMetric.Value = snapshot.HeartRate;
        EnvironmentText.Text = snapshot.Environment;
        AtmoAlert.Visibility = snapshot.Environment == "NOT BREATHABLE" ? Visibility.Visible : Visibility.Collapsed;

        ShipNameText.Text = snapshot.ShipName;
        ShipClassText.Text = snapshot.ShipClass;
        SpeedMetric.Value = snapshot.Speed;
        HeadingMetric.Value = snapshot.Heading;
        AltitudeMetric.Value = snapshot.Altitude;
        RadarAltitudeMetric.Value = snapshot.RadarAltitude;
        MasterModeMetric.Value = snapshot.MasterMode;
        HydrogenMetric.Value = snapshot.HydrogenFuel;
        QuantumMetric.Value = snapshot.QuantumFuel;
        ShieldsMetric.Value = snapshot.Shields;
    }

    protected override void OnClosed(EventArgs e)
    {
        _controls?.Dispose();
        _displayTimer.Stop();
        CloseMfds();
        _cancellation.Cancel();
        _telemetry.Dispose();
        _cancellation.Dispose();
        base.OnClosed(e);
    }
}
