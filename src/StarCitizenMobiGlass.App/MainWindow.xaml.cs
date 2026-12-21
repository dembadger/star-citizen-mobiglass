using System.ComponentModel;
using System.IO;
using System.Reflection;
using Forms = System.Windows.Forms;
using System.Windows;
using System.Windows.Threading;

namespace StarCitizenMobiGlass.App;

public partial class MainWindow : Window
{
    private readonly TelemetryClient _telemetry;
    private readonly FleetLink.Telemetry.TelemetryPassphraseSession _gamePassphrases;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly DispatcherTimer _displayTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Dictionary<int, MfdPanelWindow> _mfdWindows = [];
    private readonly List<RemoteScreenServer> _remoteServers = [];
    private long? _lastGameplayTick;
    private bool _preview;
    private Forms.NotifyIcon? _trayIcon;
    private WindowState _restoreState = WindowState.Normal;
    private bool _quitting;
    private readonly TelemetryRecorder _recorder = new();
    private string? _capturePath;
    private int _markerCount;
    private PanelControls? _controls;
    private AppSettings _settings = AppSettingsStore.Load();
    private TelemetrySnapshot? _latestSnapshot;

    public MainWindow()
    {
        _gamePassphrases = FleetLink.Desktop.GameTelemetryPassphrase.Create(() => this, modeless: true);
        _telemetry = new TelemetryClient(Environment.GetEnvironmentVariable("SCMOBIGLAS_TELEMETRY_ADDRESS") ?? "http://127.0.0.1:2942",
            passphrases: _gamePassphrases);
        InitializeComponent();
        var version = typeof(MainWindow).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(version))
        {
            var build = version.Split('+', 2);
            Title += build.Length == 2 ? $" · {build[0]} ({build[1][..Math.Min(8, build[1].Length)]})" : $" · {build[0]}";
        }
        RefreshDisplays();
        _displayTimer.Tick += (_, _) =>
        {
            if (IsVisible && WindowState != WindowState.Minimized) RefreshDisplays();
            if (_lastGameplayTick is long tick && Environment.TickCount64 - tick >= 10_000)
            {
                _lastGameplayTick = null;
                _latestSnapshot = null;
                CloseMfds();
            }
        };
        _displayTimer.Start();
        Loaded += (_, _) =>
        {
            if (_controls != null) return;
            StartLocalGameLog();
            InitializeFleetLink();
            _ = CheckForUpdateAsync(_cancellation.Token);
            _controls = new PanelControls(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            _controls.SetBindings(_settings.Slots);
            _controls.PageRequested += HandlePanelControl;
        };

        _telemetry.StatusChanged += status =>
            Dispatcher.InvokeAsync(() =>
            {
                ConnectionText.Text = status;
                if (status == "Streaming telemetry") return;
                _latestSnapshot = null;
                PowerText.Text = "—";
                foreach (var window in _mfdWindows.Values) window.ClearAlerts();
            }, DispatcherPriority.DataBind);
        _telemetry.SnapshotReceived += snapshot =>
            Dispatcher.InvokeAsync(() => ApplySnapshot(snapshot), DispatcherPriority.DataBind);

        _telemetry.FrameReceived += _recorder.Frame;
        _recorder.Failed += error => Dispatcher.InvokeAsync(() => SetRecording(false, $"Capture interrupted: {error}"));

        _ = _telemetry.RunAsync(_cancellation.Token);
    }

