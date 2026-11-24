using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Windows.Input;
using System.Windows.Threading;
using SharpDX;
using SharpDX.DirectInput;
using Modifiers = System.Windows.Input.ModifierKeys;

namespace StarCitizenMobiGlass.App;

public sealed record PageBinding(int VirtualKey, int ModifierMask, Guid? Device = null, int Button = 0, string? DeviceName = null)
{
    [JsonIgnore]
    public string Caption => Device.HasValue ? $"{DeviceName} · {Button + 1}" :
        (ModifierMask == 0 ? "" : ((Modifiers)ModifierMask).ToString().Replace(", ", "+") + "+") +
        KeyInterop.KeyFromVirtualKey(VirtualKey);

    public bool Matches(PageBinding? other) => other is not null &&
        (Device.HasValue ? Device == other.Device && Button == other.Button :
        !other.Device.HasValue && VirtualKey == other.VirtualKey && ModifierMask == other.ModifierMask);
}

public sealed class PanelControls : IDisposable
{
    private readonly IntPtr _window;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly DirectInput _input = new();
    private readonly Dictionary<Guid, Controller> _controllers = new();
    private long _nextDiscovery;
    private bool _paused;
    private sealed record BoundAction(int Slot, TabAction Action, PageBinding Input)
    {
        public bool KeyDown { get; set; }
    }
    private readonly List<BoundAction> _bindings = [];

    private sealed class Controller(Joystick joystick, string name)
    {
        public Joystick Joystick { get; } = joystick;
        public string Name { get; } = name;
        public bool[]? Previous { get; set; }
    }

    public event Action<int, TabAction>? PageRequested;
    public event Action<PageBinding>? JoystickPressed;

    public PanelControls(IntPtr window)
    {
        _window = window;
        _timer.Tick += Poll;
        _timer.Start();
    }

    public void SetBindings(MfdSlot[] slots)
    {
        _bindings.Clear();
        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i].Enabled) continue;
            foreach (var action in Enum.GetValues<TabAction>())
                if (slots[i].BindingFor(action) is { } input)
                    _bindings.Add(new BoundAction(i, action, input) { KeyDown = input.Device is null && Down(input.VirtualKey) });
        }
    }

    public IDisposable PauseActions()
    {
        _paused = true;
        _nextDiscovery = 0;
        return new ResumeActions(this);
    }

    private sealed class ResumeActions(PanelControls owner) : IDisposable
    {
        public void Dispose() => owner._paused = false;
    }

    private void Poll(object? sender, EventArgs args)
    {
        foreach (var binding in _bindings)
        {
            if (binding.Input is not { Device: null } key) continue;
            bool down = Down(key.VirtualKey);
            if (!_paused && down && !binding.KeyDown && key.ModifierMask == CurrentModifiers())
                PageRequested?.Invoke(binding.Slot, binding.Action);
            binding.KeyDown = down;
        }

        if (!_paused && !_bindings.Any(binding => binding.Input.Device != null)) return;
        if (Environment.TickCount64 >= _nextDiscovery)
        {
            _nextDiscovery = Environment.TickCount64 + 2000;
            Discover();
        }
        foreach (var (id, controller) in _controllers.ToArray())
        {
            try
            {
                controller.Joystick.Poll();
                var buttons = controller.Joystick.GetCurrentState().Buttons;
                var previous = controller.Previous;
                controller.Previous = buttons;
                if (previous is null) continue;
                for (int button = 0; button < Math.Min(buttons.Length, previous.Length); button++)
                {
                    if (!buttons[button] || previous[button]) continue;
                    if (_paused)
                        JoystickPressed?.Invoke(new PageBinding(0, 0, id, button, controller.Name));
                    else
                        foreach (var binding in _bindings)
                            if (binding.Input.Device == id && binding.Input.Button == button)
                                PageRequested?.Invoke(binding.Slot, binding.Action);
                }
            }
            catch (SharpDXException)
            {
                controller.Joystick.Dispose();
                _controllers.Remove(id);
            }
        }
    }

    private void Discover()
    {
        IList<DeviceInstance> devices;
        try { devices = _input.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly); }
        catch (SharpDXException) { return; }
        foreach (var device in devices)
        {
            if (_controllers.ContainsKey(device.InstanceGuid)) continue;
            Joystick? joystick = null;
            try
            {
                joystick = new Joystick(_input, device.InstanceGuid);
                joystick.SetCooperativeLevel(_window, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
                joystick.Acquire();
                _controllers.Add(device.InstanceGuid, new Controller(joystick, device.InstanceName));
            }
            catch (SharpDXException) { joystick?.Dispose(); }
        }
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static int CurrentModifiers()
    {
        var modifiers = Modifiers.None;
        if (Down(16)) modifiers |= Modifiers.Shift;
        if (Down(17)) modifiers |= Modifiers.Control;
        if (Down(18)) modifiers |= Modifiers.Alt;
        if (Down(91) || Down(92)) modifiers |= Modifiers.Windows;
        return (int)modifiers;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    public void Dispose()
    {
        _timer.Stop();
        foreach (var controller in _controllers.Values) controller.Joystick.Dispose();
        _input.Dispose();
    }
}
