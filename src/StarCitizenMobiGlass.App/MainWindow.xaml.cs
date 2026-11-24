using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow : Window
{
    private readonly TelemetryClient _telemetry = new(Environment.GetEnvironmentVariable("SCMOBIGLAS_TELEMETRY_ADDRESS") ?? "http://127.0.0.1:2942");
    private readonly CancellationTokenSource _cancellation = new();
    private readonly DispatcherTimer _displayTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Dictionary<int, MfdPanelWindow> _mfdWindows = [];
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
            _controls.SetBindings(_settings.Slots);
            _controls.PageRequested += (index, action) => _mfdWindows.GetValueOrDefault(index)?.Navigate(action);
            if (_settings.Slots.Any(slot => slot.Enabled))
                LaunchMfds();
        };

        _telemetry.StatusChanged += status =>
            Dispatcher.InvokeAsync(() =>
            {
                ConnectionText.Text = status;
                if (status == "Streaming telemetry") return;
                _latestSnapshot = null;
                foreach (var window in _mfdWindows.Values) window.ClearAlerts();
            }, DispatcherPriority.DataBind);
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
            _controls.SetBindings(_settings.Slots);
            LaunchMfds();
        }
    }

    private void OpenMfds_Click(object sender, RoutedEventArgs e) => LaunchMfds();

    private void LaunchMfds()
    {
        try
        {
            var assignments = _settings.Resolve(DisplayDiscovery.GetDisplays());
            var directory = Path.Combine(AppContext.BaseDirectory, "Templates");
            CloseMfds();
            foreach (var (index, bounds, fullscreen) in assignments)
            {
                var template = PanelTemplate.Load(Path.Combine(directory, index == 1 ? "right-mfd.xml" : "left-mfd.xml"));
                var window = new MfdPanelWindow(template, bounds, _settings.Slots[index].Rotation, fullscreen, _settings.Slots[index].SelectedPages, _settings.Alerts)
                {
                    Title = $"mobiGlas · MFD {index + 1}"
                };
                _mfdWindows.Add(index, window);
                window.PageRemembered += SavePageSelection;
                window.Closed += (_, _) => _mfdWindows.Remove(index);
                window.Show();
                if (_latestSnapshot != null) window.ApplySnapshot(_latestSnapshot);
            }
        }
        catch (Exception ex)
        {
            CloseMfds();
            System.Windows.MessageBox.Show(this, $"Could not open the selected MFDs. {ex.Message}",
                "MFD setup", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SavePageSelection()
    {
        try { AppSettingsStore.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show(this, $"Could not save the selected MFD page. {ex.Message}", "MFD settings");
        }
    }

    private void CloseMfds()
    {
        foreach (var window in _mfdWindows.Values.ToArray())
            window.Close();
        _mfdWindows.Clear();
    }

    private void RefreshDisplays() => DisplaysList.ItemsSource = DisplayDiscovery.GetDisplays();

    private void ApplySnapshot(TelemetrySnapshot snapshot)
    {
        _latestSnapshot = snapshot;
        foreach (var window in _mfdWindows.Values.ToArray())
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
