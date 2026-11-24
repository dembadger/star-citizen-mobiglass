using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace StarCitizenMobiGlass.App;

internal sealed class ShipTopView : System.Windows.Controls.Image
{
    private string? _classId;

    public void SetShip(string? classId)
    {
        if (string.Equals(_classId, classId, StringComparison.OrdinalIgnoreCase)) return;
        _classId = classId;
        var key = classId?.ToLowerInvariant();
        if (key == "rsi_constellation_andromeda") key = "rsi_constellation_andromeda_gs";
        using var stream = typeof(ShipTopView).Assembly.GetManifestResourceStream($"ShipArt.{key}.png");
        if (stream is null)
        {
            Source = null;
            return;
        }

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        Source = bitmap;
    }
}
