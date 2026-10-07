using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MiniCapture.Resources;
using WpfPoint = System.Windows.Point;
using WpfRectangle = System.Windows.Shapes.Rectangle;

namespace MiniCapture;

// Zoom tools (UX rework S2c-2, replace the cursor lens): ZoomIn = click zooms in at the cursor, drag zooms to the rectangle;
// ZoomOut = click zooms out at the cursor. Only changes the view; nothing is edited or saved.
public partial class ViewerWindow
{
    private const double ZoomToolFactor = 2;
    private const double ZoomToolClickSlop = 4;

    private bool _isZoomDragging;
    private WpfPoint _zoomDragStart;
    private WpfRectangle? _zoomBand;

    private void BeginZoomDrag(WpfPoint position)
    {
        _isZoomDragging = true;
        _zoomDragStart = position;
        _zoomBand = new WpfRectangle
        {
            Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 61, 203)),
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 61, 203)),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        AnnotationOverlay.Children.Add(_zoomBand);
        AnnotationOverlay.CaptureMouse();
    }

    private void UpdateZoomDrag(WpfPoint position)
    {
        if (_zoomBand is null)
        {
            return;
        }

        var moved = _editTool == ViewerEditTool.ZoomIn && (position - _zoomDragStart).Length >= ZoomToolClickSlop;
        _zoomBand.Visibility = moved ? Visibility.Visible : Visibility.Collapsed;
        var rect = new Rect(_zoomDragStart, position);
        System.Windows.Controls.Canvas.SetLeft(_zoomBand, rect.Left);
        System.Windows.Controls.Canvas.SetTop(_zoomBand, rect.Top);
        _zoomBand.Width = rect.Width;
        _zoomBand.Height = rect.Height;
    }

    private void EndZoomDrag(WpfPoint position, WpfPoint viewportPosition)
    {
        _isZoomDragging = false;
        AnnotationOverlay.ReleaseMouseCapture();
        if (_zoomBand is not null)
        {
            AnnotationOverlay.Children.Remove(_zoomBand);
            _zoomBand = null;
        }

        if (_editableImage is null || _zoom <= 0)
        {
            return;
        }

        var oldZoom = _zoom;
        var viewportWidth = ImageScrollViewer.ViewportWidth;
        var viewportHeight = ImageScrollViewer.ViewportHeight;
        var rect = new Rect(_zoomDragStart, position);
        double newZoom;
        double offsetX;
        double offsetY;
        if (_editTool == ViewerEditTool.ZoomIn && rect.Width >= ZoomToolClickSlop && rect.Height >= ZoomToolClickSlop && viewportWidth > 0 && viewportHeight > 0)
        {
            newZoom = Math.Clamp(Math.Min(viewportWidth / rect.Width, viewportHeight / rect.Height) * oldZoom, MinZoom, MaxZoom);
            var centerX = (rect.Left + (rect.Width / 2)) / oldZoom;
            var centerY = (rect.Top + (rect.Height / 2)) / oldZoom;
            offsetX = (centerX * newZoom) - (viewportWidth / 2);
            offsetY = (centerY * newZoom) - (viewportHeight / 2);
        }
        else
        {
            var zoomOut = _editTool == ViewerEditTool.ZoomOut;
            newZoom = Math.Clamp(zoomOut ? oldZoom / ZoomToolFactor : oldZoom * ZoomToolFactor, MinZoom, MaxZoom);
            offsetX = (position.X / oldZoom * newZoom) - viewportPosition.X;
            offsetY = (position.Y / oldZoom * newZoom) - viewportPosition.Y;
        }

        if (Math.Abs(newZoom - oldZoom) < 0.0001)
        {
            return;
        }

        SetZoom(newZoom);
        ImageScrollViewer.UpdateLayout();
        ImageScrollViewer.ScrollToHorizontalOffset(Math.Max(0, offsetX));
        ImageScrollViewer.ScrollToVerticalOffset(Math.Max(0, offsetY));
    }
}
