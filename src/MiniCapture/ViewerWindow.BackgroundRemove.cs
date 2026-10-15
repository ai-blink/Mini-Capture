using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;

namespace MiniCapture;

// Background removal tool: (1) drag a loose loop around the subject, (2) the result appears at once with the background
// tinted red, (3) optionally drag over parts to keep (left button) or to remove (right button / Ctrl + left) and the result
// updates, (4) Enter makes the background transparent as one undo step, Esc cancels. The cut-out itself is GrabCut
// (BackgroundRemover); everything here is only the interaction.
public partial class ViewerWindow
{
    private const double BackgroundBrushDisplayPixels = 14;

    private bool IsBackgroundRemoveTool => _editTool == ViewerEditTool.BackgroundRemove;

    private readonly List<WpfPoint> _bgLasso = new();
    private byte[]? _bgPixels;
    private byte[]? _bgHint;
    private byte[]? _bgKeep;
    private byte[]? _bgRemove;
    private byte[]? _bgSubject;
    private int _bgWidth;
    private int _bgHeight;
    private int _bgGeneration;
    private bool _bgDragging;
    private bool _bgStrokeRemove;
    private bool _bgLassoPhase;
    private WpfPoint _bgLastPixel;
    private System.Windows.Shapes.Polyline? _bgLassoShape;
    private WriteableBitmap? _bgPreviewBitmap;
    private System.Windows.Controls.Image? _bgPreviewElement;

    private bool _bgBusy;
    private byte[]? _bgBase; // the result before any keep/remove stroke
    private bool _bgPending; // a recomputation is running, so _bgSubject is not the result of the current strokes yet
    private readonly List<(byte[]? Keep, byte[]? Remove)> _bgUndo = new();
    private readonly List<(byte[]? Keep, byte[]? Remove)> _bgRedo = new();

    private bool BackgroundRemoveActive => _bgBusy || _bgLassoPhase || _bgSubject is not null || _bgHint is not null;

    private void OnBackgroundRemoveApplyClick(object sender, RoutedEventArgs e) => ApplyBackgroundRemoval();

    private void OnBackgroundRemoveAiClick(object sender, RoutedEventArgs e) => _ = StartAutoBackgroundRemovalAsync(useAi: true);

    private void OnBackgroundRemoveQuickClick(object sender, RoutedEventArgs e) => _ = StartAutoBackgroundRemovalAsync(useAi: false);

    // One click: find the subject by itself (AI model, or the model-free colour-contrast method), show the result as the same
    // red-tinted preview as the loop tool, and let the user refine with strokes or apply with Enter.
    private async Task StartAutoBackgroundRemovalAsync(bool useAi)
    {
        if (_editableImage is null)
        {
            SetViewerStatus(Strings.Viewer_Status_NothingToOpen);
            return;
        }

        if (_bgBusy)
        {
            return; // an automatic run is already working; Esc cancels it
        }

        if (!IsBackgroundRemoveTool)
        {
            SetEditTool(ViewerEditTool.BackgroundRemove);
        }

        ResetBackgroundRemove();
        _bgBusy = true;
        var generation = ++_bgGeneration;
        try
        {
            await RunAutoBackgroundRemovalAsync(useAi, generation);
        }
        finally
        {
            if (generation == _bgGeneration)
            {
                _bgBusy = false;
            }
        }
    }

