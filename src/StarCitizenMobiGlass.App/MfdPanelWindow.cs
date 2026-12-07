using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace StarCitizenMobiGlass.App;

public sealed partial class MfdPanelWindow : Window
{
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopmost = new(-1);

    private readonly PanelTemplate _template;
    private readonly DisplayInfo _display;
    private readonly int _rotation;
    private readonly Canvas _canvas;
    private readonly bool _fullscreen;
    private ApertureFit _fit = new();
    private readonly Viewbox _pageView;
    private readonly PlayerAlertStrip _alerts;
    private Dictionary<string, string> _colors;
    private readonly List<ShieldRing> _shieldRings = [];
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
        _template = template;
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
        var aperture = new Grid
        {
            Width = template.DesignWidth,
            Height = template.DesignHeight,
            ClipToBounds = true,
            LayoutTransform = new RotateTransform(_rotation)
        };
        _pageView = new Viewbox { Stretch = Stretch.Uniform, Child = _canvas };
        if (!template.FullBleed)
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
        if (!template.FullBleed) aperture.Children.Add(_alerts);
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
            if (binding == "fleetlink.roster") text.Text = _fleetRoster;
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
        var state = ResolveState(mode);
        var context = mode == "ship" ? $"ship/{_snapshot!.ShipClass.ToUpperInvariant()}" : mode;
        var colors = mode == "ship" ? _template.Palette(_snapshot?.Manufacturer, _snapshot?.ShipClass) : _template.DefaultPalette;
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

        _context = context;
        _state = state;
        var saved = _selectedPages.GetValueOrDefault(context);
        _page = state.Pages.FirstOrDefault(page => page.Id == saved)
            ?? state.Pages.First(page => page.Id == state.DefaultPageId);
        BuildPageButtons();
        RenderPage();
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
        _selectedPages[_context] = page.Id;
        PageRemembered?.Invoke();
        BuildPageButtons();
        RenderPage();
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
            button.Click += (_, _) => SelectPage(page);
            _pageButtons.Children.Add(button);
        }
    }

    private void RenderPage()
    {
        _canvas.Children.Clear();
        _boundText.Clear();
        _shipViews.Clear();
        _shieldRings.Clear();
        if (_state is null || _page is null) return;

        if (!_template.FullBleed)
        {
            var title = MakeText(_state.Title, 19, "accent", true);
            Canvas.SetLeft(title, 44);
            Canvas.SetTop(title, 34);
            _canvas.Children.Add(title);
        }

        foreach (var item in _page.Elements)
        {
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
                var ring = new ShieldRing(BrushFrom("accent"), BrushFrom("line")) { Width = item.Width, Height = item.Height };
                Canvas.SetLeft(ring, item.X);
                Canvas.SetTop(ring, item.Y);
                ring.SetLevel(_snapshot?.ShieldPercent);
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

            if (item.Type == "metric")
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
                continue;
            }

            var text = MakeText(Resolve(item.Binding, item.Value), item.FontSize, item.Color, item.Bold);
            if (item.Width > 0) text.Width = item.Width;
            if (item.Height > 0) text.TextWrapping = TextWrapping.Wrap;
            Canvas.SetLeft(text, item.X);
            Canvas.SetTop(text, item.Y);
            _canvas.Children.Add(text);
            Bind(text, item.Binding);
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
            _ => _snapshot?.GetValue(binding) ?? "—"
        };

    private void UpdateBindings()
    {
        foreach (var ring in _shieldRings) ring.SetLevel(_snapshot?.ShieldPercent);
        foreach (var view in _shipViews) view.SetShip(_snapshot?.ShipClass);
        foreach (var (text, binding) in _boundText)
            text.Text = Resolve(binding, "—");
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
