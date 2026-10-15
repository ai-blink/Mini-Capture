using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;
using WpfBinding = System.Windows.Data.Binding;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfClipboard = System.Windows.Clipboard;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfEllipse = System.Windows.Shapes.Ellipse;
using WpfFlowDirection = System.Windows.FlowDirection;
using WpfPath = System.Windows.Shapes.Path;
using WpfPen = System.Windows.Media.Pen;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfShape = System.Windows.Shapes.Shape;
using MiniCapture.Resources;

namespace MiniCapture;

public partial class ViewerWindow
{
    // 동작 1회 = 스냅샷 1개: 상태를 바꾸기 직전에 부른다. coalesceKey가 직전 기록과 같으면 같은 동작의 연속으로 보고 건너뛴다.
    private void PushUndoSnapshot(object? coalesceKey = null)
    {
        // A floating overlay piece is merged first (its own undo step) so the edit that follows works on the merged image.
        if (_pieceActive && !_pieceApplying)
        {
            ApplyPiece();
        }

        if (coalesceKey is not null && Equals(coalesceKey, _undoCoalesceKey))
        {
            return;
        }

        if (CaptureEditSnapshot() is { } snapshot)
        {
            RecordUndo(snapshot, coalesceKey);
        }
    }

    private void RecordUndo(EditSnapshot before, object? coalesceKey = null)
    {
        _editHistory.Push(before);
        _undoCoalesceKey = coalesceKey;
        UpdateEditButtons();
    }

    private EditSnapshot? CaptureEditSnapshot() =>
        _editableImage is null
            ? null
            : new EditSnapshot(_editableImage, _annotations.Select(annotation => annotation.Clone()).ToArray(), _layers);

    private void UndoEdit()
    {
        if (TryCancelPieceForHistory())
        {
            return;
        }

        // While the Mask tool is active the mask has its own history; undo it before touching the image or annotations.
        if (TryUndoMask() || TryUndoBackgroundRemove() || TryUndoFilter() || TryStepPixelSelectionHistory(undo: true))
        {
            return;
        }

        FinishAnnotationGesture();
        if (CaptureEditSnapshot() is { } current && _editHistory.TryUndo(current, out var previous))
        {
            RestoreEditSnapshot(previous, Strings.Viewer_Status_Undone);
        }
    }

    private void RedoEdit()
    {
        if (TryCancelPieceForHistory())
        {
            return;
        }

        if (TryRedoMask() || TryRedoBackgroundRemove() || TryStepPixelSelectionHistory(undo: false))
        {
            return;
        }

        FinishAnnotationGesture();
        if (CaptureEditSnapshot() is { } current && _editHistory.TryRedo(current, out var next))
        {
            RestoreEditSnapshot(next, Strings.Viewer_Status_Redone);
        }
    }

    // 진행 중인 이동·크기 변경·텍스트 입력은 먼저 한 동작으로 확정해, 되돌리기가 그 동작부터 되돌리게 한다.
    private void FinishAnnotationGesture()
    {
        if (_isMovingAnnotation || _isResizingAnnotation)
        {
            EndAnnotationDrag();
        }

        if (_isDraggingControlPoint)
        {
            EndControlPointDrag();
        }

        EndAnnotationTextEditing();
    }

    private void RestoreEditSnapshot(EditSnapshot snapshot, string status)
    {
        _undoCoalesceKey = null;
        _pressedAnnotation = null;
        // 점을 찍던 중이면 그 선은 버린다: 복원된 도형과 임시 연결점이 어긋나기 때문이다.
        CancelLineDrawing();
        _annotations.Clear();
        // 스냅샷은 히스토리에 남아 다시 쓰이므로 복원본은 새로 복제한다.
        _annotations.AddRange(snapshot.Annotations.Select(annotation => annotation.Clone()));
        _selectedAnnotation = null;
        _layers = snapshot.Layers;
        if (!ReferenceEquals(snapshot.Image, _editableImage))
        {
            SetEditableImage(snapshot.Image, status);
        }

        if (_selectedLayerId is { } selectedLayer && _layers.All(layer => layer.Id != selectedLayer))
        {
            _selectedLayerId = null;
        }

        RefreshLayers();
        RenderAnnotations();
        SelectAnnotation(null);
        MarkAnnotationChanged(status);
    }

    private void ClearEditHistory()
    {
        _editHistory.Clear();
        _undoCoalesceKey = null;
        _dragStartSnapshot = null;
        ClearPixelSelectionHistory();
        UpdateEditButtons();
    }

