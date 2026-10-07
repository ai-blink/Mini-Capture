using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfRectangle = System.Windows.Shapes.Rectangle;

namespace MiniCapture;

// Crop frame handles: drag the 4 edges / 4 corners of the crop frame on the image. The sliders and number boxes stay
// the source of truth (this only writes them), so apply/cancel/undo behave exactly as before.
public partial class ViewerWindow
{
    private const double CropHandleSize = 10;

    private ResizeEdges? _cropDragEdges;

    private void AddCropHandles(Rect frame)
    {
        for (var horizontal = -1; horizontal <= 1; horizontal++)
        {
            for (var vertical = -1; vertical <= 1; vertical++)
            {
                if (horizontal == 0 && vertical == 0)
                {
                    continue;
                }

                var edges = new ResizeEdges(horizontal, vertical);
                var handle = new WpfRectangle
                {
                    Width = CropHandleSize,
                    Height = CropHandleSize,
                    Fill = WpfBrushes.White,
                    Stroke = new SolidColorBrush(WpfColor.FromRgb(25, 127, 120)),
                    StrokeThickness = 1.5,
                    Tag = edges,
                    Cursor = CropHandleCursor(edges)
                };
                var x = horizontal switch { -1 => frame.Left, 1 => frame.Right, _ => frame.Left + (frame.Width / 2) };
                var y = vertical switch { -1 => frame.Top, 1 => frame.Bottom, _ => frame.Top + (frame.Height / 2) };
                Canvas.SetLeft(handle, x - (CropHandleSize / 2));
                Canvas.SetTop(handle, y - (CropHandleSize / 2));
                handle.MouseLeftButtonDown += OnCropHandleMouseLeftButtonDown;
                AnnotationOverlay.Children.Add(handle);
            }
        }
    }

    private static System.Windows.Input.Cursor CropHandleCursor(ResizeEdges edges) => (edges.Horizontal, edges.Vertical) switch
    {
        (0, _) => System.Windows.Input.Cursors.SizeNS,
        (_, 0) => System.Windows.Input.Cursors.SizeWE,
        var (h, v) when h == v => System.Windows.Input.Cursors.SizeNWSE,
        _ => System.Windows.Input.Cursors.SizeNESW
    };

    private void OnCropHandleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ResizeEdges edges })
        {
            _cropDragEdges = edges;
            AnnotationOverlay.CaptureMouse();
            e.Handled = true;
        }
    }

    private bool TryUpdateCropDrag(System.Windows.Input.MouseEventArgs e)
    {
        if (_cropDragEdges is not { } edges || _editableImage is null)
        {
            return false;
        }

        if (!_isCropMode || e.LeftButton != MouseButtonState.Pressed)
        {
            TryEndCropDrag();
            return false;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var position = e.GetPosition(AnnotationOverlay);
        var pixelX = (int)Math.Round(position.X / Math.Max(1, AnnotationOverlay.ActualWidth) * width);
        var pixelY = (int)Math.Round(position.Y / Math.Max(1, AnnotationOverlay.ActualHeight) * height);
        var left = (int)Math.Round(CropLeftSlider.Value);
        var right = (int)Math.Round(CropRightSlider.Value);
        var top = (int)Math.Round(CropTopSlider.Value);
        var bottom = (int)Math.Round(CropBottomSlider.Value);

        if (edges.Horizontal < 0)
        {
            left = Math.Clamp(pixelX, 0, Math.Max(0, width - right - 1));
        }
        else if (edges.Horizontal > 0)
        {
            right = Math.Clamp(width - pixelX, 0, Math.Max(0, width - left - 1));
        }

        if (edges.Vertical < 0)
        {
            top = Math.Clamp(pixelY, 0, Math.Max(0, height - bottom - 1));
        }
        else if (edges.Vertical > 0)
        {
            bottom = Math.Clamp(height - pixelY, 0, Math.Max(0, height - top - 1));
        }

        _isUpdatingCropControls = true;
        try
        {
            CropLeftSlider.Maximum = Math.Max(0, width - right - 1);
            CropRightSlider.Maximum = Math.Max(0, width - left - 1);
            CropTopSlider.Maximum = Math.Max(0, height - bottom - 1);
            CropBottomSlider.Maximum = Math.Max(0, height - top - 1);
            CropLeftSlider.Value = left;
            CropRightSlider.Value = right;
            CropTopSlider.Value = top;
            CropBottomSlider.Value = bottom;
        }
        finally
        {
            _isUpdatingCropControls = false;
        }

        SynchronizeCropControls();
        RenderAnnotations();
        return true;
    }

    private void OnOverlayLostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e) => _cropDragEdges = null;

    private bool TryEndCropDrag()
    {
        if (_cropDragEdges is null)
        {
            return false;
        }

        _cropDragEdges = null;
        AnnotationOverlay.ReleaseMouseCapture();
        return true;
    }
}
