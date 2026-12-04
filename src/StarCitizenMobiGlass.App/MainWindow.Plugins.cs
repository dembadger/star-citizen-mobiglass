using System.IO;
using System.Windows;
using FleetLink.Desktop;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow
{
    private FleetLinkWindow? _fleetLink;
    private bool _stoppingPlugins;
    private bool _fleetLinkUpdate;

    private void InitializeFleetLink()
    {
        var directory = Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "FleetLink");
        try
        {
            _fleetLink = new FleetLinkWindow(directory, $"MobiGlass FleetLink - {Environment.MachineName}",
                _telemetry.WatchRawFramesAsync, embedded: true) { Owner = this };
            _fleetLink.SharingStatusChanged += RefreshFleetLinkStatus;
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
        FleetLinkShareButton.Content = _fleetLink.IsSharingRequested ? "Pause sharing" : "Start sharing";
        FleetLinkShareButton.IsEnabled = !_stoppingPlugins && _fleetLink.CanToggleSharing;
        PluginsButton.Content = _fleetLinkUpdate ? "Update available…" : "Settings…";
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
