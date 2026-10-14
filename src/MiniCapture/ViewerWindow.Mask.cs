using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

internal enum MaskSubTool
{
    Seed,
    SeedErase,
    Brush,
    Erase,
    Region,
    Point
}

// Mask mode: a width x height byte mask over the image (0 outside, 255 inside) painted with seed / seed eraser / brush /
// eraser / region tools, plus numbered points. The mask lives in memory only while the same image is open and has its own
// undo stack; Ctrl+Z undoes mask edits first while the Mask tool is active.
public partial class ViewerWindow
{
    private const int MaxMaskUndo = 20;
    private const double MaskRegionCloseDisplayPixels = 9;

    private byte[]? _mask;
    private int _maskWidth;
    private int _maskHeight;
    private readonly List<byte[]> _maskUndo = new();
    private readonly List<byte[]> _maskRedo = new();
    private MaskSubTool _maskTool = MaskSubTool.Seed;
    private int _maskTolerance = 20;
    private int _maskRadius;
    private int _maskBrushSize = 30;
    private bool _maskRegionErase;
    private WriteableBitmap? _maskBitmap;
    private System.Windows.Controls.Image? _maskElement;
    private bool _isMaskPainting;
    private bool _maskPaintErase;
    private WpfPoint _maskLastPixel;
    private readonly List<WpfPoint> _maskRegionPoints = new();
    private System.Windows.Shapes.Polyline? _maskRegionPreview;
    private readonly List<WpfPoint> _maskPoints = new();
    private readonly List<FrameworkElement> _maskPointElements = new();

    private bool IsMaskTool => _editTool == ViewerEditTool.Mask;

    private bool MaskCanUndo => IsMaskTool && _mask is not null && _maskUndo.Count > 0;

    private bool MaskCanRedo => IsMaskTool && _mask is not null && _maskRedo.Count > 0;

    private bool EnsureMask()
    {
        if (_editableImage is null)
        {
            return false;
        }

        if (_mask is null || _maskWidth != _editableImage.PixelWidth || _maskHeight != _editableImage.PixelHeight)
        {
            ResetMask();
            _maskWidth = _editableImage.PixelWidth;
            _maskHeight = _editableImage.PixelHeight;
            _mask = new byte[_maskWidth * _maskHeight];
            RebuildMaskBitmap();
            RefreshMaskVisuals();
        }

        return true;
    }

    // The mask belongs to one image: a new image, or one with another size (rotate, crop), starts with an empty mask.
    private void ResetMask()
    {
        ResetBackgroundRemove();
        EndMaskPaint();
        CancelMaskRegion();
        _mask = null;
        _maskWidth = _maskHeight = 0;
        _maskUndo.Clear();
        _maskRedo.Clear();
        _maskPoints.Clear();
        _maskBitmap = null;
        RefreshMaskVisuals();
        UpdateEditButtons();
    }

    private void InvalidateMaskIfSizeChanged(BitmapSource bitmap)
    {
        if (_mask is not null && (_maskWidth != bitmap.PixelWidth || _maskHeight != bitmap.PixelHeight))
        {
            ResetMask();
        }
    }

    // ---- overlay -------------------------------------------------------------------------------------------------

    private void RebuildMaskBitmap()
    {
        if (_mask is null)
        {
            _maskBitmap = null;
            return;
        }

        _maskBitmap = new WriteableBitmap(_maskWidth, _maskHeight, 96, 96, PixelFormats.Pbgra32, null);
        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
    }

    // Premultiplied red at ~45% so the image stays readable under the mask.
    private void UpdateMaskOverlay(Int32Rect dirty)
    {
        if (_mask is null || _maskBitmap is null || dirty.Width <= 0 || dirty.Height <= 0)
        {
            return;
        }

        const int alpha = 115;
        const byte b = 60 * alpha / 255, g = 40 * alpha / 255, r = 255 * alpha / 255;
        var buffer = new byte[dirty.Width * dirty.Height * 4];
        for (var y = 0; y < dirty.Height; y++)
        {
            for (var x = 0; x < dirty.Width; x++)
            {
                if (_mask[(dirty.Y + y) * _maskWidth + dirty.X + x] == 0)
                {
                    continue;
                }

                var offset = (y * dirty.Width + x) * 4;
                buffer[offset] = b;
                buffer[offset + 1] = g;
                buffer[offset + 2] = r;
                buffer[offset + 3] = alpha;
            }
        }

        _maskBitmap.WritePixels(dirty, buffer, dirty.Width * 4, 0);
    }

