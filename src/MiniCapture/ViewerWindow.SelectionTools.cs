using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiniCapture.Resources;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

internal enum PixelPick
{
    Rectangle,
    Ellipse,
    Wand,
    Quick
}

// Selection tools of the pixel-region tool beyond a plain drag: magic wand (colour flood, the mask tool's SeedFill), quick select
// (paint over the subject, GrabCut finds its edge, the background-removal engine), edge clean-up (grow / shrink / smooth),
// invert, and a bridge between the pixel region and the mask. All results join the current region through the New / Add /
// Subtract / Intersect buttons (CombinePixelRegion).
public partial class ViewerWindow
{
    private int _pixelWandTolerance = 20;
    private int _refineRadius = 2;
    private bool _isPixelQuickDragging;
    private byte[]? _pixelQuickStroke;
    private WpfPoint _pixelQuickLast;
    private System.Windows.Shapes.Polyline? _pixelQuickPreview;
    private int _pixelQuickGeneration;
    // Wand / edge clean-up run off the UI thread; one at a time, and a result is dropped when the image changed meanwhile.
    private bool _selectionBusy;

    // ---- magic wand ----------------------------------------------------------------------------------------------

    private void OnPixelWandToleranceChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // The slider raises ValueChanged while InitializeComponent is still building the toolbar.
        if (PixelWandToleranceText is null)
        {
            return;
        }