    private async Task RunAutoBackgroundRemovalAsync(bool useAi, int generation)
    {
        if (useAi && !await EnsureAiModelAsync())
        {
            return;
        }

        // The image may have been closed or replaced while the model downloaded, or the user pressed Esc.
        if (generation != _bgGeneration || _editableImage is not { } image)
        {
            return;
        }

        var pixels = CopyBgra(image);
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        SetViewerStatus(Strings.Viewer_Status_AutoRemoving);
        byte[]? weights;
        try
        {
            weights = await Task.Run(() =>
            {
                if (!useAi)
                {
                    return BackgroundRemover.AutoSubject(pixels, width, height);
                }

                var matte = AiCutout.PredictMatte(pixels, width, height);
                return matte is null ? null : BackgroundRemover.RefineMatte(pixels, matte, width, height);
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Native libraries and the model can fail in many ways (missing DLL, bad model, out of memory); none may leave the tool stuck.
            if (generation == _bgGeneration)
            {
                SetViewerStatus(string.Format(Strings.Viewer_Status_AutoRunFailed, ex.Message));
            }

            return;
        }

        if (generation != _bgGeneration || !IsBackgroundRemoveTool || !ReferenceEquals(image, _editableImage))
        {
            return;
        }

        if (weights is null || MaskOps.Count(weights) == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_AutoFailed);
            return;
        }

        _bgWidth = width;
        _bgHeight = height;
        _bgPixels = pixels;
        _bgHint = new byte[weights.Length];
        for (var index = 0; index < weights.Length; index++)
        {
            _bgHint[index] = (byte)(weights[index] >= 128 ? 255 : 0);
        }

        _bgSubject = weights;
        _bgBase = weights;
        UpdateBackgroundPreview();
        SetViewerStatus(Strings.Viewer_Status_BackgroundRefineHint);
        UpdateEditButtons();
    }

    // The AI model is a one-time 170 MB download; ask first, then fetch it with progress in the status line.
    private async Task<bool> EnsureAiModelAsync()
    {
        if (AiCutout.IsModelAvailable())
        {
            return true;
        }

        var answer = System.Windows.MessageBox.Show(
            this,
            Strings.Viewer_AiModel_Prompt,
            Strings.Viewer_AiModel_PromptTitle,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        try
        {
            var progress = new Progress<double>(value =>
                SetViewerStatus(string.Format(Strings.Viewer_Status_AiModelDownloading, (int)Math.Round(value * 100))));
            await AiCutout.DownloadModelAsync(progress, CancellationToken.None);
            return AiCutout.IsModelAvailable();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException or UnauthorizedAccessException)
        {
            SetViewerStatus(string.Format(Strings.Viewer_Status_AiModelDownloadFailed, ex.Message));
            return false;
        }
    }

    private void OnBackgroundRemoveCancelClick(object sender, RoutedEventArgs e)
    {
        if (CancelBackgroundRemove())
        {
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
        }
    }

    private void OnImageMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsBackgroundRemoveTool || _editableImage is null || _bgSubject is null || _bgDragging)
        {
            return;
        }

        BeginBackgroundStroke(ClampToSurface(e.GetPosition(AnnotationOverlay)), remove: true);
        e.Handled = true;
    }

