using System.Windows;
using System.Windows.Threading;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow : Window
{
    private readonly TelemetryClient _telemetry = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly DispatcherTimer _displayTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow()
    {
        InitializeComponent();
        RefreshDisplays();
        _displayTimer.Tick += (_, _) => RefreshDisplays();
        _displayTimer.Start();

        _telemetry.StatusChanged += status =>
            Dispatcher.InvokeAsync(() => ConnectionText.Text = status, DispatcherPriority.DataBind);
        _telemetry.SnapshotReceived += snapshot =>
            Dispatcher.InvokeAsync(() => ApplySnapshot(snapshot), DispatcherPriority.DataBind);

        _ = _telemetry.RunAsync(_cancellation.Token);
    }

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e) => RefreshDisplays();

    private void RefreshDisplays() => DisplaysList.ItemsSource = DisplayDiscovery.GetDisplays();

    private void ApplySnapshot(TelemetrySnapshot snapshot)
    {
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
        _displayTimer.Stop();
        _cancellation.Cancel();
        _telemetry.Dispose();
        _cancellation.Dispose();
        base.OnClosed(e);
    }
}
