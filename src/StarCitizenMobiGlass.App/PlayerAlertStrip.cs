using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json.Serialization;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;

namespace StarCitizenMobiGlass.App;

public sealed record AlertThresholds(int Hunger = 20, int Thirst = 20, int Oxygen = 20)
{
    [JsonIgnore]
    public bool Valid => Hunger is >= 1 and <= 99 && Thirst is >= 1 and <= 99 && Oxygen is >= 1 and <= 99;
}

public sealed class PlayerAlertStrip : StackPanel
{
    private readonly AlertThresholds _thresholds;
    private readonly TextBlock _oxygen;
    private readonly TextBlock _air;
    private readonly TextBlock _eat;
    private readonly TextBlock _drink;

    public PlayerAlertStrip(AlertThresholds thresholds)
    {
        _thresholds = thresholds;
        Orientation = System.Windows.Controls.Orientation.Horizontal;
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        VerticalAlignment = System.Windows.VerticalAlignment.Center;
        _oxygen = Add("LOW OXYGEN", Brushes.White, 22);
        _oxygen.Background = Brushes.DarkRed;
        _air = Add("ATMO NOT BREATHABLE", Brushes.Orange, 17);
        _eat = Add("EAT", Brushes.Gold, 18);
        _drink = Add("DRINK", Brushes.Gold, 18);
    }

    private TextBlock Add(string label, Brush foreground, double size)
    {
        var text = new TextBlock { Text = label, FontSize = size, Foreground = foreground, FontWeight = FontWeights.Bold,
            Visibility = Visibility.Collapsed, Margin = new Thickness(3, 0, 3, 0), Padding = new Thickness(8, 3, 8, 3) };
        Children.Add(text);
        return text;
    }

    private Brush _evaAtmosphere = Brushes.LightBlue;
    private Brush _unsafeAtmosphere = Brushes.Orange;

    public void SetPalette(Func<string, Brush> brush)
    {
        _oxygen.Foreground = brush("onCritical");
        _oxygen.Background = brush("criticalBackground");
        _eat.Foreground = _drink.Foreground = brush("warning");
        _evaAtmosphere = brush("info");
        _unsafeAtmosphere = brush("danger");
    }

    public void Update(TelemetrySnapshot? frame)
    {
        UpdateLow(_oxygen, frame?.OxygenPercent, _thresholds.Oxygen);
        UpdateLow(_eat, frame?.HungerPercent, _thresholds.Hunger);
        UpdateLow(_drink, frame?.ThirstPercent, _thresholds.Thirst);
        _air.Visibility = frame?.Breathable == false ? Visibility.Visible : Visibility.Collapsed;
        _air.Foreground = frame?.ViewState == "eva" ? _evaAtmosphere : _unsafeAtmosphere;
    }

    private static void UpdateLow(TextBlock indicator, float? value, int threshold)
    {
        bool active = value.HasValue && (value <= threshold ||
            (indicator.Visibility == Visibility.Visible && value < Math.Min(100, threshold + 3)));
        indicator.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }
}
