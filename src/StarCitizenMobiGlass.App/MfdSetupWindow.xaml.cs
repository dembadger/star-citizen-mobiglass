using System.Windows;

namespace StarCitizenMobiGlass.App;

public partial class MfdSetupWindow : Window
{
    public AppSettings? SavedSettings { get; private set; }

    private readonly PanelControls _controls;
    private string? _captureSide;
    private PageBinding? _leftBinding;
    private PageBinding? _rightBinding;

    public MfdSetupWindow(AppSettings settings, PanelControls controls)
    {
        InitializeComponent();
        _controls = controls;
        _leftBinding = settings.LeftNextPage;
        _rightBinding = settings.RightNextPage;
        RefreshBindings();
        _controls.JoystickPressed += CaptureJoystick;
        Closed += (_, _) => _controls.JoystickPressed -= CaptureJoystick;
        PreviewKeyDown += CaptureKey;

        var displays = DisplayDiscovery.GetDisplays();
        LeftDisplayCombo.ItemsSource = displays;
        RightDisplayCombo.ItemsSource = displays;
        LeftDisplayCombo.DisplayMemberPath = nameof(DisplayInfo.DisplayLabel);
        RightDisplayCombo.DisplayMemberPath = nameof(DisplayInfo.DisplayLabel);
        LeftDisplayCombo.SelectedValuePath = nameof(DisplayInfo.DeviceName);
        RightDisplayCombo.SelectedValuePath = nameof(DisplayInfo.DeviceName);
        LeftDisplayCombo.SelectionChanged += (_, _) =>
        {
            if (LeftDisplayCombo.SelectedItem is DisplayInfo display)
                LeftFullscreen.IsChecked = display.DeviceName == settings.LeftDisplay
                    ? settings.LeftFullscreen ?? PanelPlacement.DefaultFullscreen(display, settings.LeftPlacement)
                    : PanelPlacement.DefaultFullscreen(display, null);
        };
        LeftDisplayCombo.SelectedValue = settings.LeftDisplay;
        RightDisplayCombo.SelectionChanged += (_, _) =>
        {
            if (RightDisplayCombo.SelectedItem is DisplayInfo display)
                RightFullscreen.IsChecked = display.DeviceName == settings.RightDisplay
                    ? settings.RightFullscreen ?? PanelPlacement.DefaultFullscreen(display, settings.RightPlacement)
                    : PanelPlacement.DefaultFullscreen(display, null);
        };
        RightDisplayCombo.SelectedValue = settings.RightDisplay;

        var rotations = new[] { 0, 90, 180, 270 };
        LeftRotationCombo.ItemsSource = rotations;
        RightRotationCombo.ItemsSource = rotations;
        LeftRotationCombo.SelectedItem = settings.LeftRotation;
        if (settings.LeftPlacement is { } leftPlacement)
        {
            LeftX.Text = leftPlacement.X.ToString();
            LeftY.Text = leftPlacement.Y.ToString();
            LeftSize.Text = leftPlacement.Size.ToString();
        }
        RightRotationCombo.SelectedItem = settings.RightRotation;
        if (settings.RightPlacement is { } rightPlacement)
        {
            RightX.Text = rightPlacement.X.ToString();
            RightY.Text = rightPlacement.Y.ToString();
            RightSize.Text = rightPlacement.Size.ToString();
        }
    }

    private void RefreshBindings()
    {
        LeftBind.Content = _captureSide == "Left" ? "Press a key or button…" : _leftBinding?.Caption ?? "Assign…";
        RightBind.Content = _captureSide == "Right" ? "Press a key or button…" : _rightBinding?.Caption ?? "Assign…";
    }

    private void Bind_Click(object sender, RoutedEventArgs e)
    {
        _captureSide = (string)((FrameworkElement)sender).Tag;
        ErrorText.Text = "Press a joystick button or keyboard shortcut. Escape cancels.";
        RefreshBindings();
    }

