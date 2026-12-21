using System.IO;
using System.Windows;
using FleetLink.Contracts;
using FleetLink.Desktop;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow
{
    private FleetLinkWindow? _fleetLink;
    private bool _stoppingPlugins;
    private PanelTemplate? _fleetBreakInTemplate;
    private bool _fleetLinkUpdate;
    private IReadOnlyList<string> _fleetNames = Array.Empty<string>();

    private void InitializeFleetLink()
    {
        var directory = Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "FleetLink");
        try
        {
            var logPath = Environment.GetEnvironmentVariable("SCMOBIGLAS_GAME_LOG");
            _fleetLink = new FleetLinkWindow(directory, $"MobiGlass FleetLink - {Environment.MachineName}",
                _telemetry.WatchRawFramesAsync, embedded: true, gameLogFolder: Path.GetDirectoryName(logPath)) { Owner = this };
            _fleetLink.EnableTelemetryPassphraseRetry(_gamePassphrases.RetryPrompt);
            _fleetLink.SharingStatusChanged += RefreshFleetLinkStatus;
            _fleetLink.FleetListChanged += RefreshFleetView;
            _fleetLink.FleetsAvailable += names => _trayIcon?.ShowBalloonTip(5000,
                "FleetLink · live fleets", names, System.Windows.Forms.ToolTipIcon.Info);
            _fleetLink.UpdateAvailable += () =>
            {
                _fleetLinkUpdate = true;
                RefreshFleetLinkStatus();
            };
            RefreshFleetLinkStatus();
        }
        catch (Exception error)
        {
            PluginsButton.IsEnabled = false;
            FleetLinkStatus.Text = $"FleetLink unavailable. {error.Message}";
        }
    }

    private void Plugins_Click(object sender, RoutedEventArgs e)
    {
        if (_fleetLink is null) return;
        _fleetLink.Show();
        _fleetLink.Activate();
        _fleetLinkUpdate = false;
        RefreshFleetLinkStatus();
    }

    private void RefreshFleetLinkStatus()
    {
        if (_fleetLink is null) return;
        FleetLinkStatus.Text = _fleetLink.SharingDetails;
        RefreshTrayStatus();
        FleetLinkShareButton.Content = _fleetLink.SharingButtonText;
        FleetLinkShareButton.IsEnabled = !_stoppingPlugins && _fleetLink.CanToggleSharing;
        FleetLinkCheckButton.IsEnabled = !_stoppingPlugins && _fleetLink.CanCheckLiveFleets;
        FleetLinkFleets.IsEnabled = !_stoppingPlugins && _fleetLink.CanCheckLiveFleets;
        PluginsButton.Content = _fleetLinkUpdate ? "Update available…" : "Settings…";
    }

    private void RefreshFleetView()
    {
        if (_fleetLink is null) return;
        _fleetNames = _fleetLink.AvailableFleets.Select(fleet => fleet.Name.ReplaceLineEndings(" ")).ToArray();
        FleetLinkShareButton.Content = _fleetLink.SharingButtonText;
        FleetLinkFleets.ItemsSource = _fleetLink.AvailableFleets;
        FleetLinkFleetList.Visibility = _fleetNames.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FleetLinkRoster.Text = _fleetLink.FleetDiscoveryStatus;
        FleetLinkRoster.Visibility = FleetLinkRoster.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (index, window) in _mfdWindows) UpdateFleetPanel(index, window);
    }

    private bool IsFleetOnlyMfd(int index) => _settings.FleetPanelOnly && _settings.FleetBreakInSlot == index;

    private void UpdateFleetPanel(int index, MfdPanelWindow window)
    {
        window.SetFleetNames(_fleetNames);
        var showFleetPanel = index == _settings.FleetBreakInSlot && _fleetNames.Count > 0;
        var fleets = _fleetLink?.AvailableFleets ?? [];
        var joined = fleets.FirstOrDefault(fleet => fleet.Membership == "joined");
        var breakIn = showFleetPanel ? _fleetBreakInTemplate : null;
        if (_settings.Slots[index].RemoteAddress is not null)
        {
            window.SetFleetPanel([], breakIn, remoteJoined: joined is not null);
            return;
        }
        if (_fleetLink is not { } fleetLink) return;
        window.JoinFleet = fleetLink.ChangeFleetMembershipAsync;
        window.AcknowledgeOrder = fleetLink.AcknowledgeFleetOrderAsync;
        window.SetFleetPanel(fleets, breakIn, joined);
        if (!IsFleetOnlyMfd(index)) return;
        if (showFleetPanel && !window.IsVisible) window.Show();
        if (!showFleetPanel && window.IsVisible) window.Hide();
    }

    private async void FleetLinkCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_fleetLink is { CanCheckLiveFleets: true } && !_stoppingPlugins)
            await _fleetLink.CheckLiveFleetsAsync();
    }

    private async void FleetLinkMembership_Click(object sender, RoutedEventArgs e)
    {
        if (_fleetLink is { } fleetLink && !_stoppingPlugins &&
            sender is FrameworkElement { DataContext: DiscoverableFleet fleet })
        {
            await fleetLink.ChangeFleetMembershipAsync(fleet.Id);
        }
    }

    private async void FleetLinkShare_Click(object sender, RoutedEventArgs e)
    {
        if (_fleetLink is not null && !_stoppingPlugins)
            await _fleetLink.ToggleSharingAsync();
    }

    private async Task StopPluginsAndCloseAsync()
    {
        if (_stoppingPlugins) return;
        _stoppingPlugins = true;
        try { await _fleetLink!.StopAsync(); }
        finally
        {
            _fleetLink = null;
            _ = Dispatcher.BeginInvoke(Close);
        }
    }
}
