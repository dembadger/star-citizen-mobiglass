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
    private Viewbox? _remoteView;
    private bool _remoteFillPageWidth;

    internal void PrepareRemote(bool fillPageWidth = false)
    {
        _remoteFillPageWidth = fillPageWidth;
        _remoteView = (Viewbox)Content;
        Content = null;
        RefreshRemoteTemplate();
        RefreshState();
        LayoutRemote();
    }

    private void RefreshRemoteTemplate()
    {
        if (_remoteView is null) return;
        _pageView.Stretch = !_template.FullBleed && _remoteFillPageWidth ? Stretch.Fill : Stretch.Uniform;
        // Bound the rendered bitmap even for very large custom design canvases.
        _remoteScale = Math.Min(1, 1600d / Math.Max(_template.DesignWidth, _template.DesignHeight));
        _remoteFrame = null;
    }

    private void LayoutRemote()
    {
        var view = _remoteView ?? throw new InvalidOperationException("Remote MFD has not been initialized.");
        var size = new System.Windows.Size(Math.Max(1, Math.Round(_template.DesignWidth * _remoteScale)),
            Math.Max(1, Math.Round(_template.DesignHeight * _remoteScale)));
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
    }

    internal byte[] RemoteFrame()
    {
        if (_remoteFrame != null && Environment.TickCount64 - _encodedAt < 350) return _remoteFrame;
        LayoutRemote();
        var view = _remoteView!;
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight,
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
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
        var view = _remoteView!;
        var point = new System.Windows.Point(x * view.ActualWidth, y * view.ActualHeight);
        var target = VisualTreeHelper.HitTest(view, point)?.VisualHit;
        while (target != null)
        {
            if (target is System.Windows.Controls.Button button && (_pageButtons.Children.Contains(button) || button.Tag is PanelPage))
            {
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                _remoteFrame = null;
                return;
            }
            target = VisualTreeHelper.GetParent(target);
        }
    }
}