    private void ClearBinding_Click(object sender, RoutedEventArgs e)
    {
        _captureSide = (string)((FrameworkElement)sender).Tag;
        FinishCapture(null);
    }

    private void CaptureJoystick(PageBinding binding)
    {
        if (_captureSide is not null && IsActive) FinishCapture(binding);
    }

    private void CaptureKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_captureSide is null) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        int vk = System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
        if (vk is 0 or 16 or 17 or 18 or 91 or 92 or >= 160 and <= 165) return;
        if (vk == 27)
        {
            _captureSide = null;
            ErrorText.Text = "";
            RefreshBindings();
            return;
        }
        FinishCapture(new PageBinding(vk, (int)System.Windows.Input.Keyboard.Modifiers));
    }

    private void FinishCapture(PageBinding? binding)
    {
        var other = _captureSide == "Left" ? _rightBinding : _leftBinding;
        if (binding is not null && binding.Matches(other))
        {
            ErrorText.Text = "That input is assigned to the other MFD. Choose another input or press Escape.";
            return;
        }
        if (_captureSide == "Left") _leftBinding = binding;
        else _rightBinding = binding;
        _captureSide = null;
        ErrorText.Text = "";
        RefreshBindings();
    }

    private void SaveAndOpen_Click(object sender, RoutedEventArgs e)
    {
        if (LeftDisplayCombo.SelectedItem is not DisplayInfo left || RightDisplayCombo.SelectedItem is not DisplayInfo right)
        {
            ErrorText.Text = "Choose a display for both MFDs.";
            return;
        }
        PanelPlacement? leftPlacement;
        PanelPlacement? rightPlacement;
        try
        {
            leftPlacement = LeftFullscreen.IsChecked == true ? null : ReadPlacement(LeftX.Text, LeftY.Text, LeftSize.Text);
            rightPlacement = RightFullscreen.IsChecked == true ? null : ReadPlacement(RightX.Text, RightY.Text, RightSize.Text);
            var leftBounds = PanelPlacement.Resolve(left, leftPlacement, LeftFullscreen.IsChecked == true, false);
            var rightBounds = PanelPlacement.Resolve(right, rightPlacement, RightFullscreen.IsChecked == true, true);
            if (LeftFullscreen.IsChecked == true || RightFullscreen.IsChecked == true)
                PanelPlacement.CheckPair(leftBounds, rightBounds);
        }
        catch (ArgumentException ex)
        {
            ErrorText.Text = ex.Message;
            return;
        }

        SavedSettings = new AppSettings
        {
            LeftNextPage = _leftBinding,
            RightNextPage = _rightBinding,
            LeftDisplay = left.DeviceName,
            LeftFullscreen = LeftFullscreen.IsChecked == true,
            RightDisplay = right.DeviceName,
            RightFullscreen = RightFullscreen.IsChecked == true,
            LeftPlacement = leftPlacement,
            RightPlacement = rightPlacement,
            LeftRotation = LeftRotationCombo.SelectedItem is int leftRotation ? leftRotation : 0,
            RightRotation = RightRotationCombo.SelectedItem is int rightRotation ? rightRotation : 0
        };
        AppSettingsStore.Save(SavedSettings);
        DialogResult = true;
    }

    private static PanelPlacement? ReadPlacement(string x, string y, string size)
    {
        if (string.IsNullOrWhiteSpace(x) && string.IsNullOrWhiteSpace(y) && string.IsNullOrWhiteSpace(size))
            return null;
        if (!int.TryParse(string.IsNullOrWhiteSpace(x) ? "0" : x, out var offsetX) ||
            !int.TryParse(string.IsNullOrWhiteSpace(y) ? "0" : y, out var offsetY) ||
            !int.TryParse(size, out var side))
            throw new ArgumentException("Enter whole pixels for the position and square size.");
        return new PanelPlacement(offsetX, offsetY, side);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