    // The overlay children are rebuilt on every zoom/resize, so the mask image and the point markers are re-added here.
    private void RefreshMaskVisuals()
    {
        if (_maskElement is not null)
        {
            AnnotationOverlay.Children.Remove(_maskElement);
            _maskElement = null;
        }

        foreach (var element in _maskPointElements)
        {
            AnnotationOverlay.Children.Remove(element);
        }

        _maskPointElements.Clear();
        if (_maskRegionPreview is not null)
        {
            AnnotationOverlay.Children.Remove(_maskRegionPreview);
            _maskRegionPreview = null;
        }

        if (!IsMaskTool || _editableImage is null)
        {
            return;
        }

        if (_maskBitmap is not null && _mask is not null)
        {
            var rect = PixelToDisplayRect(new WpfRect(0, 0, _maskWidth, _maskHeight));
            _maskElement = new System.Windows.Controls.Image
            {
                Source = _maskBitmap,
                Width = Math.Max(1, rect.Width),
                Height = Math.Max(1, rect.Height),
                Stretch = Stretch.Fill,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_maskElement, BitmapScalingMode.NearestNeighbor);
            Canvas.SetLeft(_maskElement, rect.Left);
            Canvas.SetTop(_maskElement, rect.Top);
            AnnotationOverlay.Children.Add(_maskElement);
        }

        for (var i = 0; i < _maskPoints.Count; i++)
        {
            var center = PixelToDisplayPoint(_maskPoints[i]);
            var marker = new Grid { Width = 22, Height = 22, IsHitTestVisible = false };
            marker.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Fill = new SolidColorBrush(WpfColor.FromRgb(37, 99, 235)),
                Stroke = System.Windows.Media.Brushes.White,
                StrokeThickness = 2
            });
            marker.Children.Add(new TextBlock
            {
                Text = (i + 1).ToString(),
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Canvas.SetLeft(marker, center.X - 11);
            Canvas.SetTop(marker, center.Y - 11);
            AnnotationOverlay.Children.Add(marker);
            _maskPointElements.Add(marker);
        }

        if (_maskRegionPoints.Count > 0)
        {
            UpdateMaskRegionPreview(null);
        }
    }

    // ---- undo / redo ---------------------------------------------------------------------------------------------

    private void PushMaskUndo()
    {
        if (_mask is null)
        {
            return;
        }

        _maskUndo.Add((byte[])_mask.Clone());
        if (_maskUndo.Count > MaxMaskUndo)
        {
            _maskUndo.RemoveAt(0);
        }

        _maskRedo.Clear();
        UpdateEditButtons();
    }

    private void DropLastMaskUndo()
    {
        if (_maskUndo.Count > 0)
        {
            _maskUndo.RemoveAt(_maskUndo.Count - 1);
            UpdateEditButtons();
        }
    }

    private bool TryUndoMask()
    {
        if (!MaskCanUndo || _mask is null)
        {
            return false;
        }

        EndMaskPaint();
        CancelMaskRegion();
        _maskRedo.Add((byte[])_mask.Clone());
        var previous = _maskUndo[^1];
        _maskUndo.RemoveAt(_maskUndo.Count - 1);
        previous.CopyTo(_mask, 0);
        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
        UpdateEditButtons();
        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
        return true;
    }

    private bool TryRedoMask()
    {
        if (!MaskCanRedo || _mask is null)
        {
            return false;
        }

        EndMaskPaint();
        CancelMaskRegion();
        _maskUndo.Add((byte[])_mask.Clone());
        var next = _maskRedo[^1];
        _maskRedo.RemoveAt(_maskRedo.Count - 1);
        next.CopyTo(_mask, 0);
        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
        UpdateEditButtons();
        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
        return true;
    }

    // ---- toolbar -------------------------------------------------------------------------------------------------

