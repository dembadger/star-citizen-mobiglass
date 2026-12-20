using System.IO;
using FleetLink.Contracts;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace StarCitizenMobiGlass.App;

public sealed partial class MfdPanelWindow : Window
{
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopmost = new(-1);

    private readonly PanelTemplate _standardTemplate;
    private PanelTemplate _template;
    private readonly Grid _aperture;
    private IReadOnlyList<DiscoverableFleet> _fleets = [];
    private DiscoverableFleet? _joinedFleet;
    private bool _fleetJoined;
    private string? _selectedFleetId;
    private readonly Dictionary<string, System.Windows.Controls.Button> _fleetButtons = new();
    private readonly Dictionary<string, int> _fleetPages = new();
    private readonly List<(StackPanel Panel, PanelElement Element)> _fleetTextPanels = [];
    internal Func<string, Task>? JoinFleet { get; set; }
    internal Func<string, string, Task>? AcknowledgeOrder { get; set; }
    private readonly DisplayInfo _display;
    private readonly int _rotation;
    private readonly Canvas _canvas;
    private readonly bool _fullscreen;
    private ApertureFit _fit = new();
    private readonly Viewbox _pageView;
    private readonly PlayerAlertStrip _alerts;
    private Dictionary<string, string> _colors;
    private readonly List<ShieldRing> _shieldRings = [];
    private readonly List<(VitalGauge Gauge, string Binding)> _vitalGauges = [];
    private readonly List<ShipTopView> _shipViews = [];
    private readonly System.Windows.Controls.Primitives.UniformGrid _pageButtons;
    private readonly List<(TextBlock Text, string Binding)> _boundText = [];
    private readonly Dictionary<string, string> _selectedPages;
    private string? _context;
    public event Action? PageRemembered;
    private PanelState? _state;
    private PanelPage? _page;
    private TelemetrySnapshot? _snapshot;
    private string _fleetRoster = NoFleetRoster;
    private const string NoFleetRoster = "Check for live fleets in FleetLink Settings.";
    private const int FleetRosterRows = 12;

    public MfdPanelWindow(PanelTemplate template, DisplayInfo display, int rotation, bool fullscreen, Dictionary<string, string>? selectedPages = null, AlertThresholds? thresholds = null, bool alwaysOnTop = false)
    {
        _alerts = new PlayerAlertStrip(thresholds ?? new());
        _selectedPages = selectedPages ?? new();
        _template = _standardTemplate = template;
        _colors = template.DefaultPalette;
        _alerts.SetPalette(BrushFrom);
        _display = display;
        _fullscreen = fullscreen;
        _rotation = rotation is 0 or 90 or 180 or 270 ? rotation : 0;

        Title = $"mobiGlas · {template.Id}";
        WindowStyle = fullscreen ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = fullscreen ? ResizeMode.NoResize : ResizeMode.CanResize;
        ShowInTaskbar = !fullscreen;
        Topmost = fullscreen || alwaysOnTop;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = display.Width;
        Height = display.Height;
        Left = display.X;
        Top = display.Y;
        Background = BrushFrom("background");

        _canvas = new Canvas
        {
            Width = template.DesignWidth,
            Height = template.DesignHeight,
            Background = BrushFrom("background")
        };
        _pageButtons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5 };

