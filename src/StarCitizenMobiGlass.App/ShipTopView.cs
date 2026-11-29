using System.IO;
using System.Windows.Media.Imaging;

namespace StarCitizenMobiGlass.App;

internal sealed class ShipTopView(System.Windows.Media.Color tint) : System.Windows.Controls.Image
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
            var source = new FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            int stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int light = (pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8;
                pixels[i] = (byte)(tint.B * light / 255);
                pixels[i + 1] = (byte)(tint.G * light / 255);
                pixels[i + 2] = (byte)(tint.R * light / 255);
                pixels[i + 3] = (byte)(pixels[i + 3] * tint.A / 255);
            }
            var tinted = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
                source.Format, null, pixels, stride);
            tinted.Freeze();
            Source = tinted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot load ship image {0}: {1}", image, ex.Message);
        }
    }
}
