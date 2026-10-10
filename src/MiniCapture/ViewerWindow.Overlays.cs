using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MiniCapture.Resources;

namespace MiniCapture;

// View-only overlay (UX rework S2c-2): guide lines/grid + cursor coordinates. Nothing here touches the image,
// the annotations or the saved file, and the state is not persisted (both start off).
public partial class ViewerWindow
{
    private enum GuideMode
    {
        Off,
        Center,
        Grid10,
        Grid50,
        Grid100
    }

    private const double MinGridStepDips = 6;

    private GuideMode _guideMode;




    private void OnGuidesClick(object sender, RoutedEventArgs e)
    {
        _guideMode = _guideMode == GuideMode.Grid100 ? GuideMode.Off : _guideMode + 1;
        SetViewButtonState(GuidesButton, _guideMode != GuideMode.Off);
        RedrawGuides();
        CursorPositionText.Text = string.Empty;
        SetViewerStatus(_guideMode switch
        {
            GuideMode.Center => Strings.Viewer_Status_GuideCenter,
            GuideMode.Grid10 => string.Format(Strings.Viewer_Status_GuideGrid, 10),
            GuideMode.Grid50 => string.Format(Strings.Viewer_Status_GuideGrid, 50),
            GuideMode.Grid100 => string.Format(Strings.Viewer_Status_GuideGrid, 100),
            _ => Strings.Viewer_Status_GuideOff
        });
    }

    private void OnImageSurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        RedrawGuides();
        LayoutPiece();
        LayoutPixelCursor();
    }

    private void OnStageMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var imageWidth = PreviewImage.Source is System.Windows.Media.Imaging.BitmapSource bitmap ? bitmap.PixelWidth : 0;
        var imageHeight = PreviewImage.Source is System.Windows.Media.Imaging.BitmapSource bitmap2 ? bitmap2.PixelHeight : 0;
        var surface = e.GetPosition(ImageSurface);
        var inside = imageWidth > 0 && ImageSurface.ActualWidth > 0 && ImageSurface.ActualHeight > 0 &&
                     surface.X >= 0 && surface.Y >= 0 && surface.X < ImageSurface.ActualWidth && surface.Y < ImageSurface.ActualHeight;

        CursorPositionText.Text = inside && _guideMode != GuideMode.Off
            ? $"{(int)(surface.X / ImageSurface.ActualWidth * imageWidth)}, {(int)(surface.Y / ImageSurface.ActualHeight * imageHeight)}"
            : string.Empty;

    }

    private void OnStageMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        CursorPositionText.Text = string.Empty;
    }

    private void RedrawGuides()
    {
        GuideCanvas.Children.Clear();
        var width = ImageSurface.ActualWidth;
        var height = ImageSurface.ActualHeight;
        if (_guideMode == GuideMode.Off || width <= 0 || height <= 0 || PreviewImage.Source is not System.Windows.Media.Imaging.BitmapSource bitmap)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            void Line(double x1, double y1, double x2, double y2)
            {
                context.BeginFigure(new System.Windows.Point(x1, y1), false, false);
                context.LineTo(new System.Windows.Point(x2, y2), true, false);
            }

            if (_guideMode == GuideMode.Center)
            {
                Line(width / 2, 0, width / 2, height);
                Line(0, height / 2, width, height / 2);
            }
            else
            {
                var imagePixels = _guideMode switch { GuideMode.Grid10 => 10, GuideMode.Grid50 => 50, _ => 100 };
                var stepX = imagePixels * width / bitmap.PixelWidth;
                var stepY = imagePixels * height / bitmap.PixelHeight;
                var factor = 1;
                while (Math.Min(stepX, stepY) * factor < MinGridStepDips)
                {
                    factor *= 2;
                }

                for (var x = stepX * factor; x < width; x += stepX * factor)
                {
                    Line(x, 0, x, height);
                }

                for (var y = stepY * factor; y < height; y += stepY * factor)
                {
                    Line(0, y, width, y);
                }
            }
        }

        geometry.Freeze();
        // Dark line plus a lighter dashed line on top so the guide stays visible on any background.
        GuideCanvas.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(150, 0, 0, 0)), StrokeThickness = 1, SnapsToDevicePixels = true });
        GuideCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = geometry,
            Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 255, 61, 203)),
            StrokeThickness = 1,
            StrokeDashArray = [4, 4],
            SnapsToDevicePixels = true
        });
    }
}