    private void RotateImage(double angle)
    {
        if (_editableImage is null)
        {
            return;
        }

        PushUndoSnapshot();
        CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeRotate);
        var source = ConvertToPbgra32(_editableImage);
        var transformed = new TransformedBitmap(source, new RotateTransform(angle));
        transformed.Freeze();
        SetEditableImage(transformed, angle < 0 ? Strings.Viewer_Status_RotatedLeft : Strings.Viewer_Status_RotatedRight);
    }

    private void ResetCropControls()
    {
        _isUpdatingCropControls = true;
        try
        {
            CropLeftSlider.Value = 0;
            CropRightSlider.Value = 0;
            CropTopSlider.Value = 0;
            CropBottomSlider.Value = 0;
        }
        finally
        {
            _isUpdatingCropControls = false;
        }

        SynchronizeCropControls();
    }

    private void SynchronizeCropControls()
    {
        if (_editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        _isUpdatingCropControls = true;
        try
        {
            var left = Math.Clamp((int)Math.Round(CropLeftSlider.Value), 0, Math.Max(0, width - 1));
            var right = Math.Clamp((int)Math.Round(CropRightSlider.Value), 0, Math.Max(0, width - left - 1));
            var top = Math.Clamp((int)Math.Round(CropTopSlider.Value), 0, Math.Max(0, height - 1));
            var bottom = Math.Clamp((int)Math.Round(CropBottomSlider.Value), 0, Math.Max(0, height - top - 1));

            CropLeftSlider.Maximum = Math.Max(0, width - right - 1);
            CropRightSlider.Maximum = Math.Max(0, width - left - 1);
            CropTopSlider.Maximum = Math.Max(0, height - bottom - 1);
            CropBottomSlider.Maximum = Math.Max(0, height - top - 1);
            CropLeftSlider.Value = Math.Min(left, CropLeftSlider.Maximum);
            CropRightSlider.Value = Math.Min(right, CropRightSlider.Maximum);
            CropTopSlider.Value = Math.Min(top, CropTopSlider.Maximum);
            CropBottomSlider.Value = Math.Min(bottom, CropBottomSlider.Maximum);
            CropLeftText.Text = ((int)Math.Round(CropLeftSlider.Value)).ToString(CultureInfo.CurrentCulture);
            CropRightText.Text = ((int)Math.Round(CropRightSlider.Value)).ToString(CultureInfo.CurrentCulture);
            CropTopText.Text = ((int)Math.Round(CropTopSlider.Value)).ToString(CultureInfo.CurrentCulture);
            CropBottomText.Text = ((int)Math.Round(CropBottomSlider.Value)).ToString(CultureInfo.CurrentCulture);
        }
        finally
        {
            _isUpdatingCropControls = false;
        }
    }

    private void ApplyCropTextValue(System.Windows.Controls.TextBox? textBox)
    {
        if (!_isCropMode || textBox?.Tag is not string side)
        {
            return;
        }

        if (!int.TryParse(textBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value) || value < 0)
        {
            SynchronizeCropControls();
            SetViewerStatus(Strings.Viewer_Status_CropValueInvalid);
            return;
        }

        var slider = side switch
        {
            "Left" => CropLeftSlider,
            "Right" => CropRightSlider,
            "Top" => CropTopSlider,
            "Bottom" => CropBottomSlider,
            _ => null
        };
        if (slider is null)
        {
            return;
        }

        slider.Value = Math.Clamp(value, slider.Minimum, slider.Maximum);
        SynchronizeCropControls();
        RenderAnnotations();
    }

    private Int32Rect GetCropPixelRect()
    {
        if (_editableImage is null)
        {
            return new Int32Rect();
        }

        return CalculateCropRectangle(
            _editableImage.PixelWidth,
            _editableImage.PixelHeight,
            (int)Math.Round(CropLeftSlider.Value),
            (int)Math.Round(CropRightSlider.Value),
            (int)Math.Round(CropTopSlider.Value),
            (int)Math.Round(CropBottomSlider.Value));
    }

    internal static Int32Rect CalculateCropRectangle(int width, int height, int left, int right, int top, int bottom)
    {
        if (width < 1 || height < 1)
        {
            return new Int32Rect();
        }

        left = Math.Clamp(left, 0, width - 1);
        right = Math.Clamp(right, 0, width - left - 1);
        top = Math.Clamp(top, 0, height - 1);
        bottom = Math.Clamp(bottom, 0, height - top - 1);
        return new Int32Rect(left, top, width - left - right, height - top - bottom);
    }

    private void ApplyCrop()
    {
        if (_editableImage is null)
        {
            return;
        }

        var crop = GetCropPixelRect();
        if (crop.Width == _editableImage.PixelWidth && crop.Height == _editableImage.PixelHeight)
        {
            CloseCropMode();
            SetViewerStatus(Strings.Viewer_Status_CropNoChange);
            return;
        }

        PushUndoSnapshot();
        CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeCrop);
        var cropped = new CroppedBitmap(ConvertToPbgra32(_editableImage), crop);
        cropped.Freeze();
        _pixelSelection = null;
        CloseCropMode();
        SetEditableImage(cropped, string.Format(Strings.Viewer_Status_Cropped, crop.Width, crop.Height));
    }

    private void CloseCropMode()
    {
        _isCropMode = false;
        CropPanel.Visibility = Visibility.Collapsed;
        UpdateToolButtons();
        RenderAnnotations();
    }
}