    private void OnImageMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_bgDragging)
        {
            EndBackgroundDrag();
            e.Handled = true;
        }
    }

    // Left button: the first drag is the loop; after that every drag is a keep stroke (Ctrl = remove stroke).
    private void BackgroundRemoveMouseDown(WpfPoint displayPoint)
    {
        if (_editableImage is null || _bgDragging)
        {
            return;
        }

        if (_bgSubject is not null)
        {
            BeginBackgroundStroke(displayPoint, remove: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            return;
        }

        if (_bgHint is not null || _bgBusy)
        {
            return; // GrabCut or an automatic run is still working.
        }

        _bgLasso.Clear();
        _bgLasso.Add(DisplayToPixel(displayPoint));
        _bgLassoPhase = true;
        _bgDragging = true;
        _bgLassoShape = new System.Windows.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(WpfColor.FromRgb(94, 234, 212)),
            StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            IsHitTestVisible = false
        };
        AnnotationOverlay.Children.Add(_bgLassoShape);
        UpdateBackgroundLassoShape();
        AnnotationOverlay.CaptureMouse();
        UpdateEditButtons();
    }

    private void BeginBackgroundStroke(WpfPoint displayPoint, bool remove)
    {
        _bgUndo.Add(CaptureBackgroundStrokes());
        _bgRedo.Clear();
        UpdateEditButtons();
        _bgKeep ??= new byte[_bgWidth * _bgHeight];
        _bgRemove ??= new byte[_bgWidth * _bgHeight];
        _bgStrokeRemove = remove;
        _bgDragging = true;
        _bgLastPixel = DisplayToPixel(displayPoint);
        StampBackgroundStroke(_bgLastPixel, _bgLastPixel);
        AnnotationOverlay.CaptureMouse();
    }

    private void BackgroundRemoveMouseMove(WpfPoint displayPoint)
    {
        var pixel = DisplayToPixel(displayPoint);
        if (_bgLassoPhase)
        {
            _bgLasso.Add(pixel);
            UpdateBackgroundLassoShape();
            return;
        }

        StampBackgroundStroke(_bgLastPixel, pixel);
        _bgLastPixel = pixel;
    }

    private void StampBackgroundStroke(WpfPoint from, WpfPoint to)
    {
        if (_bgKeep is null || _bgRemove is null)
        {
            return;
        }

        var overlayWidth = Math.Max(1, AnnotationOverlay.ActualWidth);
        var diameter = Math.Max(4, BackgroundBrushDisplayPixels * _bgWidth / overlayWidth);
        var target = _bgStrokeRemove ? _bgRemove : _bgKeep;
        var other = _bgStrokeRemove ? _bgKeep : _bgRemove;
        MaskOps.StampSegment(target, _bgWidth, _bgHeight, from, to, diameter, 255);
        MaskOps.StampSegment(other, _bgWidth, _bgHeight, from, to, diameter, 0);
        UpdateBackgroundPreview();
    }

    private void EndBackgroundDrag()
    {
        if (!_bgDragging)
        {
            return;
        }

        _bgDragging = false;
        AnnotationOverlay.ReleaseMouseCapture();
        if (!_bgLassoPhase)
        {
            _ = RunBackgroundRemovalAsync();
            return;
        }

        _bgLassoPhase = false;
        RemoveBackgroundLassoShape();
        if (_editableImage is null || _bgLasso.Count < 3 || BackgroundLassoTooSmall())
        {
            _bgLasso.Clear();
            SetViewerStatus(Strings.Viewer_Status_BackgroundLoopTooSmall);
            return;
        }

        _bgWidth = _editableImage.PixelWidth;
        _bgHeight = _editableImage.PixelHeight;
        _bgPixels = CopyBgra(_editableImage);
        _bgHint = new byte[_bgWidth * _bgHeight];
        MaskOps.FillPolygon(_bgHint, _bgWidth, _bgHeight, _bgLasso, 255);
        _bgLasso.Clear();
        _ = RunBackgroundRemovalAsync();
    }

    private bool BackgroundLassoTooSmall()
    {
        var minX = _bgLasso.Min(point => point.X);
        var maxX = _bgLasso.Max(point => point.X);
        var minY = _bgLasso.Min(point => point.Y);
        var maxY = _bgLasso.Max(point => point.Y);
        return maxX - minX < 8 || maxY - minY < 8;
    }

    private async Task RunBackgroundRemovalAsync()
    {
        if (_bgPixels is null || _bgHint is null)
        {
            return;
        }

        var generation = ++_bgGeneration;
        _bgPending = true;
        var pixels = _bgPixels;
        var hint = _bgHint;
        var keep = _bgKeep is null ? null : (byte[])_bgKeep.Clone();
        var remove = _bgRemove is null ? null : (byte[])_bgRemove.Clone();
        var width = _bgWidth;
        var height = _bgHeight;
        SetViewerStatus(Strings.Viewer_Status_BackgroundRemoving);
        byte[]? subject;
        try
        {
            subject = await Task.Run(() => BackgroundRemover.ExtractSubject(pixels, hint, width, height, keep, remove));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (generation == _bgGeneration)
            {
                _bgPending = false;
                SetViewerStatus(string.Format(Strings.Viewer_Status_AutoRunFailed, ex.Message));
            }

            return;
        }

        if (generation != _bgGeneration || !IsBackgroundRemoveTool)
        {
            return;
        }

        _bgPending = false;
        if (subject is null)
        {
            if (_bgSubject is null)
            {
                // Nothing usable yet: forget the loop so the user can draw a new one.
                _bgHint = null;
                _bgPixels = null;
            }

            SetViewerStatus(Strings.Viewer_Status_BackgroundRemoveFailed);
            return;
        }

        _bgSubject = subject;
        if (keep is null && remove is null)
        {
            _bgBase = subject;
        }

        UpdateBackgroundPreview();
        SetViewerStatus(Strings.Viewer_Status_BackgroundRefineHint);
        UpdateEditButtons();
    }

    // The result as a red tint over the removed background (premultiplied), drawn over the whole image.
    private void UpdateBackgroundPreview()
    {
        if (_editableImage is null || _bgWidth == 0)
        {
            return;
        }

        if (_bgPreviewBitmap is null || _bgPreviewBitmap.PixelWidth != _bgWidth || _bgPreviewBitmap.PixelHeight != _bgHeight)
        {
            _bgPreviewBitmap = new WriteableBitmap(_bgWidth, _bgHeight, 96, 96, PixelFormats.Pbgra32, null);
        }

        var width = _bgWidth;
        var height = _bgHeight;
        var buffer = new byte[width * height * 4];

        // Removed background = a transparency checkerboard (so a red subject never blends with the cover);
        // the cut line = a yellow line just inside the subject with a black line just outside it.
        var inside = _bgSubject is null ? null : new bool[width * height];
        if (inside is not null && _bgSubject is not null)
        {
            for (var index = 0; index < inside.Length; index++)
            {
                inside[index] = _bgSubject[index] >= 128;
            }
        }

        var reach = Math.Max(1, Math.Max(width, height) / 700);
        var cell = Math.Max(8, Math.Max(width, height) / 80);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                var offset = index * 4;
                if (_bgKeep is not null && _bgKeep[index] != 0)
                {
                    WritePremultiplied(buffer, offset, 60, 200, 80, 140); // keep stroke: green
                    continue;
                }

                if (_bgRemove is not null && _bgRemove[index] != 0)
                {
                    WritePremultiplied(buffer, offset, 40, 40, 240, 170); // remove stroke: red
                    continue;
                }

                if (inside is null || _bgSubject is null)
                {
                    continue;
                }

                var isInside = inside[index];
                if (HasOppositeNeighbour(inside, width, height, x, y, reach, isInside))
                {
                    if (isInside)
                    {
                        WritePremultiplied(buffer, offset, 0, 230, 255, 255); // yellow, inside the cut
                    }
                    else
                    {
                        WritePremultiplied(buffer, offset, 0, 0, 0, 255); // black, outside the cut
                    }

                    continue;
                }

                var backgroundWeight = 255 - _bgSubject[index];
                if (backgroundWeight == 0)
                {
                    continue;
                }

                var light = ((x / cell) + (y / cell)) % 2 == 0;
                var grey = light ? 238 : 190;
                WritePremultiplied(buffer, offset, grey, grey, grey, backgroundWeight * 235 / 255);
            }
        }

        _bgPreviewBitmap.WritePixels(new Int32Rect(0, 0, _bgWidth, _bgHeight), buffer, _bgWidth * 4, 0);
        if (_bgPreviewElement is null)
        {
            RefreshBackgroundRemoveVisuals();
        }
    }

    // True when a pixel on the other side of the cut lies within `reach` pixels (left, right, up or down).
    private static bool HasOppositeNeighbour(bool[] inside, int width, int height, int x, int y, int reach, bool isInside)
    {
        return (x - reach >= 0 && inside[y * width + x - reach] != isInside)
            || (x + reach < width && inside[y * width + x + reach] != isInside)
            || (y - reach >= 0 && inside[(y - reach) * width + x] != isInside)
            || (y + reach < height && inside[(y + reach) * width + x] != isInside);
    }

    private static void WritePremultiplied(byte[] buffer, int offset, int blue, int green, int red, int alpha)
    {
        buffer[offset] = (byte)(blue * alpha / 255);
        buffer[offset + 1] = (byte)(green * alpha / 255);
        buffer[offset + 2] = (byte)(red * alpha / 255);
        buffer[offset + 3] = (byte)alpha;
    }

    // The overlay children are rebuilt on every zoom/resize, so the preview image and the loop outline are re-added here.
    private void RefreshBackgroundRemoveVisuals()
    {
        if (_bgPreviewElement is not null)
        {
            AnnotationOverlay.Children.Remove(_bgPreviewElement);
            _bgPreviewElement = null;
        }

        if (_bgLassoShape is not null)
        {
            AnnotationOverlay.Children.Remove(_bgLassoShape);
            AnnotationOverlay.Children.Add(_bgLassoShape);
        }

        if (!IsBackgroundRemoveTool || _editableImage is null || _bgPreviewBitmap is null)
        {
            return;
        }

        var rect = PixelToDisplayRect(new Rect(0, 0, _bgWidth, _bgHeight));
        _bgPreviewElement = new System.Windows.Controls.Image
        {
            Source = _bgPreviewBitmap,
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_bgPreviewElement, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(_bgPreviewElement, rect.Left);
        Canvas.SetTop(_bgPreviewElement, rect.Top);
        AnnotationOverlay.Children.Add(_bgPreviewElement);
    }

    private void UpdateBackgroundLassoShape()
    {
        if (_bgLassoShape is not null)
        {
            _bgLassoShape.Points = new PointCollection(_bgLasso.Select(PixelToDisplayPoint));
        }
    }

    private void RemoveBackgroundLassoShape()
    {
        if (_bgLassoShape is not null)
        {
            AnnotationOverlay.Children.Remove(_bgLassoShape);
            _bgLassoShape = null;
        }
    }

    // Enter: the removed background becomes transparent (one undo step).
    private void ApplyBackgroundRemoval()
    {
        if (_editableImage is null || _bgSubject is null || _bgPending)
        {
            return;
        }

        if (_editableImage.PixelWidth != _bgWidth || _editableImage.PixelHeight != _bgHeight)
        {
            ResetBackgroundRemove();
            return;
        }

        var weights = new byte[_bgSubject.Length];
        for (var index = 0; index < weights.Length; index++)
        {
            weights[index] = (byte)(255 - _bgSubject[index]);
        }

        var pixels = CopyBgra(_editableImage);
        // Fringe pixels keep the old background colour; pull it towards the subject's own colour before they turn see-through.
        GuidedFilter.Decontaminate(pixels, _bgSubject, _bgWidth, _bgHeight, Math.Max(3, Math.Max(_bgWidth, _bgHeight) / 300));
        MaskExport.MakeTransparent(pixels, weights);
        var bitmap = BitmapSource.Create(_bgWidth, _bgHeight, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, pixels, _bgWidth * 4);
        ResetBackgroundRemove();
        PushUndoSnapshot();
        SetEditableImage(bitmap, Strings.Viewer_Status_BackgroundRemoved);
        // Mosaic objects show a patch cut from the old pixels; cut them again from the changed image.
        foreach (var mosaic in _annotations.Where(annotation => annotation.Kind == ViewerAnnotationKind.Mosaic))
        {
            RefreshAnnotationVisual(mosaic);
        }
    }

    // Esc / Cancel / leaving the tool: drops the loop, the strokes and the preview. True when something was active.
    private bool CancelBackgroundRemove()
    {
        if (!BackgroundRemoveActive && !_bgDragging)
        {
            return false;
        }

        ResetBackgroundRemove();
        return true;
    }

    private void ResetBackgroundRemove()
    {
        _bgGeneration++;
        _bgBusy = false;
        if (_bgDragging)
        {
            AnnotationOverlay.ReleaseMouseCapture();
        }

        _bgDragging = false;
        _bgLassoPhase = false;
        _bgLasso.Clear();
        RemoveBackgroundLassoShape();
        _bgPixels = null;
        _bgHint = null;
        _bgKeep = null;
        _bgRemove = null;
        _bgSubject = null;
        _bgPending = false;
        _bgBase = null;
        _bgUndo.Clear();
        _bgRedo.Clear();
        _bgPreviewBitmap = null;
        if (_bgPreviewElement is not null)
        {
            AnnotationOverlay.Children.Remove(_bgPreviewElement);
            _bgPreviewElement = null;
        }

        UpdateEditButtons();
    }

    // ---- undo / redo inside the tool: one step per keep/remove stroke; undoing past the first stroke drops the whole preview ----

    private bool BackgroundCanUndo => IsBackgroundRemoveTool && BackgroundRemoveActive;

    private bool BackgroundCanRedo => IsBackgroundRemoveTool && _bgRedo.Count > 0;

    private (byte[]? Keep, byte[]? Remove) CaptureBackgroundStrokes() =>
        (_bgKeep is null ? null : (byte[])_bgKeep.Clone(), _bgRemove is null ? null : (byte[])_bgRemove.Clone());

    private bool TryUndoBackgroundRemove()
    {
        if (!BackgroundCanUndo)
        {
            return false;
        }

        if (_bgDragging && !_bgLassoPhase && _bgUndo.Count > 0)
        {
            // Mid-stroke: drop just this stroke, keep the preview.
            _bgDragging = false;
            AnnotationOverlay.ReleaseMouseCapture();
            RestoreBackgroundStrokes(_bgUndo[^1]);
            _bgUndo.RemoveAt(_bgUndo.Count - 1);
            UpdateEditButtons();
            return true;
        }

        if (_bgBusy || _bgDragging || _bgUndo.Count == 0)
        {
            ResetBackgroundRemove();
            SetViewerStatus(Strings.Viewer_Status_BackgroundCancelled);
            return true;
        }

        _bgRedo.Add(CaptureBackgroundStrokes());
        RestoreBackgroundStrokes(_bgUndo[^1]);
        _bgUndo.RemoveAt(_bgUndo.Count - 1);
        UpdateEditButtons();
        return true;
    }

    private bool TryRedoBackgroundRemove()
    {
        if (!BackgroundCanRedo)
        {
            return false;
        }

        _bgUndo.Add(CaptureBackgroundStrokes());
        RestoreBackgroundStrokes(_bgRedo[^1]);
        _bgRedo.RemoveAt(_bgRedo.Count - 1);
        UpdateEditButtons();
        return true;
    }

    private void RestoreBackgroundStrokes((byte[]? Keep, byte[]? Remove) strokes)
    {
        _bgKeep = strokes.Keep;
        _bgRemove = strokes.Remove;
        if (strokes.Keep is null && strokes.Remove is null && _bgBase is not null)
        {
            // Back to the state before any stroke: show the first result again without recomputing it.
            _bgGeneration++;
            _bgPending = false;
            _bgSubject = _bgBase;
            UpdateBackgroundPreview();
            SetViewerStatus(Strings.Viewer_Status_BackgroundRefineHint);
            return;
        }

        UpdateBackgroundPreview();
        _ = RunBackgroundRemovalAsync();
    }
}
