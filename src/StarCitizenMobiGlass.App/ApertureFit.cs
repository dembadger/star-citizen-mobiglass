using System.Windows.Media;

namespace StarCitizenMobiGlass.App;

public sealed record ApertureFit(int Left = 0, int Right = 0, int Top = 0, int Bottom = 0, int X = 0, int Y = 0)
{
    public const int Limit = 256;
    public static bool IsNudge(TabAction action) => action is TabAction.OffsetLeft or TabAction.OffsetRight
        or TabAction.OffsetUp or TabAction.OffsetDown;

    public ApertureFit Nudge(TabAction action) => action switch
    {
        TabAction.OffsetLeft => this with { X = Math.Max(-Limit, X - 1) },
        TabAction.OffsetRight => this with { X = Math.Min(Limit, X + 1) },
        TabAction.OffsetUp => this with { Y = Math.Max(-Limit, Y - 1) },
        TabAction.OffsetDown => this with { Y = Math.Min(Limit, Y + 1) },
        _ => this
    };

    public Matrix Transform(double width, double height, double dpiX, double dpiY)
    {
        double left = Math.Clamp(Left, 0, Limit) / dpiX, right = Math.Clamp(Right, 0, Limit) / dpiX;
        double top = Math.Clamp(Top, 0, Limit) / dpiY, bottom = Math.Clamp(Bottom, 0, Limit) / dpiY;
        return new Matrix(Math.Max(1 / dpiX, width - left - right) / width, 0,
            0, Math.Max(1 / dpiY, height - top - bottom) / height,
            left + Math.Clamp(X, -Limit, Limit) / dpiX, top + Math.Clamp(Y, -Limit, Limit) / dpiY);
    }
}
