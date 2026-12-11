using System.Windows;
using System.Windows.Input;
using Button = System.Windows.Controls.Button;
using Grid = System.Windows.Controls.Grid;
using TextBlock = System.Windows.Controls.TextBlock;

namespace StarCitizenMobiGlass.App;

public partial class MfdBindingsWindow : Window
{
    private readonly SlotEditor _slot;
    private readonly IReadOnlyList<SlotEditor> _slots;
    private readonly Dictionary<TabAction, (TextBlock Assignment, Button Clear)> _rows = new();
    private TabAction? _capture;

    public MfdBindingsWindow(SlotEditor slot, IReadOnlyList<SlotEditor> slots, PanelControls controls)
    {
        InitializeComponent();
        _slot = slot;
        _slots = slots;
        Title = $"{slot.Label} bindings";
        foreach (var action in Enum.GetValues<TabAction>()) AddRow(action);
        controls.JoystickPressed += CaptureJoystick;
        Closed += (_, _) => controls.JoystickPressed -= CaptureJoystick;
        PreviewKeyDown += CaptureKey;
    }

    private static string ActionLabel(TabAction action) => action switch
    {
        TabAction.Next => "Next tab",
        TabAction.Previous => "Previous tab",
        TabAction.OffsetLeft => "Move panel left",
        TabAction.OffsetRight => "Move panel right",
        TabAction.OffsetUp => "Move panel up",
        TabAction.OffsetDown => "Move panel down",
        TabAction.FleetNext => "Select next fleet",
        TabAction.FleetJoin => "Request to join fleet",
        _ => $"Tab {(int)action - (int)TabAction.Tab1 + 1}",
    };

    private void AddRow(TabAction action)
    {
        var label = ActionLabel(action);
        var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(140) });
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
        var name = new TextBlock { Text = label, VerticalAlignment = System.Windows.VerticalAlignment.Center };
        var assignment = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        var bind = new Button { Content = "Bind…", MinWidth = 60, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 4, 8, 4) };
        var clear = new Button { Content = "Clear", MinWidth = 60, Padding = new Thickness(8, 4, 8, 4) };
        System.Windows.Automation.AutomationProperties.SetName(bind, $"Bind {label}");
        System.Windows.Automation.AutomationProperties.SetName(clear, $"Clear {label}");
        bind.Click += (_, _) =>
        {
            _capture = action;
            Status.Text = $"{label}: press a joystick button or keyboard shortcut. Escape cancels.";
        };
        clear.Click += (_, _) => SetBinding(action, null);
        Grid.SetColumn(assignment, 1);
        Grid.SetColumn(bind, 2);
        Grid.SetColumn(clear, 3);
        row.Children.Add(name);
        row.Children.Add(assignment);
        row.Children.Add(bind);
        row.Children.Add(clear);
        Rows.Children.Add(row);
        _rows.Add(action, (assignment, clear));
        RefreshRow(action);
    }

    private void RefreshRow(TabAction action)
    {
        var (assignment, clear) = _rows[action];
        var binding = _slot.Bindings.GetValueOrDefault(action);
        assignment.Text = binding?.Caption ?? "Unassigned";
        clear.IsEnabled = binding is not null;
    }

    private void CaptureJoystick(PageBinding binding)
    {
        if (IsActive) FinishCapture(binding);
    }

    private void CaptureKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_capture is null) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk is 0 or 16 or 17 or 18 or 91 or 92 or >= 160 and <= 165) return;
        if (key == Key.Escape)
        {
            _capture = null;
            Status.Text = "";
            return;
        }
        FinishCapture(new PageBinding(vk, (int)Keyboard.Modifiers));
    }

    private void FinishCapture(PageBinding binding)
    {
        if (_capture is not TabAction action) return;
        if (_slots.Any(slot => (slot.Enabled || slot == _slot) &&
            slot.Bindings.Any(pair => (slot != _slot || pair.Key != action) && binding.Matches(pair.Value))))
        {
            Status.Text = "That input is assigned to another action. Try another input or press Escape.";
            return;
        }
        SetBinding(action, binding);
    }

    private void SetBinding(TabAction action, PageBinding? binding)
    {
        _slot.SetBinding(action, binding);
        _capture = null;
        Status.Text = "";
        RefreshRow(action);
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();
}
