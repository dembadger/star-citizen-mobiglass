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
        LeftDisplayCombo.SelectedValue = settings.LeftDisplay;
        RightDisplayCombo.SelectedValue = settings.RightDisplay;

        var rotations = new[] { 0, 90, 180, 270 };
        LeftRotationCombo.ItemsSource = rotations;
        RightRotationCombo.ItemsSource = rotations;
        LeftRotationCombo.SelectedItem = settings.LeftRotation;
        RightRotationCombo.SelectedItem = settings.RightRotation;
    }

    private void SaveAndOpen_Click(object sender, RoutedEventArgs e)
    {
        if (LeftDisplayCombo.SelectedValue is not string left || RightDisplayCombo.SelectedValue is not string right)
        {
            ErrorText.Text = "Choose a display for both MFDs.";
            return;
        }
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase))
        {
            ErrorText.Text = "Choose two different displays.";
            return;
        }

        SavedSettings = new AppSettings
        {
            LeftDisplay = left,
            RightDisplay = right,
            LeftRotation = LeftRotationCombo.SelectedItem is int leftRotation ? leftRotation : 0,
            RightRotation = RightRotationCombo.SelectedItem is int rightRotation ? rightRotation : 0
        };
        AppSettingsStore.Save(SavedSettings);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
