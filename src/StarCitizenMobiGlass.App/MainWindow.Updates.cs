using System.Diagnostics;
using System.Windows;
using Velopack;
using Velopack.Sources;
using Forms = System.Windows.Forms;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow
{
    private UpdateManager? _updateManager;
    private VelopackAsset? _readyUpdate;
    private Forms.ToolStripItem? _trayUpdateItem;

    private async Task CheckForUpdateAsync(CancellationToken token)
    {
        bool downloading = false;
        try
        {
            var source = new GithubSource("https://github.com/dembadger/star-citizen-mobiglass", null, true);
            var testFeed = Environment.GetEnvironmentVariable("AZIMUTH_UPDATE_TEST_DIRECTORY");
            var manager = string.IsNullOrWhiteSpace(testFeed) ? new UpdateManager(source) : new UpdateManager(new SimpleFileSource(new System.IO.DirectoryInfo(testFeed)));
            if (!manager.IsInstalled) return;
            _updateManager = manager;
            var asset = manager.UpdatePendingRestart;
            if (asset == null)
            {
                var update = await manager.CheckForUpdatesAsync();
                if (token.IsCancellationRequested || update == null) return;
                asset = update.TargetFullRelease;
                var label = $"Downloading update {asset.Version}";
                downloading = true;
                ShowUpdate($"{label}…");
                IProgress<int> progress = new Progress<int>(percent =>
                {
                    if (downloading && !token.IsCancellationRequested) ShowUpdate($"{label} · {percent}%");
                });
                await manager.DownloadUpdatesAsync(update, progress.Report, token);
            }
            if (token.IsCancellationRequested) return;
            downloading = false;
            _readyUpdate = asset;
            ShowUpdate($"Update {asset.Version} is ready. Restart to apply it.");
            RestartUpdateButton.Visibility = Visibility.Visible;
            if (_trayIcon?.Visible == true)
                _trayIcon.ShowBalloonTip(5000, "Azimuth update ready", UpdateText.Text, Forms.ToolTipIcon.Info);
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                Trace.TraceWarning("Update check or download failed: {0}", error.Message);
                if (downloading) ShowUpdate("Update download failed. It will retry on the next launch.");
            }
        }
        finally { downloading = false; }
    }

    private void ShowUpdate(string message)
    {
        UpdateText.Text = message;
        UpdateBanner.Visibility = Visibility.Visible;
        RefreshTrayUpdate();
    }

    private void RefreshTrayUpdate()
    {
        if (_trayUpdateItem == null) return;
        _trayUpdateItem.Visible = UpdateBanner.Visibility == Visibility.Visible;
        _trayUpdateItem.Enabled = _readyUpdate != null;
        _trayUpdateItem.Text = _readyUpdate == null ? UpdateText.Text : $"Restart to apply update {_readyUpdate.Version}";
    }

    private void RestartUpdate_Click(object sender, RoutedEventArgs e) => RestartForUpdate();

    private void RestartForUpdate()
    {
        if (_quitting || _readyUpdate == null || _updateManager == null) return;
        try
        {
            _updateManager.WaitExitThenApplyUpdates(_readyUpdate, silent: true, restart: true);
        }
        catch (Exception error)
        {
            RestoreControlWindow();
            ShowUpdate($"Could not start the updater: {error.Message}");
            return;
        }
        Quit();
    }
}
