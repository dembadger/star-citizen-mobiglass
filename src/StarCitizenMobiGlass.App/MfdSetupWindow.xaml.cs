using System.ComponentModel;
using System.Windows;

namespace StarCitizenMobiGlass.App;

public partial class MfdSetupWindow : Window
{
    public AppSettings? SavedSettings { get; private set; }
    private readonly SlotEditor[] _slots;
    private readonly SlotEditor _fleetPanel;
    private readonly PanelControls _controls;

    public MfdSetupWindow(AppSettings settings, PanelControls controls)
    {
        InitializeComponent();
        _controls = controls;
        MinimiseOnClose.IsChecked = settings.MinimiseOnClose;
        MinimiseToTray.IsChecked = settings.MinimiseToTray;
        HungerLimit.Text = settings.Alerts.Hunger.ToString();
        ThirstLimit.Text = settings.Alerts.Thirst.ToString();
        OxygenLimit.Text = settings.Alerts.Oxygen.ToString();
        var displays = DisplayDiscovery.GetDisplays();
        var catalog = LayoutCatalog.Discover();
        PackWarnings.Text = string.Join(Environment.NewLine, catalog.Warnings);
        _slots = settings.Slots.Select((slot, i) => new SlotEditor(i, slot, displays, catalog)).ToArray();
        SlotsList.ItemsSource = _slots;
        _fleetPanel = new SlotEditor(0, new MfdSlot { PackId = settings.FleetPanelPackId, TemplateId = settings.FleetPanelTemplateId }, displays, catalog);
        FleetPanelSettings.DataContext = _fleetPanel;
        FleetBreakInEnabled.IsChecked = settings.FleetBreakInSlot.HasValue;
        FleetPanelOnly.IsChecked = settings.FleetPanelOnly;
        FleetBreakInDisplay.ItemsSource = _slots;
        FleetBreakInDisplay.SelectedIndex = settings.FleetBreakInSlot ?? 0;
    }

    private void RefreshPacks_Click(object sender, RoutedEventArgs e)
    {
        var catalog = LayoutCatalog.Discover();
        foreach (var slot in _slots) slot.RefreshPacks(catalog);
        _fleetPanel.RefreshPacks(catalog);
        PackWarnings.Text = string.Join(Environment.NewLine, catalog.Warnings);
    }

