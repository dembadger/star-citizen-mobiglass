using System.Windows;

namespace StarCitizenMobiGlass.App;

public partial class MfdSetupWindow : Window
{
    public AppSettings? SavedSettings { get; private set; }

    public MfdSetupWindow(AppSettings settings)
    {
        InitializeComponent();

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
