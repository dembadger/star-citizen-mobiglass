using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace StarCitizenMobiGlass.App;

public sealed class MetricCard : System.Windows.Controls.UserControl
{
    private readonly TextBlock _value;

    public MetricCard()
    {
        var panel = new StackPanel { Margin = new Thickness(8, 5, 8, 12) };
        panel.Children.Add(new TextBlock
        {
            Text = Label,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(145, 170, 180)),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        });
        _value = new TextBlock
        {
            Text = "—",
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(85, 245, 176)),
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 5, 0, 0)
        };
        panel.Children.Add(_value);
        Content = panel;
    }

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(MetricCard),
            new PropertyMetadata(string.Empty, OnLabelChanged));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Value
    {
        get => _value.Text;
        set => _value.Text = value;
    }

    private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MetricCard card && card.Content is StackPanel panel &&
            panel.Children.Count > 0 && panel.Children[0] is TextBlock label)
        {
            label.Text = e.NewValue?.ToString() ?? string.Empty;
        }
    }
}
