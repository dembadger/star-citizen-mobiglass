using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using Brush = System.Windows.Media.Brush;

namespace StarCitizenMobiGlass.App;

internal sealed class VitalGauge(Brush fill, Brush track, int animateMs, bool bar = false) : FrameworkElement
{
    private static readonly DependencyProperty DisplayedPercentProperty = DependencyProperty.Register(
        "DisplayedPercent", typeof(double), typeof(VitalGauge),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Pen _fillPen = new(fill, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private readonly Pen _trackPen = new(track, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private readonly Pen _missingPen = new(track, 4) { DashStyle = DashStyles.Dot, DashCap = PenLineCap.Round };
    private float? _reading;

    public void SetFill(Brush brush)
    {
        if (ReferenceEquals(_fillPen.Brush, brush)) return;
        _fillPen.Brush = brush;
        InvalidateVisual();
    }

    public void SetReading(float? reading, bool allowAnimation)
    {
        if (_reading == reading) return;
        double from = (double)GetValue(DisplayedPercentProperty);
        double to = reading ?? 0;
        bool animate = _reading.HasValue && reading.HasValue && animateMs > 0 &&
            allowAnimation && SystemParameters.ClientAreaAnimation;
        _reading = reading;
        SetValue(DisplayedPercentProperty, to);
        BeginAnimation(DisplayedPercentProperty, animate ? new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(animateMs))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        } : null);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        if (bar)
        {
            // A flat bar: the track spans the width and the fill grows from the left.
            double corner = ActualHeight / 2;
            dc.PushOpacity(_reading.HasValue ? 1 : 0.45);
            dc.DrawRoundedRectangle(_trackPen.Brush, null, new Rect(0, 0, ActualWidth, ActualHeight), corner, corner);
            dc.Pop();
            double filled = ActualWidth * Math.Clamp((double)GetValue(DisplayedPercentProperty), 0, 100) / 100;
            if (_reading.HasValue && filled > 0)
                dc.DrawRoundedRectangle(_fillPen.Brush, null, new Rect(0, 0, Math.Max(filled, ActualHeight), ActualHeight), corner, corner);
            return;
        }
        double radius = Math.Min(ActualWidth, ActualHeight) / 2 - 5;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        const double start = 220;
        const double span = 280;
        GaugeArc.Draw(dc, _reading.HasValue ? _trackPen : _missingPen, center, radius, start, span);
        if (!_reading.HasValue) return;
        double value = Math.Clamp((double)GetValue(DisplayedPercentProperty), 0, 100);
        if (value > 0) GaugeArc.Draw(dc, _fillPen, center, radius, start, span * value / 100);
    }
}
