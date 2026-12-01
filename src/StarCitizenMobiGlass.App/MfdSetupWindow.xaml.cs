using System.ComponentModel;
using System.Windows;

namespace StarCitizenMobiGlass.App;

public partial class MfdSetupWindow : Window
{
    public AppSettings? SavedSettings { get; private set; }
    private readonly SlotEditor[] _slots;
    private SlotEditor? _capture;
    private TabAction _action;

    public MfdSetupWindow(AppSettings settings, PanelControls controls)
    {
        InitializeComponent();
        MinimiseOnClose.IsChecked = settings.MinimiseOnClose;
        MinimiseToTray.IsChecked = settings.MinimiseToTray;
        HungerLimit.Text = settings.Alerts.Hunger.ToString();
        ThirstLimit.Text = settings.Alerts.Thirst.ToString();
        OxygenLimit.Text = settings.Alerts.Oxygen.ToString();
        var displays = DisplayDiscovery.GetDisplays();
        _slots = settings.Slots.Select((slot, i) => new SlotEditor(i, slot, displays)).ToArray();
        SlotsList.ItemsSource = _slots;
        controls.JoystickPressed += CaptureJoystick;
        Closed += (_, _) => controls.JoystickPressed -= CaptureJoystick;
        PreviewKeyDown += CaptureKey;
    }

    private void Bind_Click(object sender, RoutedEventArgs e)
    {
        _capture = (SlotEditor)((FrameworkElement)sender).DataContext;
        _action = _capture.SelectedAction;
        ErrorText.Text = $"{_capture.Label}, {_action}: press a joystick button or keyboard shortcut. Escape cancels.";
    }

    private void ClearBinding_Click(object sender, RoutedEventArgs e)
    {
        var slot = (SlotEditor)((FrameworkElement)sender).DataContext;
        slot.SetBinding(slot.SelectedAction, null);
        _capture = null;
        ErrorText.Text = "";
    }

    private void CaptureJoystick(PageBinding binding)
    {
        if (_capture?.Enabled == true && IsActive) FinishCapture(binding);
    }

    private void CaptureKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_capture?.Enabled != true) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        int vk = System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
        if (vk is 0 or 16 or 17 or 18 or 91 or 92 or >= 160 and <= 165) return;
        if (vk == 27)
        {
            _capture = null;
            ErrorText.Text = "";
            return;
        }
        FinishCapture(new PageBinding(vk, (int)System.Windows.Input.Keyboard.Modifiers));
    }

    private void FinishCapture(PageBinding binding)
    {
        if (_slots.Any(slot => slot.Enabled && slot.Bindings.Any(pair => (slot != _capture || pair.Key != _action) && binding.Matches(pair.Value))))
        {
            ErrorText.Text = "That input is assigned to another enabled action.";
            return;
        }
        _capture!.SetBinding(_action, binding);
        _capture = null;
        ErrorText.Text = "";
    }

    private void SaveAndOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(HungerLimit.Text, out var hunger) || !int.TryParse(ThirstLimit.Text, out var thirst) ||
                !int.TryParse(OxygenLimit.Text, out var oxygen) || !new AlertThresholds(hunger, thirst, oxygen).Valid)
                throw new ArgumentException("Alert thresholds must be whole percentages from 1 to 99.");
            var settings = new AppSettings
            {
                MinimiseOnClose = MinimiseOnClose.IsChecked == true,
                MinimiseToTray = MinimiseToTray.IsChecked == true,
                Alerts = new(hunger, thirst, oxygen),
                Slots = _slots.Select(slot => slot.Save()).ToArray()
            };
            settings.Resolve(DisplayDiscovery.GetDisplays());
            AppSettingsStore.Save(settings);
            SavedSettings = settings;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = ex.Message;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

public sealed class SlotEditor : INotifyPropertyChanged
{
    private readonly MfdSlot _original;
    public string Label { get; }
    public IReadOnlyList<DisplayInfo> Displays { get; }
    public int[] Rotations { get; } = [0, 90, 180, 270];
    public int Rotation { get; set; }
    public string X { get; set; }
    public string Y { get; set; }
    public string Size { get; set; }
    public TabAction[] Actions { get; } = Enum.GetValues<TabAction>();
    public Dictionary<TabAction, PageBinding> Bindings { get; } = new();
    private TabAction _selectedAction;
    public TabAction SelectedAction
    {
        get => _selectedAction;
        set { _selectedAction = value; Notify(nameof(Caption)); }
    }
    public string Caption => Bindings.GetValueOrDefault(SelectedAction)?.Caption ?? "Assign…";

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; Notify(nameof(Enabled)); }
    }

    private string? _display;
    public string? Display
    {
        get => _display;
        set
        {
            if (_display == value) return;
            _display = value;
            if (Displays.FirstOrDefault(d => d.DeviceName == value) is { } display)
                Fullscreen = PanelPlacement.DefaultFullscreen(display, null);
        }
    }

    private bool _fullscreen;
    public bool Fullscreen
    {
        get => _fullscreen;
        set { _fullscreen = value; Notify(nameof(Fullscreen)); Notify(nameof(Floating)); }
    }
    public bool Floating => !Fullscreen;
    public bool AlwaysOnTop { get; set; }

    public SlotEditor(int index, MfdSlot slot, IReadOnlyList<DisplayInfo> displays)
    {
        Label = $"MFD {index + 1}";
        Displays = displays;
        _original = slot;
        _display = slot.Display;
        _enabled = slot.Enabled;
        var display = displays.FirstOrDefault(d => d.DeviceName == slot.Display);
        _fullscreen = slot.Fullscreen ?? (display != null && PanelPlacement.DefaultFullscreen(display, slot.Placement));
        Rotation = slot.Rotation;
        AlwaysOnTop = slot.AlwaysOnTop;
        foreach (var action in Actions)
            if (slot.BindingFor(action) is { } binding) Bindings[action] = binding;
        X = slot.Placement?.X.ToString() ?? "";
        Y = slot.Placement?.Y.ToString() ?? "";
        Size = slot.Placement?.Size.ToString() ?? "";
    }

    public void SetBinding(TabAction action, PageBinding? binding)
    {
        if (binding is null) Bindings.Remove(action);
        else Bindings[action] = binding;
        Notify(nameof(Caption));
    }

    public MfdSlot Save()
    {
        PanelPlacement? placement = null;
        if (!Fullscreen && !(string.IsNullOrWhiteSpace(X) && string.IsNullOrWhiteSpace(Y) && string.IsNullOrWhiteSpace(Size)))
        {
            if (int.TryParse(string.IsNullOrWhiteSpace(X) ? "0" : X, out var x) &&
                int.TryParse(string.IsNullOrWhiteSpace(Y) ? "0" : Y, out var y) && int.TryParse(Size, out var size))
                placement = new PanelPlacement(x, y, size);
            else if (Enabled)
                throw new ArgumentException($"{Label}: enter whole pixels for placement or leave all three fields blank.");
            else placement = _original.Placement;
        }
        return new MfdSlot(Enabled, Display ?? _original.Display, Fullscreen, Rotation, placement, Bindings: new(Bindings)) { AlwaysOnTop = AlwaysOnTop, SelectedPages = _original.SelectedPages };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