        _pixelWandTolerance = (int)Math.Round(PixelWandToleranceSlider.Value);
        PixelWandToleranceText.Text = _pixelWandTolerance.ToString();
    }

    private async void ApplyPixelWand(WpfPoint displayPoint)
    {
        if (_editableImage is null || _selectionBusy)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var pixel = DisplayToPixel(displayPoint);
        int x = (int)Math.Floor(pixel.X), y = (int)Math.Floor(pixel.Y);
        if (x < 0 || y < 0 || x >= width || y >= height)
        {
            return;
        }

        CancelPixelQuick();
        var image = _editableImage;
        var composed = CopyBgra(ComposeImageForExport());
        var tolerance = _pixelWandTolerance;
        var work = await RunSelectionWorkAsync(() => SeedFill.ComputeMask(composed, width, height, x, y, tolerance, 0));
        if (work is not { } result || !ReferenceEquals(image, _editableImage) || _editTool != ViewerEditTool.PixelSelect)
        {
            return;
        }

        var (region, count) = result;
        if (count == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_MaskNothing);
            return;
        }

        FinishPixelRegionChange(region, width, height);
    }

    // ---- quick select ----------------------------------------------------------------------------------------------

    private double PixelQuickDiameter() =>
        Math.Max(4, BackgroundBrushDisplayPixels * (_editableImage?.PixelWidth ?? 1) / Math.Max(1, AnnotationOverlay.ActualWidth));

    private void BeginPixelQuick(WpfPoint displayPoint)
    {
        if (_editableImage is null)
        {
            return;
        }

        CancelPixelQuick();
        _pixelQuickGeneration++;
        _pixelQuickStroke = new byte[_editableImage.PixelWidth * _editableImage.PixelHeight];
        _pixelQuickLast = DisplayToPixel(displayPoint);
        _isPixelQuickDragging = true;
        _pixelQuickPreview = new System.Windows.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(WpfColor.FromArgb(150, 94, 234, 212)),
            StrokeThickness = BackgroundBrushDisplayPixels,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false,
            Points = new PointCollection { displayPoint }
        };
        AnnotationOverlay.Children.Add(_pixelQuickPreview);
        StampPixelQuick(_pixelQuickLast, _pixelQuickLast);
        AnnotationOverlay.CaptureMouse();
    }

    private void StampPixelQuick(WpfPoint from, WpfPoint to)
    {
        if (_pixelQuickStroke is not null && _editableImage is not null)
        {
            MaskOps.StampSegment(_pixelQuickStroke, _editableImage.PixelWidth, _editableImage.PixelHeight, from, to, PixelQuickDiameter(), MaskOps.On);
        }
    }

    private void ContinuePixelQuick(WpfPoint displayPoint)
    {
        if (!_isPixelQuickDragging)
        {
            return;
        }

        var pixel = DisplayToPixel(displayPoint);
        StampPixelQuick(_pixelQuickLast, pixel);
        _pixelQuickLast = pixel;
        _pixelQuickPreview?.Points.Add(displayPoint);
    }

    private void EndPixelQuick()
    {
        if (!_isPixelQuickDragging)
        {
            return;
        }

        _isPixelQuickDragging = false;
        AnnotationOverlay.ReleaseMouseCapture();
        _ = FinishPixelQuickAsync();
    }

    // Tool switch, Esc and a second stroke drop an unfinished stroke and invalidate a running computation.
    private bool CancelPixelQuick()
    {
        var had = _isPixelQuickDragging || _pixelQuickPreview is not null;
        _pixelQuickGeneration++;
        if (_isPixelQuickDragging)
        {
            _isPixelQuickDragging = false;
            AnnotationOverlay.ReleaseMouseCapture();
        }

        if (_pixelQuickPreview is not null)
        {
            AnnotationOverlay.Children.Remove(_pixelQuickPreview);
            _pixelQuickPreview = null;
        }

        return had;
    }

    private async Task FinishPixelQuickAsync()
    {
        var stroke = _pixelQuickStroke;
        var image = _editableImage;
        if (stroke is null || image is null)
        {
            CancelPixelQuick();
            return;
        }

        var generation = ++_pixelQuickGeneration;
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        var pixels = CopyBgra(ComposeImageForExport());
        var radius = (int)Math.Clamp(PixelQuickDiameter() * 2, 10, SelectionRefine.MaxRadius);
        SetViewerStatus(Strings.Viewer_Status_AutoRemoving);
        byte[]? weights;
        try
        {
            weights = await Task.Run(() =>
            {
                // The painted stroke is the sure subject; the area around it (grown) is where GrabCut may extend it.
                var hint = SelectionRefine.Grow(stroke, width, height, radius);
                return BackgroundRemover.ExtractSubject(pixels, hint, width, height, stroke, null);
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (generation == _pixelQuickGeneration)
            {
                CancelPixelQuick();
                SetViewerStatus(string.Format(Strings.Viewer_Status_AutoRunFailed, ex.Message));
            }

            return;
        }

        if (generation != _pixelQuickGeneration || !ReferenceEquals(image, _editableImage) || _editTool != ViewerEditTool.PixelSelect)
        {
            return;
        }

        if (_pixelQuickPreview is not null)
        {
            AnnotationOverlay.Children.Remove(_pixelQuickPreview);
            _pixelQuickPreview = null;
        }

        if (weights is null || MaskOps.Count(weights) == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_AutoFailed);
            return;
        }

        var region = new byte[weights.Length];
        for (var i = 0; i < region.Length; i++)
        {
            region[i] = weights[i] >= 128 ? MaskOps.On : (byte)0;
        }

        FinishPixelRegionChange(region, width, height);
    }

    // ---- shared helpers ------------------------------------------------------------------------------------------------

    private void FinishPixelRegionChange(byte[] region, int width, int height)
    {
        CombinePixelRegion(region, width, height);
        RenderAnnotations();
        UpdateToolContext();
        SetViewerStatus(_pixelSelection is { } selection
            ? string.Format(Strings.Viewer_Status_PixelRegionHint, selection.Width, selection.Height)
            : Strings.Viewer_Status_PixelRegionCleared);
    }

    // The current pixel region as a full-image 0 / 255 mask (a plain rectangle is filled in); null when there is none.
    private byte[]? CurrentPixelSelectionMask(int width, int height)
    {
        if (ActivePixelMask is { } mask)
        {
            return (byte[])mask.Clone();
        }

        if (_pixelSelection is not { } rect)
        {
            return null;
        }

        var filled = new byte[width * height];
        MaskOps.FillRectangle(filled, width, height, new WpfRect(rect.X, rect.Y, rect.Width, rect.Height));
        return filled;
    }

    private void SetPixelSelectionFromMask(byte[] mask, int width, int height)
    {
        PushPixelSelectionUndo();
        if (MaskOps.Bounds(mask, width, height) is { } bounds)
        {
            _pixelSelection = bounds;
            _pixelSelectionMask = mask;
            _pixelSelectionMaskWidth = width;
            _pixelSelectionMaskHeight = height;
        }
        else
        {
            _pixelSelection = null;
            _pixelSelectionMask = null;
        }

        RenderAnnotations();
        UpdateToolContext();
        SetViewerStatus(_pixelSelection is { } selection
            ? string.Format(Strings.Viewer_Status_PixelRegionHint, selection.Width, selection.Height)
            : Strings.Viewer_Status_PixelRegionCleared);
    }

    // ---- edge clean-up, invert, bridge ------------------------------------------------------------------------------------

    private void OnRefineRadiusChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RefineRadiusText is null)
        {
            return;
        }

        _refineRadius = (int)Math.Round(RefineRadiusSlider.Value);
        RefineRadiusText.Text = $"{_refineRadius}px";
    }

    // Runs heavy mask work on a worker thread while the status line says so. Null when it failed (the status already tells why).
    private async Task<T?> RunSelectionWorkAsync<T>(Func<T> work) where T : struct
    {
        _selectionBusy = true;
        SetViewerStatus(Strings.Viewer_Status_SelectionWorking);
        try
        {
            return await Task.Run(work);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetViewerStatus(string.Format(Strings.Viewer_Status_AutoRunFailed, ex.Message));
            return null;
        }
        finally
        {
            _selectionBusy = false;
        }
    }

    private async Task<byte[]?> RunRefineAsync(string operation, byte[] mask, int width, int height, int radius)
    {
        var result = await RunSelectionWorkAsync(() => new RefineResult(operation switch
        {
            "Grow" => SelectionRefine.Grow(mask, width, height, radius),
            "Shrink" => SelectionRefine.Shrink(mask, width, height, radius),
            _ => SelectionRefine.Smooth(mask, width, height, radius)
        }));
        return result?.Mask;
    }

    private readonly record struct RefineResult(byte[] Mask);

    private async void OnSelectionRefineClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null || _selectionBusy || sender is not WpfButton { Tag: string operation })
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        if (_editTool == ViewerEditTool.Mask)
        {
            if (!EnsureMask() || _mask is null || MaskOps.Count(_mask) == 0)
            {
                SetViewerStatus(Strings.Viewer_Status_NoSelection);
                return;
            }

            var source = (byte[])_mask.Clone();
            var maskImage = _editableImage;
            var refined = await RunRefineAsync(operation, source, width, height, _refineRadius);
            if (refined is null || !ReferenceEquals(maskImage, _editableImage) || _editTool != ViewerEditTool.Mask || _mask is null || _mask.Length != refined.Length)
            {
                return;
            }

            PushMaskUndo();
            refined.CopyTo(_mask, 0);
            UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
            SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
            return;
        }

        if (CurrentPixelSelectionMask(width, height) is not { } current)
        {
            SetViewerStatus(Strings.Viewer_Status_NoSelection);
            return;
        }

        var pixelImage = _editableImage;
        var refinedRegion = await RunRefineAsync(operation, current, width, height, _refineRadius);
        if (refinedRegion is null || !ReferenceEquals(pixelImage, _editableImage) || _editTool != ViewerEditTool.PixelSelect)
        {
            return;
        }

        SetPixelSelectionFromMask(refinedRegion, width, height);
    }

    private void OnSelectionInvertClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        // Nothing selected inverts to "everything".
        var mask = CurrentPixelSelectionMask(width, height) ?? new byte[width * height];
        MaskOps.Invert(mask);
        SetPixelSelectionFromMask(mask, width, height);
    }

    private void OnSelectionBridgeClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        if (_editTool == ViewerEditTool.PixelSelect)
        {
            if (CurrentPixelSelectionMask(width, height) is not { } region)
            {
                SetViewerStatus(Strings.Viewer_Status_NoSelection);
                return;
            }

            SetEditTool(ViewerEditTool.Mask);
            if (!IsMaskTool || !EnsureMask() || _mask is null)
            {
                return;
            }

            PushMaskUndo();
            MaskOps.Combine(_mask, region, MaskCombine.Replace);
            UpdateMaskOverlay(new Int32Rect(0, 0, _maskWidth, _maskHeight));
            SetViewerStatus(string.Format(Strings.Viewer_Status_MaskChanged, MaskOps.Count(_mask)));
        }
        else if (_editTool == ViewerEditTool.Mask)
        {
            if (_mask is null || MaskOps.Count(_mask) == 0)
            {
                SetViewerStatus(Strings.Viewer_Status_NoSelection);
                return;
            }

            var copy = (byte[])_mask.Clone();
            SetEditTool(ViewerEditTool.PixelSelect);
            SetPixelSelectionFromMask(copy, width, height);
        }
    }

    private void UpdateSelectionRefineGroup()
    {
        var isPixel = _editTool == ViewerEditTool.PixelSelect;
        var shows = isPixel || _editTool == ViewerEditTool.Mask;
        SelectionRefineGroup.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (!shows)
        {
            return;
        }

        // The mask tool already has its own invert button.
        SelectionInvertButton.Visibility = isPixel ? Visibility.Visible : Visibility.Collapsed;
        // The mask tool exists only in the advanced layout, so the bridge is advanced only too.
        SelectionBridgeButton.Visibility = _advancedMode ? Visibility.Visible : Visibility.Collapsed;
        SelectionBridgeButton.Content = isPixel ? Strings.Viewer_Bridge_ToMask : Strings.Viewer_Bridge_ToRegion;
    }
}
