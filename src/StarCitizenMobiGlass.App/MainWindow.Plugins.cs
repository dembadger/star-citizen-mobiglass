using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Windows;
using FleetLink.Desktop;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow
{
    private FleetLinkWindow? _fleetLink;
    private bool _stoppingPlugins;

    private void InitializeFleetLink()
    {
        var directory = Path.Combine(Path.GetDirectoryName(AppSettingsStore.SettingsPath)!, "FleetLink");
        try
        {
            _fleetLink = new FleetLinkWindow(directory, $"MobiGlass FleetLink - {Environment.MachineName}",
                FleetLinkFrames, embedded: true) { Owner = this };
            _fleetLink.UpdateAvailable += () => PluginsButton.Content = "Plugins · update";
        }
        catch (Exception error)
        {
            PluginsButton.IsEnabled = false;
            PluginsButton.ToolTip = error.Message;
            System.Windows.Automation.AutomationProperties.SetHelpText(PluginsButton, error.Message);
        }
    }

    private void Plugins_Click(object sender, RoutedEventArgs e)
    {
        if (_fleetLink is null) return;
        _fleetLink.Show();
        _fleetLink.Activate();
        PluginsButton.Content = "Plugins";
    }

    private async IAsyncEnumerable<ReadOnlyMemory<byte>> FleetLinkFrames(
        [EnumeratorCancellation] CancellationToken token)
    {
        var input = Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(64)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        void Forward(byte[] frame) => input.Writer.TryWrite(frame);
        _telemetry.FrameReceived += Forward;
        try
        {
            await foreach (var frame in input.Reader.ReadAllAsync(token).ConfigureAwait(false))
                yield return frame;
        }
        finally { _telemetry.FrameReceived -= Forward; }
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