    private void StartLocalGameLog()
    {
        var path = Environment.GetEnvironmentVariable("SCMOBIGLAS_GAME_LOG");
        if (string.IsNullOrWhiteSpace(path))
            path = Path.Combine(GameLogReader.DefaultFolder, "Game.log");

        var reader = new GameLogReader(path);
        var token = _cancellation.Token;
        _ = Task.Run(() => reader.RunAsync(gameEvent =>
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested || gameEvent != GameLogEvent.QuantumArrival) return;
                var arrival = DateTimeOffset.UtcNow;
                LocalGameLogEvent.Text = $"Quantum arrival · {arrival.ToLocalTime():T}";
                _fleetLink?.ReportQuantumArrival(arrival);
                LocalGameLogEvent.Visibility = Visibility.Visible;
            }, DispatcherPriority.DataBind);
        }, token), token);
    }

    private void Record_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save telemetry capture to a new file",
            Filter = "Compressed telemetry capture (*.jsonl.gz)|*.jsonl.gz",
            FileName = $"SC-telemetry-{DateTime.Now:yyyyMMdd-HHmmss}.jsonl.gz"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _recorder.Start(dialog.FileName);
            _capturePath = dialog.FileName;
            _markerCount = 0;
            SetRecording(true, "Recording");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetRecording(false, $"Could not start capture: {ex.Message}");
        }
    }

    private void Marker_Click(object sender, RoutedEventArgs e)
    {
        _markerCount++;
        var label = MarkerLabel.Text.Trim();
        if (label.Length == 0) label = $"Event {_markerCount}";
        _recorder.Mark(label);
        CaptureStatus.Text = $"Recording · marked {label}";
        MarkerLabel.Clear();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => FinishCapture();

    private void FinishCapture()
    {
        try
        {
            _recorder.Stop();
            SetRecording(false, $"Saved {Path.GetFileName(_capturePath)}");
        }
        catch (IOException ex)
        {
            SetRecording(false, $"Could not finish capture: {ex.Message}");
            System.Windows.MessageBox.Show(this, ex.Message, "Telemetry capture");
        }
    }

    private void SetRecording(bool recording, string status)
    {
        RecordButton.IsEnabled = !recording;
        MarkerButton.IsEnabled = StopButton.IsEnabled = MarkerLabel.IsEnabled = recording;
        CaptureStatus.Text = status;
        CaptureStatus.ToolTip = _capturePath;
    }

    private async void ListActions_Click(object sender, RoutedEventArgs e)
    {
        ListActionsButton.IsEnabled = false;
        var token = _cancellation.Token;
        try
        {
            var actions = await _telemetry.ListActionsAsync(token);
            if (token.IsCancellationRequested) return;
            var output = new System.Windows.Controls.TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, Margin = new Thickness(12),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Text = actions.Count == 0 ? "The game returned no available actions." :
                    string.Join(Environment.NewLine, actions.Select(action =>
                        $"{action.Category}    {action.ActionName}{(action.Holdable ? "    [holdable]" : "")}"))
            };
            new Window { Owner = this, Title = $"Available game actions ({actions.Count})",
                Width = 720, Height = 520, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = output }.ShowDialog();
        }
        catch (Grpc.Core.RpcException ex) when (!token.IsCancellationRequested)
        {
            var message = ex.StatusCode == Grpc.Core.StatusCode.Unimplemented
                ? "This telemetry server does not expose action discovery."
                : $"Could not list actions ({ex.StatusCode}). Check the telemetry connection and try again.";
            System.Windows.MessageBox.Show(this, message, "Available game actions");
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally { ListActionsButton.IsEnabled = true; }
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
            _preview = !_lastGameplayTick.HasValue && _mfdWindows.Count > 0;
            OpenMfdsButton.Content = _preview ? "END PREVIEW" : "OPEN MFDs";
        }
    }

    private void OpenMfds_Click(object sender, RoutedEventArgs e)
    {
        if (_lastGameplayTick.HasValue)
        {
            LaunchMfds();
            return;
        }
        _preview = !_preview;
        if (_preview) LaunchMfds();
        else CloseMfds();
        _preview = _mfdWindows.Count > 0;
        OpenMfdsButton.Content = _preview ? "END PREVIEW" : "OPEN MFDs";
    }

    private void LaunchMfds()
    {
        try
        {
            var assignments = _settings.Resolve(DisplayDiscovery.GetDisplays());
            var catalog = LayoutCatalog.Discover();
            CloseMfds();
            var fleetPack = catalog.Resolve(_settings.FleetPanelPackId);
            _fleetBreakInTemplate = fleetPack.Templates.FirstOrDefault(panel => panel.Id == _settings.FleetPanelTemplateId)
                ?? catalog.Resolve("default").Resolve("fleet-view");
            var remotePanels = new Dictionary<string, Dictionary<int, MfdPanelWindow>>();
            for (int index = 0; index < _settings.Slots.Length; index++)
            {
                var slot = _settings.Slots[index];
                if (!slot.Enabled || slot.RemoteAddress is null) continue;
                var template = catalog.Resolve(slot.PackId).Resolve(slot.TemplateId);
                var bounds = new DisplayInfo("Browser", "", "", Visibility.Collapsed, 0, 0,
                    template.DesignWidth, template.DesignHeight, false);
                var window = new MfdPanelWindow(template, bounds, 0, false, slot.SelectedPages, _settings.Alerts);
                _mfdWindows.Add(index, window);
                UpdateFleetPanel(index, window);
                window.PageRemembered += SavePanelSettings;
                window.PrepareRemote(slot.RemoteFillPageWidth);
                if (_latestSnapshot != null) window.ApplySnapshot(_latestSnapshot);
                if (!remotePanels.TryGetValue(slot.RemoteAddress, out var panels))
                    remotePanels[slot.RemoteAddress] = panels = new();
                panels.Add(index + 1, window);
            }
            foreach (var (address, panels) in remotePanels)
                _remoteServers.Add(RemoteScreenServer.Start(address, panels));
            foreach (var (index, bounds, fullscreen) in assignments)
            {
                var template = catalog.Resolve(_settings.Slots[index].PackId).Resolve(_settings.Slots[index].TemplateId);
                var window = new MfdPanelWindow(template, bounds, _settings.Slots[index].Rotation, fullscreen, _settings.Slots[index].SelectedPages, _settings.Alerts, _settings.Slots[index].AlwaysOnTop)
                {
                    Title = $"Azimuth · MFD {index + 1}"
                };
                window.SetFit(_settings.Slots[index].Fit ?? new());
                _mfdWindows.Add(index, window);
                window.PageRemembered += SavePanelSettings;
                window.Closed += (_, _) => _mfdWindows.Remove(index);
                window.ShowActivated = false;
                if (_latestSnapshot != null) window.ApplySnapshot(_latestSnapshot);
                UpdateFleetPanel(index, window);
                if (!IsFleetOnlyMfd(index)) window.Show();
            }
        }
        catch (Exception ex)
        {
            CloseMfds();
            System.Windows.MessageBox.Show(this, $"Could not open the selected MFDs. {ex.Message}",
                "MFD setup", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void HandlePanelControl(int index, TabAction action)
    {
        if (!_mfdWindows.TryGetValue(index, out var window)) return;
        if (action is TabAction.FleetNext or TabAction.FleetJoin)
        {
            await window.HandleFleetBindingAsync(action);
            return;
        }
        var slot = _settings.Slots[index];
        var fit = slot.Fit ?? new();
        if (!ApertureFit.IsNudge(action))
        {
            window.Navigate(action);
            return;
        }
        if (window.WindowStyle != WindowStyle.None) return;
        var updated = fit.Nudge(action);
        if (updated == fit) return;
        window.SetFit(updated);
        _settings.Slots[index] = slot with { Fit = updated };
        SavePanelSettings();
    }

    private void SavePanelSettings()
    {
        try { AppSettingsStore.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show(this, $"Could not save the MFD settings. {ex.Message}", "MFD settings");
        }
    }

    private void CloseMfds()
    {
        foreach (var server in _remoteServers) server.Dispose();
        _remoteServers.Clear();
        foreach (var window in _mfdWindows.Values.ToArray())
            window.Close();
        _mfdWindows.Clear();
    }

    private void RefreshDisplays() => DisplaysList.ItemsSource = DisplayDiscovery.GetDisplays();

    private void ApplySnapshot(TelemetrySnapshot snapshot)
    {
        if (_quitting) return;
        if (snapshot.HasGameplayData)
        {
            var openPanels = !_lastGameplayTick.HasValue && !_preview;
            _lastGameplayTick = Environment.TickCount64;
            _latestSnapshot = snapshot;
            if (_preview)
            {
                _preview = false;
                OpenMfdsButton.Content = "OPEN MFDs";
            }
            if (openPanels && _settings.Slots.Any(slot => slot.Enabled)) LaunchMfds();
            else
            {
                foreach (var window in _mfdWindows.Values.ToArray()) window.ApplySnapshot(snapshot);
            }
        }

        PlayerModeText.Text = snapshot.ViewState == "ground" ? "Ground vehicle" : snapshot.PlayerMode;
        HealthMetric.Value = snapshot.Health;
        OxygenMetric.Value = snapshot.Oxygen;
        HungerMetric.Value = snapshot.Hunger;
        ThirstMetric.Value = snapshot.Thirst;
        BodyTempMetric.Value = snapshot.BodyTemperature;
        HeartRateMetric.Value = snapshot.HeartRate;
        EnvironmentText.Text = snapshot.Environment;
        AtmoAlert.Visibility = snapshot.Environment == "NOT BREATHABLE" ? Visibility.Visible : Visibility.Collapsed;

        PowerText.Text = snapshot.SubsystemPower;
        ShipNameText.Text = snapshot.DisplayShipName;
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

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState != WindowState.Minimized)
        {
            _restoreState = WindowState;
            return;
        }
        if (!_settings.MinimiseToTray || _quitting) return;

        if (_trayIcon == null)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open control window", null, (_, _) => RestoreControlWindow());
            _trayUpdateItem = menu.Items.Add("", null, (_, _) => RestartForUpdate());
            menu.Items.Add("Quit", null, (_, _) => Quit());
            _trayIcon = new Forms.NotifyIcon
            {
                Text = "Azimuth",
                ContextMenuStrip = menu
            };
            _trayIcon.DoubleClick += (_, _) => RestoreControlWindow();
        }
        RefreshTrayStatus();
        RefreshTrayUpdate();
        _trayIcon.Visible = true;
        Hide();
    }

    private void RestoreControlWindow()
    {
        Show();
        WindowState = _restoreState;
        Activate();
        if (_trayIcon != null) _trayIcon.Visible = false;
    }

    private void RefreshTrayStatus()
    {
        if (_quitting || _trayIcon is null) return;
        var (resource, label) = _fleetLink?.SharingState switch
        {
            FleetLink.Desktop.HostSharingState.Sharing => ("Companion.ico", "sharing"),
            FleetLink.Desktop.HostSharingState.Attention => ("Companion-Error.ico", "sharing needs attention"),
            _ => ("Companion-Offline.ico", "FleetLink disconnected")
        };
        _trayIcon.Text = $"Azimuth · {label}";
        if (_trayIcon.Tag as string == resource) return;
        var previous = _trayIcon.Icon;
        _trayIcon.Icon = new System.Drawing.Icon(typeof(MainWindow), resource);
        _trayIcon.Tag = resource;
        previous?.Dispose();
    }

    private void Quit_Click(object sender, RoutedEventArgs e) => Quit();

    private void Quit()
    {
        _quitting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (_quitting || !_settings.MinimiseOnClose)
        {
            if (_fleetLink is null) return;
            e.Cancel = true;
            _quitting = true;
            _ = StopPluginsAndCloseAsync();
            return;
        }
        e.Cancel = true;
        Dispatcher.InvokeAsync(() =>
        {
            if (!_quitting) WindowState = WindowState.Minimized;
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        _quitting = true;
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip?.Dispose();
            var icon = _trayIcon.Icon;
            _trayIcon.Dispose();
            icon?.Dispose();
        }
        _controls?.Dispose();
        _displayTimer.Stop();
        CloseMfds();
        _cancellation.Cancel();
        _telemetry.FrameReceived -= _recorder.Frame;
        if (StopButton.IsEnabled) FinishCapture();
        _telemetry.Dispose();
        _cancellation.Dispose();
        base.OnClosed(e);
    }
}
