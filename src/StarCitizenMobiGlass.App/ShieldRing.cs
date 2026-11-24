using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Pen = System.Windows.Media.Pen;

namespace StarCitizenMobiGlass.App;

internal sealed class ShieldRing(System.Windows.Media.Brush accent) : FrameworkElement
{
    private readonly Pen _track = new(new SolidColorBrush(System.Windows.Media.Color.FromRgb(43, 64, 74)), 6);
    private readonly Pen _charge = new(accent, 6);
    private float? _level;

    public void SetLevel(float? level)
    {
        if (_level == level) return;
        _level = level;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_level is not float value) return;
        double radius = Math.Min(ActualWidth, ActualHeight) / 2 - 4;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, _track, center, radius, radius);
        if (value <= 0) return;
        if (value >= 100)
        {
            dc.DrawEllipse(null, _charge, center, radius, radius);
            return;
        }
        double angle = value * Math.PI / 50;
        var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(new Point(center.X, center.Y - radius), false, false);
            path.ArcTo(end, new Size(radius, radius), 0, value > 50, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, _charge, arc);
    }
}