        // The Winwing bezel exposes the bottom square of the portrait LCD.
        var aperture = _aperture = new Grid
        {
            Width = template.DesignWidth,
            Height = template.DesignHeight,
            ClipToBounds = true,
            LayoutTransform = new RotateTransform(_rotation)
        };
        _pageView = new Viewbox { Stretch = Stretch.Uniform, Child = _canvas };
        ConfigureAperture();
        Content = new Viewbox
        {
            Stretch = Stretch.Uniform,
            VerticalAlignment = fullscreen ? System.Windows.VerticalAlignment.Bottom : System.Windows.VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Child = aperture
        };
        if (fullscreen)
            ((Viewbox)Content).SizeChanged += (_, _) => ApplyFit();
        SourceInitialized += (_, _) => PositionOnDisplay();
        Loaded += (_, _) => RefreshState();
    }

    private void ConfigureAperture()
    {
        var aperture = _aperture;
        aperture.Children.Clear();
        aperture.RowDefinitions.Clear();
        aperture.Width = _canvas.Width = _template.DesignWidth;
        aperture.Height = _canvas.Height = _template.DesignHeight;
        Grid.SetRow(_pageView, 0);
        if (!_template.FullBleed)
        {
            aperture.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            aperture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            aperture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _pageButtons.Margin = new Thickness(12, 24, 12, 0);
            aperture.Children.Add(_pageButtons);
            Grid.SetRow(_alerts, 1);
            Grid.SetRow(_pageView, 2);
        }
        aperture.Children.Add(_pageView);
        if (!_template.FullBleed) aperture.Children.Add(_alerts);
    }

    public void SetFit(ApertureFit fit)
    {
        _fit = fit;
        ApplyFit();
    }

    private void ApplyFit()
    {
        if (!_fullscreen || Content is not Viewbox view || view.ActualWidth <= 0 || view.ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(view);
        var matrix = _fit.Transform(view.ActualWidth, view.ActualHeight, dpi.DpiScaleX, dpi.DpiScaleY);
        view.RenderTransform = new MatrixTransform(matrix);
    }

    public void UseCalibrationOutline()
    {
        var view = (Viewbox)Content;
        view.Child = new Border
        {
            Width = _template.DesignWidth, Height = _template.DesignHeight,
            LayoutTransform = new RotateTransform(_rotation),
            Background = System.Windows.Media.Brushes.Black, BorderBrush = System.Windows.Media.Brushes.White,
            BorderThickness = new Thickness(2)
        };
    }

    internal void SetFleetNames(IReadOnlyList<string> names)
    {
        _fleetRoster = names.Count == 0 ? NoFleetRoster : string.Join("\n", names.Take(FleetRosterRows));
        if (names.Count > FleetRosterRows) _fleetRoster += $"\n+ {names.Count - FleetRosterRows} more in FleetLink Settings";
        foreach (var (text, binding) in _boundText)
            if (binding is "fleetlink.roster" or "fleetlink.discoveryStatus") text.Text = Resolve(binding, "");
    }

    internal void SetFleetPanel(IReadOnlyList<DiscoverableFleet> fleets, PanelTemplate? breakIn,
        DiscoverableFleet? joinedFleet = null, bool remoteJoined = false)
    {
        var template = breakIn ?? _standardTemplate;
        var joined = joinedFleet is not null || remoteJoined;
        var membershipChanged = _fleetJoined != joined;
        var previousFleetId = _joinedFleet?.Id;
        var sameJoinedActions = _joinedFleet is { } previous && joinedFleet is not null &&
            previous.Id == joinedFleet.Id && NextOrder(previous)?.Id == NextOrder(joinedFleet)?.Id;
        var changed = !_fleets.Select(fleet => (fleet.Id, fleet.Name, fleet.MembershipAction, fleet.MembershipLabel))
            .SequenceEqual(fleets.Select(fleet => (fleet.Id, fleet.Name, fleet.MembershipAction, fleet.MembershipLabel)))
            || _joinedFleet != joinedFleet;
        _fleets = fleets;
        _joinedFleet = joinedFleet;
        _fleetJoined = joined;
        if (membershipChanged || previousFleetId != joinedFleet?.Id) _fleetPages.Clear();
        if (_template != template)
        {
            _template = template;
            _state = null;
            ConfigureAperture();
            RefreshRemoteTemplate();
            RefreshState();
        }
        else if (membershipChanged && _template.States.Any(state => state.When == "fleet-joined"))
        {
            RefreshRemoteTemplate();
            RefreshState();
        }
        else if (changed && _page?.Elements.Any(item => item.Binding.StartsWith("fleetlink.", StringComparison.Ordinal)) == true)
        {
            if (sameJoinedActions && _state?.When == "fleet-joined")
            {
                UpdateBindings();
                foreach (var (panel, element) in _fleetTextPanels) RenderFleetTextPanel(panel, element);
            }
            else RenderPage();
        }
    }

    internal async Task HandleFleetBindingAsync(TabAction action)
    {
        if (JoinFleet is not { } join || _page?.Elements.Any(item => item.Binding == "fleetlink.actions") != true) return;
        var available = _fleets.Where(fleet => fleet.Membership == "none").ToList();
        if (available.Count == 0) return;
        var index = available.FindIndex(fleet => fleet.Id == _selectedFleetId);
        if (action == TabAction.FleetNext)
            SelectFleet(available[(index + 1) % available.Count].Id, reveal: true);
        else
            await join(available[Math.Max(0, index)].Id);
    }

    private void SelectFleet(string? fleetId, bool reveal = false)
    {
        _selectedFleetId = fleetId;
        if (reveal && fleetId is not null && !_fleetButtons.ContainsKey(fleetId) &&
            _page?.Elements.FirstOrDefault(item => item.Binding == "fleetlink.actions") is { } list)
        {
            var actions = FleetActionRows();
            var index = Array.FindIndex(actions, row => row.Id == fleetId);
            if (index >= 0)
            {
                _fleetPages[list.Binding] = index / FleetPageSize(list.Height, 44, actions.Length);
                RenderPage();
            }
        }
        foreach (var (id, button) in _fleetButtons)
        {
            bool selected = id == fleetId;
            button.Background = BrushFrom(selected ? "accent" : "surface");
            button.Foreground = BrushFrom(selected ? "onAccent" : "text");
        }
    }

    private (string Label, Func<Task> Execute)? GetFleetAction(string binding)
    {
        if (binding == "fleetlink.ack" && AcknowledgeOrder is { } acknowledge &&
            _joinedFleet is { } ordered && NextOrder(ordered) is { } order)
            return ($"Acknowledge {order.Scope} order", () => acknowledge(ordered.Id, order.Id));
        if (binding == "fleetlink.leave" && JoinFleet is { } leave && _joinedFleet is { } joined)
            return ("Leave fleet", () => leave(joined.Id));

        const string prefix = "fleetlink.join.";
        if (JoinFleet is not { } change || !binding.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(binding.AsSpan(prefix.Length), out int row) || row < 1 || row > _fleets.Count)
            return null;
        var fleet = _fleets[row - 1];
        return fleet.MembershipAction is { } action
            ? ($"{fleet.Name.ReplaceLineEndings(" ")} · {action}", () => change(fleet.Id))
            : null;
    }

    public void ClearAlerts() => _alerts.Update(null);

    public void ApplySnapshot(TelemetrySnapshot snapshot)
    {
        _snapshot = snapshot;
        RefreshState();
        _alerts.Update(snapshot);
    }

    private PanelState ResolveState(string stateKey) =>
        _template.States.FirstOrDefault(state => state.When.Equals(stateKey, StringComparison.OrdinalIgnoreCase))
        ?? _template.States.FirstOrDefault(state => state.When == "*")
        ?? _template.States[0];

    private void RefreshState()
    {
        var mode = _snapshot?.ViewState ?? "on-foot";
        var fleetState = _template.States.FirstOrDefault(state => state.When == (_fleetJoined ? "fleet-joined" : "fleet-discovery"));
        var state = fleetState ?? ResolveState(mode);
        var context = fleetState?.When ?? (mode == "ship" ? $"ship/{_snapshot!.ShipClass.ToUpperInvariant()}" : mode);
        var colors = fleetState is null && mode == "ship" ? _template.Palette(_snapshot?.Manufacturer, _snapshot?.ShipClass) : _template.DefaultPalette;
        bool recolour = colors != _colors;
        _colors = colors;
        if (recolour)
        {
            Background = _canvas.Background = BrushFrom("background");
            _alerts.SetPalette(BrushFrom);
        }
        if (_context == context && _state == state && recolour)
        {
            BuildPageButtons();
            RenderPage();
            return;
        }
        if (_context == context && _state == state)
        {
            UpdateBindings();
            return;
        }

        var previousPage = _page;
        _context = context;
        _state = state;
        var saved = _selectedPages.GetValueOrDefault(context);
        _page = state.Pages.FirstOrDefault(page => page.Id == saved)
            ?? state.Pages.First(page => page.Id == state.DefaultPageId);
        BuildPageButtons();
        RenderPage();
        if (previousPage != _page) AnimatePageEntry();
    }

    public string PanelId => _template.Id;

    public void Navigate(TabAction action)
    {
        if (_state is null || _page is null) return;
        var pages = _state.Pages;
        int index;
        if (action is TabAction.Next or TabAction.Previous)
        {
            int current = pages.ToList().IndexOf(_page);
            int step = action == TabAction.Next ? 1 : -1;
            index = (current + step + pages.Count) % pages.Count;
        }
        else index = (int)action - (int)TabAction.Tab1;
        if (index >= 0 && index < pages.Count && pages[index] != _page)
            SelectPage(pages[index]);
    }

    private void SelectPage(PanelPage page)
    {
        if (_context is null || _page == page) return;
        _page = page;
        if (_template == _standardTemplate)
        {
            _selectedPages[_context] = page.Id;
            PageRemembered?.Invoke();
        }
        BuildPageButtons();
        RenderPage();
        AnimatePageEntry();
    }

    private void AnimatePageEntry()
    {
        _canvas.BeginAnimation(OpacityProperty, null);
        if (_page is not { FadeInMs: > 0 } page || _remoteView is not null || !SystemParameters.ClientAreaAnimation) return;
        _canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(page.FadeInMs))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private void BuildPageButtons()
    {
        _pageButtons.Children.Clear();
        if (_state is null) return;
        foreach (var page in _state.Pages)
        {
            var active = page.Id == _page?.Id;
            var button = new System.Windows.Controls.Button
            {
                Content = page.Title,
                Padding = new Thickness(4, 7, 4, 7),
                Margin = new Thickness(5, 4, 5, 4),
                Background = BrushFrom(active ? "accent" : "surface"),
                Foreground = BrushFrom(active ? "onAccent" : "text"),
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                FontSize = 16,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "Selected" : "");
            button.Click += (_, _) => SelectPage(page);
            _pageButtons.Children.Add(button);
        }
    }

    private void RenderPage()
    {
        _canvas.Children.Clear();
        _boundText.Clear();
        _fleetTextPanels.Clear();
        _fleetButtons.Clear();
        _shipViews.Clear();
        _shieldRings.Clear();
        _vitalGauges.Clear();
        if (_state is null || _page is null) return;

        foreach (var item in _page.Elements)
        {
            if (item.Type == "fleetAction" && item.Binding == "fleetlink.actions")
            {
                var actions = FleetActionRows();
                if (actions.Length > 0)
                {
                    var buttons = PlaceFleetPanel(item);
                    RenderFleetPages(buttons, item, actions.Length, 44, index =>
                    {
                        var (fleetId, action) = actions[index];
                        var button = new System.Windows.Controls.Button
                        {
                            Content = new TextBlock { Text = action.Label, FontSize = item.FontSize,
                                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Math.Max(1, item.Width - 24) }, Height = 40,
                            Margin = new Thickness(0, 0, 0, 4), ToolTip = action.Label,
                            Background = BrushFrom("surface"), Foreground = BrushFrom("text")
                        };
                        _fleetButtons.Add(fleetId, button);
                        button.Click += async (_, _) =>
                        {
                            SelectFleet(fleetId);
                            await action.Execute();
                        };
                        return button;
                    });
                    if (!_fleets.Any(fleet => fleet.Id == _selectedFleetId && fleet.Membership == "none"))
                        _selectedFleetId = _fleets.FirstOrDefault(fleet => fleet.Membership == "none")?.Id;
                    SelectFleet(_selectedFleetId);
                }
                continue;
            }

            if (item.Type == "fleetAction")
            {
                if (GetFleetAction(item.Binding) is { } action)
                {
                    var button = new System.Windows.Controls.Button
                    {
                        Content = action.Label, Width = item.Width, Height = item.Height,
                        FontSize = item.FontSize, Background = BrushFrom("surface"), Foreground = BrushFrom("text")
                    };
                    button.Click += async (_, _) => await action.Execute();
                    Canvas.SetLeft(button, item.X);
                    Canvas.SetTop(button, item.Y);
                    _canvas.Children.Add(button);
                }
                continue;
            }
            if (item.Type == "suitWireframe")
            {
                var diagram = new System.Windows.Shapes.Path
                {
                    Data = SuitWireframe.Outline,
                    Stretch = Stretch.Uniform,
                    Width = item.Width,
                    Height = item.Height,
                    Stroke = BrushFrom(item.Color),
                    StrokeThickness = 2,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(diagram, item.X);
                Canvas.SetTop(diagram, item.Y);
                _canvas.Children.Add(diagram);
                continue;
            }
            if (item.Type == "shieldRing")
            {
                var ring = new ShieldRing(BrushFrom("accent"), BrushFrom("line"), item.AnimateMs) { Width = item.Width, Height = item.Height };
                Canvas.SetLeft(ring, item.X);
                Canvas.SetTop(ring, item.Y);
                UpdateShieldRing(ring);
                _canvas.Children.Add(ring);
                _shieldRings.Add(ring);
                continue;
            }
            if (item.Type == "shipTopView")
            {
                var view = new ShipTopView(((SolidColorBrush)BrushFrom("art")).Color) { Width = item.Width, Height = item.Height, Stretch = Stretch.Uniform };
                Canvas.SetLeft(view, item.X);
                Canvas.SetTop(view, item.Y);
                view.SetShip(_snapshot?.ShipClass);
                _shipViews.Add(view);
                _canvas.Children.Add(view);
                continue;
            }

            if (item.Type == "rule")
            {
                var rule = new Border
                {
                    Width = item.Width,
                    Height = Math.Max(1, item.Height),
                    Background = BrushFrom(item.Color)
                };
                Canvas.SetLeft(rule, item.X);
                Canvas.SetTop(rule, item.Y);
                _canvas.Children.Add(rule);
                continue;
            }

            if (item.Type is "metric" or "gauge")
            {
                var label = MakeText(item.Label, 13, "muted", true);
                var value = MakeText(Resolve(item.Binding, item.Value), item.FontSize, item.Color, item.Bold);
                Canvas.SetLeft(label, item.X);
                Canvas.SetTop(label, item.Y);
                Canvas.SetLeft(value, item.X);
                Canvas.SetTop(value, item.Y + 26);
                _canvas.Children.Add(label);
                _canvas.Children.Add(value);
                Bind(value, item.Binding);
                if (item.Type == "gauge")
                {
                    var gauge = new VitalGauge(BrushFrom(item.Color), BrushFrom("line"), item.AnimateMs)
                    {
                        Width = item.Width > 0 ? item.Width : 132,
                        Height = item.Height > 0 ? item.Height : 112,
                        IsHitTestVisible = false,
                    };
                    Canvas.SetLeft(gauge, item.X);
                    Canvas.SetTop(gauge, item.Y + 23);
                    label.Width = value.Width = gauge.Width;
                    label.TextAlignment = value.TextAlignment = TextAlignment.Center;
                    Canvas.SetTop(value, item.Y + 23 + (gauge.Height - item.FontSize * 1.2) / 2);
                    gauge.SetReading(_snapshot?.VitalPercent(item.Binding), allowAnimation: _remoteView is null);
                    _canvas.Children.Insert(_canvas.Children.IndexOf(value), gauge);
                    _vitalGauges.Add((gauge, item.Binding));
                }
                continue;
            }

            if (item.Height > 0 && (IsFleetReadings(item.Binding) || item.Binding == "fleetlink.order"))
            {
                var panel = PlaceFleetPanel(item);
                _fleetTextPanels.Add((panel, item));
                RenderFleetTextPanel(panel, item);
                continue;
            }

            var text = MakeText(Resolve(item.Binding, item.Value), item.FontSize, item.Color, item.Bold);
            if (item.Width > 0) text.Width = item.Width;
            if (item.Height > 0) text.TextWrapping = TextWrapping.Wrap;
            if (IsFleetReadings(item.Binding)) RenderFleetReadings(text, item.Binding);
            Canvas.SetLeft(text, item.X);
            Canvas.SetTop(text, item.Y);
            _canvas.Children.Add(text);
            Bind(text, item.Binding);
        }
    }

    private (string Id, (string Label, Func<Task> Execute) Action)[] FleetActionRows() =>
        _fleets.Select((fleet, index) => (fleet.Id, Action: GetFleetAction($"fleetlink.join.{index + 1}")))
            .Where(row => row.Action.HasValue).Select(row => (row.Id, row.Action!.Value)).ToArray();

    private StackPanel PlaceFleetPanel(PanelElement item)
    {
        var panel = new StackPanel { Width = item.Width, Height = item.Height, ClipToBounds = true };
        Canvas.SetLeft(panel, item.X);
        Canvas.SetTop(panel, item.Y);
        _canvas.Children.Add(panel);
        return panel;
    }

    private const double FleetPagerHeight = 28;

    private static int FleetPageSize(double height, double rowHeight, int count) =>
        Math.Max(1, (int)((count * rowHeight <= height ? height : height - FleetPagerHeight) / rowHeight));

    private void RenderFleetPages(StackPanel panel, PanelElement item, int count, double rowHeight, Func<int, FrameworkElement> makeRow)
    {
        panel.Children.Clear();
        var size = FleetPageSize(item.Height, rowHeight, count);
        var pages = Math.Max(1, (count + size - 1) / size);
        var page = Math.Clamp(_fleetPages.GetValueOrDefault(item.Binding), 0, pages - 1);
        _fleetPages[item.Binding] = page;
        for (var index = page * size; index < Math.Min(count, (page + 1) * size); index++)
            panel.Children.Add(makeRow(index));
        if (pages == 1) return;

        var pager = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Height = FleetPagerHeight };
        AddPageButton("Previous", page - 1);
        var countLabel = MakeText($"{page + 1} / {pages}", 13, "muted", false);
        countLabel.Margin = new Thickness(8, 4, 8, 0);
        pager.Children.Add(countLabel);
        AddPageButton("Next", page + 1);
        panel.Children.Add(pager);

        void AddPageButton(string label, int destination)
        {
            var button = new System.Windows.Controls.Button
            {
                Content = label, IsEnabled = destination >= 0 && destination < pages,
                Padding = new Thickness(8, 2, 8, 2), FontSize = 13,
                Background = BrushFrom("surface"), Foreground = BrushFrom("text")
            };
            button.Click += (_, _) =>
            {
                _fleetPages[item.Binding] = destination;
                RenderPage();
            };
            pager.Children.Add(button);
        }
    }

    private TextBlock MakeText(string text, double size, string color, bool bold) => new()
    {
        Text = text,
        FontFamily = new System.Windows.Media.FontFamily("Consolas"),
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = BrushFrom(color),
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private void Bind(TextBlock text, string binding)
    {
        if (!string.IsNullOrWhiteSpace(binding))
            _boundText.Add((text, binding));
    }

    private string Resolve(string binding, string fallback) =>
        string.IsNullOrWhiteSpace(binding) ? fallback : binding switch
        {
            "fleetlink.roster" => _fleetRoster,
            "fleetlink.discoveryStatus" => JoinFleet is not null && _fleets.Any(fleet => fleet.MembershipAction is not null) ? "" : _fleetRoster,
            "fleetlink.name" => _joinedFleet?.Name.ReplaceLineEndings(" ") ?? "FLEET INFORMATION",
            "fleetlink.telemetry" or "fleetlink.vipTelemetry" => "",
            "fleetlink.vipTitle" => _joinedFleet?.Telemetry.Any(member => member.IsVip) == true ? "FLEET VIPs" : "",
            "fleetlink.squad" => _joinedFleet?.SquadName?.ReplaceLineEndings(" ") ?? "",
            "fleetlink.sharingNotice" => _joinedFleet?.SharingRequirementNotice ?? (_joinedFleet?.IsVip == true ? "VIP · Your shared telemetry is visible to this fleet" : ""),
            "fleetlink.ordersTitle" => "ORDERS",
            "fleetlink.order" => FormatFleetOrders(_joinedFleet),
            _ => _snapshot?.GetValue(binding) ?? "—"
        };

    private static IEnumerable<FleetOrder> FleetOrders(DiscoverableFleet? fleet) =>
        (fleet is { Orders.Count: > 0 } ? fleet.Orders : fleet?.Order is { } legacy ? [legacy] : Array.Empty<FleetOrder>())
        .OrderBy(order => order.Scope switch { "fleet" => 0, "squad" => 1, _ => 2 })
        .ThenByDescending(order => order.IssuedAt);

    private static FleetOrder? NextOrder(DiscoverableFleet? fleet) =>
        FleetOrders(fleet).FirstOrDefault(order => order.CanAcknowledge);

    private static string FormatFleetOrder(FleetOrder order)
    {
        var label = order.Scope switch { "fleet" => "Fleet", "squad" => "Squad", _ => "Individual" };
        var status = order.AcknowledgedAt.HasValue ? " · Acknowledged"
            : order.CanAcknowledge ? " · Ack requested" : "";
        return $"{label} · {order.Text.ReplaceLineEndings(" ")}{status}";
    }

    private static string FormatFleetOrders(DiscoverableFleet? fleet) =>
        fleet?.Orders.Count > 0 || fleet?.Order is not null
            ? string.Join(Environment.NewLine, FleetOrders(fleet).Select(FormatFleetOrder)) : "No active orders";

    private static bool IsFleetReadings(string binding) => binding is "fleetlink.telemetry" or "fleetlink.vipTelemetry";

    private void RenderFleetTextPanel(StackPanel panel, PanelElement item)
    {
        var vip = item.Binding == "fleetlink.vipTelemetry";
        var rows = item.Binding == "fleetlink.order"
            ? FleetOrders(_joinedFleet).Select(order => (Text: FormatFleetOrder(order), Critical: false)).ToArray()
            : _joinedFleet?.Telemetry.Where(member => member.IsVip == vip)
                .Select(member => (Text: member.Format(ShipCatalog.Find(member.Ship)?.Name).ReplaceLineEndings(" "),
                    Critical: member.IsCritical)).ToArray() ?? [];
        if (rows.Length == 0 && !vip)
            rows = [(item.Binding == "fleetlink.order" ? "No active orders" : "No squad telemetry available", false)];

        // Tighten dense pages a little, then paginate so type stays legible at MFD sizes.
        var size = rows.Length * (item.FontSize + 7) > item.Height ? Math.Max(14, item.FontSize - 2) : item.FontSize;
        var rowHeight = size + 7;
        RenderFleetPages(panel, item, rows.Length, rowHeight, index =>
        {
            var (value, critical) = rows[index];
            var row = MakeText(value, size, critical ? "#FFD2CF" : item.Color, critical || item.Bold);
            row.Height = rowHeight;
            row.Width = item.Width;
            row.ToolTip = value;
            if (critical) row.Background = BrushFrom("#67242B");
            return row;
        });
    }

    private void RenderFleetReadings(TextBlock text, string binding)
    {
        var vip = binding == "fleetlink.vipTelemetry";
        var rows = _joinedFleet?.Telemetry.Where(member => member.IsVip == vip).ToArray() ?? [];
        text.Inlines.Clear();
        if (rows.Length == 0)
        {
            if (!vip) text.Text = "No squad telemetry available";
            return;
        }

        foreach (var row in rows)
        {
            if (text.Inlines.Count > 0) text.Inlines.Add(new System.Windows.Documents.LineBreak());
            var run = new System.Windows.Documents.Run(row.Format(ShipCatalog.Find(row.Ship)?.Name));
            if (row.IsCritical)
            {
                run.Background = BrushFrom("#67242B");
                run.Foreground = BrushFrom("#FFD2CF");
                run.FontWeight = FontWeights.SemiBold;
            }
            text.Inlines.Add(run);
        }
    }

    private void UpdateShieldRing(ShieldRing ring) => ring.SetLevel(_snapshot?.ShieldPercent,
        _snapshot?.GetValue("ship.shieldLayout") == "quadrant", allowAnimation: _remoteView is null);

    private void UpdateBindings()
    {
        foreach (var ring in _shieldRings) UpdateShieldRing(ring);
        foreach (var (gauge, binding) in _vitalGauges)
            gauge.SetReading(_snapshot?.VitalPercent(binding), allowAnimation: _remoteView is null);
        foreach (var view in _shipViews) view.SetShip(_snapshot?.ShipClass);
        foreach (var (text, binding) in _boundText)
        {
            if (IsFleetReadings(binding)) RenderFleetReadings(text, binding);
            else text.Text = Resolve(binding, "—");
        }
    }

    private void PositionOnDisplay()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowPos(hwnd, Topmost ? HwndTopmost : IntPtr.Zero, _display.X, _display.Y, _display.Width, _display.Height,
            SwpNoActivate | SwpShowWindow);
    }

    private System.Windows.Media.Brush BrushFrom(string value)
    {
        try { return (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(_colors.GetValueOrDefault(value, value))!; }
        catch { return System.Windows.Media.Brushes.White; }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