    private void OpenPacks_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(LayoutCatalog.UserDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LayoutCatalog.UserDirectory) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or Win32Exception)
        {
            ErrorText.Text = ex.Message;
        }
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        var slot = (SlotEditor)((FrameworkElement)sender).DataContext;
        var display = DisplayDiscovery.GetDisplays().FirstOrDefault(d => d.DeviceName == slot.Display);
        if (display == null) { ErrorText.Text = $"{slot.Label}: select a connected display first."; return; }
        var editor = new ApertureEditor(slot, display, _controls) { Owner = this };
        if (editor.ShowDialog() == true) slot.Fit = editor.Fit;
    }

    private void Bindings_Click(object sender, RoutedEventArgs e)
    {
        var slot = (SlotEditor)((FrameworkElement)sender).DataContext;
        var bindings = new MfdBindingsWindow(slot, _slots, _controls) { Owner = this };
        bindings.ShowDialog();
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
                FleetPanelPackId = _fleetPanel.Pack.Id,
                FleetPanelTemplateId = _fleetPanel.Template.Id,
                FleetPanelOnly = FleetBreakInEnabled.IsChecked == true && FleetPanelOnly.IsChecked == true,
                FleetBreakInSlot = FleetBreakInEnabled.IsChecked == true ? FleetBreakInDisplay.SelectedIndex : null,
                Slots = _slots.Select(slot => slot.Save()).ToArray()
            };
            if (settings.FleetBreakInSlot is int index)
            {
                if (index < 0 || !settings.Slots[index].Enabled)
                    throw new ArgumentException("Choose an enabled MFD for the fleet panel.");
                if (settings.FleetPanelOnly && settings.Slots[index].RemoteAddress is not null)
                    throw new ArgumentException("The hide-until-live option requires a local MFD. Remote MFDs can switch pages on the same address.");
            }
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
    public Dictionary<TabAction, PageBinding> Bindings { get; } = new();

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

    private readonly int _index;
    private bool _remote;
    private string? _address;
    public string[] Addresses { get; } = RemoteScreenServer.Addresses();
    public bool Remote
    {
        get => _remote;
        set { _remote = value; Notify(nameof(Remote)); }
    }
    public string? Address
    {
        get => _address;
        set { _address = value; Notify(nameof(RemoteUrl)); }
    }
    public bool RemoteFillPageWidth { get; set; }
    public string RemoteUrl => Address == null ? "Select a network address" : RemoteScreenServer.Url(Address, _index);

    private bool _fullscreen;
    public bool Fullscreen
    {
        get => _fullscreen;
        set { _fullscreen = value; Notify(nameof(Fullscreen)); Notify(nameof(Floating)); }
    }
    public bool Floating => !Fullscreen;
    public ApertureFit Fit { get; set; }
    public bool AlwaysOnTop { get; set; }

    public IReadOnlyList<LayoutPack> Packs { get; private set; }
    private LayoutPack _pack;
    public LayoutPack Pack
    {
        get => _pack;
        set
        {
            if (value == null || ReferenceEquals(_pack, value)) return;
            _pack = value;
            Template = value.Templates[0];
            Notify(nameof(Pack));
            Notify(nameof(Templates));
            Notify(nameof(Template));
        }
    }
    public IReadOnlyList<PanelTemplate> Templates => Pack.Templates;
    private PanelTemplate _template;
    public PanelTemplate Template
    {
        get => _template;
        set { if (value != null) _template = value; }
    }

    public void RefreshPacks(LayoutCatalog catalog)
    {
        var pack = catalog.Resolve(Pack.Id);
        var template = pack.Resolve(Template.Id);
        Packs = catalog.Packs;
        Notify(nameof(Packs));
        Pack = pack;
        Template = template;
        Notify(nameof(Template));
    }

    public SlotEditor(int index, MfdSlot slot, IReadOnlyList<DisplayInfo> displays, LayoutCatalog catalog)
    {
        Packs = catalog.Packs;
        _pack = catalog.Resolve(slot.PackId);
        _template = _pack.Resolve(slot.TemplateId);
        Label = $"MFD {index + 1}";
        Displays = displays;
        _original = slot;
        _index = index;
        Remote = slot.RemoteAddress != null;
        RemoteFillPageWidth = slot.RemoteFillPageWidth;
        Address = slot.RemoteAddress ?? Addresses.FirstOrDefault();
        _display = slot.Display;
        _enabled = slot.Enabled;
        var display = displays.FirstOrDefault(d => d.DeviceName == slot.Display);
        _fullscreen = slot.Fullscreen ?? (display != null && PanelPlacement.DefaultFullscreen(display, slot.Placement));
        Rotation = slot.Rotation;
        Fit = slot.Fit ?? new();
        AlwaysOnTop = slot.AlwaysOnTop;
        foreach (var action in Enum.GetValues<TabAction>())
            if (slot.BindingFor(action) is { } binding) Bindings[action] = binding;
        X = slot.Placement?.X.ToString() ?? "";
        Y = slot.Placement?.Y.ToString() ?? "";
        Size = slot.Placement?.Size.ToString() ?? "";
    }

    public void SetBinding(TabAction action, PageBinding? binding)
    {
        if (binding is null) Bindings.Remove(action);
        else Bindings[action] = binding;
    }

    public MfdSlot Save()
    {
        if (Enabled && Remote && (Address == null || !Addresses.Contains(Address)))
            throw new ArgumentException($"{Label}: select an available network address for the remote browser.");
        PanelPlacement? placement = Remote ? _original.Placement : null;
        if (!Remote && !Fullscreen && !(string.IsNullOrWhiteSpace(X) && string.IsNullOrWhiteSpace(Y) && string.IsNullOrWhiteSpace(Size)))
        {
            if (int.TryParse(string.IsNullOrWhiteSpace(X) ? "0" : X, out var x) &&
                int.TryParse(string.IsNullOrWhiteSpace(Y) ? "0" : Y, out var y) && int.TryParse(Size, out var size))
                placement = new PanelPlacement(x, y, size);
            else if (Enabled)
                throw new ArgumentException($"{Label}: enter whole pixels for placement or leave all three fields blank.");
            else placement = _original.Placement;
        }
        return new MfdSlot(Enabled, Display ?? _original.Display, Fullscreen, Rotation, placement, Bindings: new(Bindings)) { RemoteAddress = Remote ? Address : null, RemoteFillPageWidth = RemoteFillPageWidth, Fit = Fit, PackId = Pack.Id, TemplateId = Template.Id, AlwaysOnTop = AlwaysOnTop, SelectedPages = _original.SelectedPages };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
