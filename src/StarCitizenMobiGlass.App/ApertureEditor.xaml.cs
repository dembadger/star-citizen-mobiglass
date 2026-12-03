using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace StarCitizenMobiGlass.App;

public partial class ApertureEditor : Window
{
    private readonly MfdPanelWindow _preview;
    private readonly SlotEditor _slot;
    private readonly Slider _left, _right, _top, _bottom, _x, _y;
    public ApertureFit Fit => new((int)_left.Value, (int)_right.Value, (int)_top.Value,
        (int)_bottom.Value, (int)_x.Value, (int)_y.Value);

    public ApertureEditor(SlotEditor slot, DisplayInfo display, PanelControls controls)
    {
        InitializeComponent();
        PanelName.Text = $"{slot.Label} · Bezel calibration";
        _slot = slot;
        _preview = new MfdPanelWindow(slot.Template, display, slot.Rotation, true);
        _preview.UseCalibrationOutline();
        _left = AddSlider("Left inset", slot.Fit.Left);
        _right = AddSlider("Right inset", slot.Fit.Right);
        _top = AddSlider("Top inset", slot.Fit.Top);
        _bottom = AddSlider("Bottom inset", slot.Fit.Bottom);
        _x = AddSlider("X offset", slot.Fit.X, -ApertureFit.Limit);
        _y = AddSlider("Y offset", slot.Fit.Y, -ApertureFit.Limit);
        Loaded += (_, _) =>
        {
            _preview.Show();
            _preview.SetFit(Fit);
            Activate();
            controls.JoystickPressed += UseBinding;
        };
        Closed += (_, _) =>
        {
            controls.JoystickPressed -= UseBinding;
            _preview.Close();
        };
        PreviewKeyDown += OnKey;
    }

    private Slider AddSlider(string label, int value, int minimum = 0)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        Rows.Children.Add(row);
        row.Children.Add(new TextBlock { Width = 85, Text = label });
        var reading = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right };
        DockPanel.SetDock(reading, Dock.Right);
        row.Children.Add(reading);
        var slider = new Slider { Minimum = minimum, Maximum = ApertureFit.Limit, Value = value,
            SmallChange = 1, LargeChange = 8, TickFrequency = 1, IsSnapToTickEnabled = true };
        row.Children.Add(slider);
        reading.Text = slider.Value.ToString("0");
        slider.ValueChanged += (_, _) =>
        {
            reading.Text = slider.Value.ToString("0");
            if (IsLoaded) _preview.SetFit(Fit);
        };
        return slider;
    }

    private bool ApplyBinding(PageBinding input)
    {
        foreach (var (action, binding) in _slot.Bindings)
        {
            if (!ApertureFit.IsNudge(action) || !binding.Matches(input)) continue;
            var fit = Fit.Nudge(action);
            _x.Value = fit.X;
            _y.Value = fit.Y;
            return true;
        }
        return false;
    }

    private void UseBinding(PageBinding input) => ApplyBinding(input);

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var input = new PageBinding(KeyInterop.VirtualKeyFromKey(key), (int)Keyboard.Modifiers);
        if (e.IsRepeat)
        {
            if (_slot.Bindings.Any(pair => ApertureFit.IsNudge(pair.Key) && pair.Value.Matches(input))) e.Handled = true;
        }
        else e.Handled = ApplyBinding(input);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var slider in new[] { _left, _right, _top, _bottom, _x, _y }) slider.Value = 0;
    }

    private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