    private void UpdateMaskContext()
    {
        foreach (var button in MaskSubToolPanel.Children.OfType<System.Windows.Controls.Button>())
        {
            SetViewButtonState(button, string.Equals(button.Tag as string, _maskTool.ToString(), StringComparison.Ordinal));
        }

        var usesSeed = _maskTool is MaskSubTool.Seed or MaskSubTool.SeedErase;
        var usesBrush = _maskTool is MaskSubTool.Brush or MaskSubTool.Erase;
        MaskSeedOptions.Visibility = usesSeed ? Visibility.Visible : Visibility.Collapsed;
        MaskBrushOptions.Visibility = usesBrush ? Visibility.Visible : Visibility.Collapsed;
        MaskRegionEraseToggle.Visibility = _maskTool == MaskSubTool.Region ? Visibility.Visible : Visibility.Collapsed;
        MaskClearPointsButton.Visibility = _maskTool == MaskSubTool.Point ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMaskSubToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } ||
            !Enum.TryParse<MaskSubTool>(tag, out var tool))
        {
            return;
        }

        EndMaskPaint();
        CancelMaskRegion();
        _maskTool = tool;
        UpdateMaskContext();
        SetViewerStatus(tool switch
        {
            MaskSubTool.Seed => Strings.Viewer_Mask_SeedTip,
            MaskSubTool.SeedErase => Strings.Viewer_Mask_SeedEraseTip,
            MaskSubTool.Brush => Strings.Viewer_Mask_BrushTip,
            MaskSubTool.Erase => Strings.Viewer_Mask_EraseTip,
            MaskSubTool.Region => Strings.Viewer_Mask_RegionTip,
            _ => Strings.Viewer_Mask_PointTip
        });
    }

    private void OnMaskOptionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // The sliders raise ValueChanged while InitializeComponent is still building the toolbar.
        if (MaskBrushText is null)
        {
            return;
        }

        _maskTolerance = (int)Math.Round(MaskToleranceSlider.Value);
        MaskToleranceText.Text = _maskTolerance.ToString();
        var radius = (int)Math.Round(MaskRadiusSlider.Value);
        _maskRadius = radius >= SeedRadiusSliderMax ? 0 : radius;
        MaskRadiusText.Text = _maskRadius == 0 ? Strings.Viewer_Seed_RadiusUnlimited : $"{_maskRadius}px";
        _maskBrushSize = (int)Math.Round(MaskBrushSlider.Value);
        MaskBrushText.Text = $"{_maskBrushSize}px";
    }

    private void OnMaskOptionToggled(object sender, RoutedEventArgs e)
    {
        if (MaskRegionEraseToggle is not null)
        {
            _maskRegionErase = MaskRegionEraseToggle.IsChecked == true;
        }
    }

    private void OnMaskInvertClick(object sender, RoutedEventArgs e)
    {
        if (!EnsureMask() || _mask is null)
        {
            return;
        }

        PushMaskUndo();
        MaskOps.Invert(_mask);
        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
    }

    private void OnMaskClearClick(object sender, RoutedEventArgs e)
    {
        if (_mask is null || MaskOps.Count(_mask) == 0)
        {
            return;
        }

        PushMaskUndo();
        Array.Clear(_mask);
        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
        SetViewerStatus(Strings.Viewer_Status_MaskCleared);
    }

    private void OnMaskClearPointsClick(object sender, RoutedEventArgs e)
    {
        _maskPoints.Clear();
        RefreshMaskVisuals();
    }

    // ---- mouse ---------------------------------------------------------------------------------------------------

    private void HandleMaskMouseDown(WpfPoint displayPoint, int clickCount)
    {
        if (!EnsureMask())
        {
            return;
        }

        var pixel = DisplayToPixel(displayPoint);
        switch (_maskTool)
        {
            case MaskSubTool.Seed:
                ApplyMaskSeed(pixel, erase: false);
                break;
            case MaskSubTool.SeedErase:
                ApplyMaskSeed(pixel, erase: true);
                break;
            case MaskSubTool.Brush:
                BeginMaskPaint(pixel, erase: false);
                break;
            case MaskSubTool.Erase:
                BeginMaskPaint(pixel, erase: true);
                break;
            case MaskSubTool.Region:
                AddMaskRegionPoint(displayPoint, pixel, clickCount);
                break;
            default:
                _maskPoints.Add(new WpfPoint(Math.Clamp(pixel.X, 0, _maskWidth), Math.Clamp(pixel.Y, 0, _maskHeight)));
                RefreshMaskVisuals();
                SetViewerStatus($"{Strings.Viewer_Mask_Point} {_maskPoints.Count}");
                break;
        }
    }

    private void ApplyMaskSeed(WpfPoint pixel, bool erase)
    {
        if (_mask is null || _editableImage is null)
        {
            return;
        }

        var seedX = (int)Math.Floor(pixel.X);
        var seedY = (int)Math.Floor(pixel.Y);
        var composed = CopyBgra(ComposeImageForExport());
        var (region, count) = SeedFill.ComputeMask(composed, _maskWidth, _maskHeight, seedX, seedY, _maskTolerance, _maskRadius);
        if (count == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_MaskNothing);
            return;
        }

        PushMaskUndo();
        var changed = MaskOps.Merge(_mask, region, erase ? (byte)0 : MaskOps.On);
        if (changed == 0)
        {
            DropLastMaskUndo();
            SetViewerStatus(Strings.Viewer_Status_MaskNothing);
            return;
        }

        UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
    }

    private void BeginMaskPaint(WpfPoint pixel, bool erase)
    {
        if (_mask is null)
        {
            return;
        }

        PushMaskUndo();
        _isMaskPainting = true;
        _maskPaintErase = erase;
        _maskLastPixel = pixel;
        UpdateMaskOverlay(MaskOps.StampDisc(_mask, _maskWidth, _maskHeight, pixel.X, pixel.Y, _maskBrushSize, erase ? (byte)0 : MaskOps.On));
        AnnotationOverlay.CaptureMouse();
    }

    private void ContinueMaskPaint(WpfPoint displayPoint)
    {
        if (!_isMaskPainting || _mask is null)
        {
            return;
        }

        var pixel = DisplayToPixel(displayPoint);
        UpdateMaskOverlay(MaskOps.StampSegment(_mask, _maskWidth, _maskHeight, _maskLastPixel, pixel, _maskBrushSize, _maskPaintErase ? (byte)0 : MaskOps.On));
        _maskLastPixel = pixel;
    }

    private void EndMaskPaint()
    {
        if (!_isMaskPainting)
        {
            return;
        }

        _isMaskPainting = false;
        AnnotationOverlay.ReleaseMouseCapture();
        if (_mask is not null)
        {
            SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
        }
    }

    private void AddMaskRegionPoint(WpfPoint displayPoint, WpfPoint pixel, int clickCount)
    {
        // A double-click finishes with the points placed so far (its first click already added the last point).
        if (clickCount >= 2)
        {
            FinishMaskRegion();
            return;
        }

        if (_maskRegionPoints.Count >= 3 &&
            (PixelToDisplayPoint(_maskRegionPoints[0]) - displayPoint).Length <= MaskRegionCloseDisplayPixels)
        {
            FinishMaskRegion();
            return;
        }

        _maskRegionPoints.Add(pixel);
        UpdateMaskRegionPreview(displayPoint);
    }

    private void UpdateMaskRegionPreview(WpfPoint? cursorDisplay)
    {
        if (_maskRegionPreview is null)
        {
            _maskRegionPreview = new System.Windows.Shapes.Polyline
            {
                Stroke = new SolidColorBrush(WpfColor.FromRgb(94, 234, 212)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false
            };
            AnnotationOverlay.Children.Add(_maskRegionPreview);
        }

        var points = new PointCollection(_maskRegionPoints.Select(PixelToDisplayPoint));
        if (cursorDisplay is { } cursor)
        {
            points.Add(cursor);
        }

        _maskRegionPreview.Points = points;
    }

    private void FinishMaskRegion()
    {
        if (_mask is null || _maskRegionPoints.Count < 3)
        {
            CancelMaskRegion();
            return;
        }

        PushMaskUndo();
        UpdateMaskOverlay(MaskOps.FillPolygon(_mask, _maskWidth, _maskHeight, _maskRegionPoints, _maskRegionErase ? (byte)0 : MaskOps.On));
        CancelMaskRegion();
        SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
    }

    private bool CancelMaskRegion()
    {
        var hadPoints = _maskRegionPoints.Count > 0;
        _maskRegionPoints.Clear();
        if (_maskRegionPreview is not null)
        {
            AnnotationOverlay.Children.Remove(_maskRegionPreview);
            _maskRegionPreview = null;
        }

        return hadPoints;
    }

    private void RemoveLastMaskPoint()
    {
        if (_maskPoints.Count == 0)
        {
            return;
        }

        _maskPoints.RemoveAt(_maskPoints.Count - 1);
        RefreshMaskVisuals();
    }
}
