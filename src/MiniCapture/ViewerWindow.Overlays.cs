using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MiniCapture.Resources;

namespace MiniCapture;

// View-only overlays (UX rework S2c-2): magnifier lens and guide lines/grid. Nothing here touches the image,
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

    private const double LensSize = 150;
    private const double MinMagnification = 2;
    private const double MaxMagnification = 16;
    private const double MinGridStepDips = 6;

    private GuideMode _guideMode;
    private bool _magnifierOn;
    private double _magnification = 4;
    private VisualBrush? _lensBrush;

    private void OnMagnifierClick(object sender, RoutedEventArgs e)
    {
        _magnifierOn = !_magnifierOn;
        SetViewButtonState(MagnifierButton, _magnifierOn);
        MagnifierLens.Visibility = Visibility.Collapsed;
        SetViewerStatus(_magnifierOn
            ? string.Format(Strings.Viewer_Status_MagnifierOn, _magnification)
            : Strings.Viewer_Status_MagnifierOff);
    }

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

    private void OnImageSurfaceSizeChanged(object sender, SizeChangedEventArgs e) => RedrawGuides();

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

        if (!_magnifierOn || !inside)
        {
            MagnifierLens.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateLens(surface, e.GetPosition(LensLayer));
    }

    private void OnStageMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        MagnifierLens.Visibility = Visibility.Collapsed;
        CursorPositionText.Text = string.Empty;
    }

    private void UpdateLens(System.Windows.Point surface, System.Windows.Point stage)
    {
        _lensBrush ??= new VisualBrush(ImageSurface) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox };
        var width = LensSize / _magnification / ImageSurface.ActualWidth;
        var height = LensSize / _magnification / ImageSurface.ActualHeight;
        _lensBrush.Viewbox = new Rect((surface.X / ImageSurface.ActualWidth) - (width / 2), (surface.Y / ImageSurface.ActualHeight) - (height / 2), width, height);
        MagnifierLens.Background = _lensBrush;

        // Sit to the lower right of the cursor; flip to the other side near the stage edge.
        const double offset = 22;
        var left = stage.X + offset + LensSize > LensLayer.ActualWidth ? stage.X - offset - LensSize : stage.X + offset;
        var top = stage.Y + offset + LensSize > LensLayer.ActualHeight ? stage.Y - offset - LensSize : stage.Y + offset;
        Canvas.SetLeft(MagnifierLens, Math.Max(0, left));
        Canvas.SetTop(MagnifierLens, Math.Max(0, top));
        MagnifierLens.Visibility = Visibility.Visible;
    }

    // Alt + wheel changes the lens magnification; returns true when the wheel event was consumed.
    private bool TryAdjustMagnification(MouseWheelEventArgs e)
    {
        if (!_magnifierOn || (Keyboard.Modifiers & ModifierKeys.Alt) != ModifierKeys.Alt)
        {
            return false;
        }

        _magnification = Math.Clamp(e.Delta > 0 ? _magnification * 1.5 : _magnification / 1.5, MinMagnification, MaxMagnification);
        SetViewerStatus(string.Format(Strings.Viewer_Status_MagnifierZoom, _magnification));
        OnStageMouseMove(ImageScrollViewer, e);
        e.Handled = true;
        return true;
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
