using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Pen = System.Windows.Media.Pen;

namespace StarCitizenMobiGlass.App;

internal sealed class ShieldRing(System.Windows.Media.Brush accent, System.Windows.Media.Brush track, int animateMs) : FrameworkElement
{
    private static readonly DependencyProperty DisplayedLevelProperty = DependencyProperty.Register(
        "DisplayedLevel", typeof(double), typeof(ShieldRing), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty GuideOpacityProperty = DependencyProperty.Register(
        "GuideOpacity", typeof(double), typeof(ShieldRing), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private readonly Pen _track = new(track, 6);
    private readonly Pen _charge = new(accent, 6);
    private readonly Pen _guide = new(accent, 2);
    private float? _level;

    public void SetLevel(float? level, bool quadrantLayout, bool allowAnimation)
    {
        bool animate = allowAnimation && animateMs > 0 && SystemParameters.ClientAreaAnimation;
        double guides = animateMs > 0 && quadrantLayout && level.HasValue ? 0.55 : 0;
        if ((double)GetAnimationBaseValue(GuideOpacityProperty) != guides)
            SetReading(GuideOpacityProperty, guides, animate);
        if (_level == level) return;

        bool wasAvailable = _level.HasValue;
        _level = level;
        SetReading(DisplayedLevelProperty, level ?? 0, animate && wasAvailable && level.HasValue);
        InvalidateVisual();
    }

    private void SetReading(DependencyProperty property, double target, bool animate)
    {
        double current = (double)GetValue(property);
        SetValue(property, target);
        BeginAnimation(property, animate ? new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(animateMs))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        } : null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_level.HasValue) return;
        double radius = Math.Min(ActualWidth, ActualHeight) / 2 - 4;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, _track, center, radius, radius);
        double value = (double)GetValue(DisplayedLevelProperty);
        if (value >= 100) dc.DrawEllipse(null, _charge, center, radius, radius);
        else if (value > 0) GaugeArc.Draw(dc, _charge, center, radius, 0, value * 3.6);

        double guides = (double)GetValue(GuideOpacityProperty);
        if (guides <= 0 || radius <= 12) return;
        // These arcs mark the shield layout. The outer ring carries the aggregate reading.
        dc.PushOpacity(guides);
        for (int i = 0; i < 4; i++)
            GaugeArc.Draw(dc, _guide, center, radius - 11, i * 90 - 40, 80);
        dc.Pop();
    }

}

internal static class GaugeArc
{
    public static void Draw(DrawingContext dc, Pen pen, Point center, double radius, double start, double sweep)
    {
        Point At(double degrees)
        {
            double angle = degrees * Math.PI / 180;
            return new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        }

        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(At(start), false, false);
            path.ArcTo(At(start + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, pen, arc);
    }
}
