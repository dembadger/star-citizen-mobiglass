using System.IO;
using System.Windows.Media.Imaging;

namespace StarCitizenMobiGlass.App;

internal sealed class ShipTopView : System.Windows.Controls.Image
{
    private string? _classId;

    public void SetShip(string? classId)
    {
        if (string.Equals(_classId, classId, StringComparison.OrdinalIgnoreCase)) return;
        _classId = classId;
        Source = null;
        if (ShipCatalog.Find(classId)?.Image is not string image) return;

        try
        {
            using var stream = File.OpenRead(Path.Combine(ShipCatalog.DirectoryPath, image));
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            Source = bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot load ship image {0}: {1}", image, ex.Message);
        }
    }
}
