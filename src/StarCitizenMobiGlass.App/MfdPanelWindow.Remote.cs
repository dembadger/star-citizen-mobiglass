using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StarCitizenMobiGlass.App;

public sealed partial class MfdPanelWindow
{
    private byte[]? _remoteFrame;
    private long _encodedAt;
    private double _remoteScale;
    private Viewbox _remoteView = null!;

    internal void PrepareRemote(bool fillPageWidth = false)
    {
        if (!_template.FullBleed && fillPageWidth)
            _pageView.Stretch = Stretch.Fill;
        // Bound the rendered bitmap even for very large custom design canvases.
        _remoteScale = Math.Min(1, 1600d / Math.Max(_template.DesignWidth, _template.DesignHeight));
        _remoteView = (Viewbox)Content;
        Content = null;
        RefreshState();
        LayoutRemote();
    }

    private void LayoutRemote()
    {
        var size = new System.Windows.Size(Math.Max(1, Math.Round(_template.DesignWidth * _remoteScale)),
            Math.Max(1, Math.Round(_template.DesignHeight * _remoteScale)));
        _remoteView.Measure(size);
        _remoteView.Arrange(new Rect(size));
        _remoteView.UpdateLayout();
    }

    internal byte[] RemoteFrame()
    {
        if (_remoteFrame != null && Environment.TickCount64 - _encodedAt < 350) return _remoteFrame;
        LayoutRemote();
        var bitmap = new RenderTargetBitmap((int)_remoteView.ActualWidth, (int)_remoteView.ActualHeight,
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_remoteView);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        _encodedAt = Environment.TickCount64;
        return _remoteFrame = buffer.ToArray();
    }

    internal void TapRemote(double x, double y)
    {
        LayoutRemote();
        var point = new System.Windows.Point(x * _remoteView.ActualWidth, y * _remoteView.ActualHeight);
        var target = VisualTreeHelper.HitTest(_remoteView, point)?.VisualHit;
        while (target != null)
        {
            if (target is System.Windows.Controls.Button button && _pageButtons.Children.Contains(button))
            {
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                _remoteFrame = null;
                return;
            }
            target = VisualTreeHelper.GetParent(target);
        }
    }
}
