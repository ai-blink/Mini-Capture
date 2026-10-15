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
    private void OnImageMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editableImage is null)
        {
            return;
        }

        // 텍스트 상자 바깥을 누르면 편집을 끝낸다(상자 안 클릭은 TextBox가 처리해 여기로 오지 않는다).
        // 텍스트 도구에서는 이 클릭이 편집 종료만 하고 새 상자를 만들지 않는다.
        var endedTextEditing = IsEditingAnnotationText();
        EndAnnotationTextEditing();
        var position = ClampToSurface(e.GetPosition(AnnotationOverlay));
        if (_editTool == ViewerEditTool.Pan || _spacePanActive)
        {
            _isPanning = true;
            _panStartPoint = e.GetPosition(ImageScrollViewer);
            _panStartHorizontalOffset = ImageScrollViewer.HorizontalOffset;
            _panStartVerticalOffset = ImageScrollViewer.VerticalOffset;
            AnnotationOverlay.CaptureMouse();
            AnnotationOverlay.Cursor = WpfCursors.SizeAll;
            e.Handled = true;
            return;
        }

        if (_editTool is ViewerEditTool.ZoomIn or ViewerEditTool.ZoomOut)
        {
            BeginZoomDrag(position);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Filter)
        {
            e.Handled = true; // the filter tool has no mouse action on the picture
            return;
        }

        if (_editTool == ViewerEditTool.PixelPen)
        {
            BeginPixelStroke(position);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Select)
        {
            SelectAnnotation(null);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.PixelSelect)
        {
            if (_pixelPick == PixelPick.Wand)
            {
                ApplyPixelWand(position);
                e.Handled = true;
                return;
            }

            if (_pixelPick == PixelPick.Quick)
            {
                BeginPixelQuick(position);
                e.Handled = true;
                return;
            }

            // Pressing inside the region moves it, but only when the buttons say "new"; Add / Subtract / Intersect always draw.
            if (_pixelCombine == MaskCombine.Replace && _pixelSelection is { } selection && ContainsPixel(selection, DisplayToPixel(position)))
            {
                _isMovingPixelSelection = true;
                _drawStartPoint = position;
                _pixelSelectionStartRect = selection;
                AnnotationOverlay.CaptureMouse();
                AnnotationOverlay.Cursor = WpfCursors.SizeAll;
                e.Handled = true;
                return;
            }

            _isDrawing = true;
            _drawStartPoint = position;
            _previewShape = CreatePixelSelectionPreview();
            AnnotationOverlay.Children.Add(_previewShape);
            UpdatePreviewShape(position);
            AnnotationOverlay.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Line)
        {
            HandleLineClick(position, e.ClickCount);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.SeedFill)
        {
            ApplySeedFill(position);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.BackgroundRemove)
        {
            BackgroundRemoveMouseDown(position);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Mask)
        {
            HandleMaskMouseDown(position, e.ClickCount);
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Pen)
        {
            _isDrawing = true;
            _penPoints.Clear();
            _penPoints.Add(position);
            _previewShape = CreatePenPreviewPath();
            AnnotationOverlay.Children.Add(_previewShape);
            AnnotationOverlay.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Text)
        {
            if (!endedTextEditing)
            {
                AddTextAnnotation(position);
            }

            e.Handled = true;
            return;
        }

        _isDrawing = true;
        _drawStartPoint = position;
        _previewShape = CreatePreviewShape();
        AnnotationOverlay.Children.Add(_previewShape);
        UpdatePreviewShape(position);
        AnnotationOverlay.CaptureMouse();
        e.Handled = true;
    }

    private void OnImageMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (TryUpdateCropDrag(e))
        {
            e.Handled = true;
            return;
        }

        if (_isPanning)
        {
            var current = e.GetPosition(ImageScrollViewer);
            ImageScrollViewer.ScrollToHorizontalOffset(_panStartHorizontalOffset - (current.X - _panStartPoint.X));
            ImageScrollViewer.ScrollToVerticalOffset(_panStartVerticalOffset - (current.Y - _panStartPoint.Y));
            e.Handled = true;
            return;
        }

        if (_isPixelStroke)
        {
            UpdatePixelStroke(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isZoomDragging)
        {
            UpdateZoomDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isDraggingControlPoint)
        {
            UpdateControlPointDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isMovingAnnotation || _isResizingAnnotation)
        {
            UpdateSelectedAnnotationDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isMovingPixelSelection)
        {
            UpdatePixelSelectionDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Line)
        {
            // 점을 찍기 전에도 커서가 붙을 연결점을 보여 준다. 찍는 중이면 고무줄 선분 끝도 연결점으로 끌어당긴다.
            var linePosition = ClampToSurface(e.GetPosition(AnnotationOverlay));
            var snap = FindLineSnapSite(DisplayToPixel(linePosition));
            UpdateLineSnapMarker(snap);
            if (_linePoints.Count > 0)
            {
                UpdateLinePreview(snap is { } site ? PixelToDisplayPoint(site.Point) : linePosition);
            }

            return;
        }

        if (_editTool == ViewerEditTool.SeedFill)
        {
            ScheduleSeedPreview(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            return;
        }

        if (_bgDragging)
        {
            BackgroundRemoveMouseMove(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isMaskPainting)
        {
            ContinueMaskPaint(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_isMaskShapeDragging)
        {
            UpdateMaskShape(DisplayToPixel(ClampToSurface(e.GetPosition(AnnotationOverlay))));
            e.Handled = true;
            return;
        }

        if (_isPixelQuickDragging)
        {
            ContinuePixelQuick(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.Mask)
        {
            if (_maskTool == MaskSubTool.Region && _maskRegionPoints.Count > 0)
            {
                UpdateMaskRegionPreview(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            }

            return;
        }

        if (!_isDrawing)
        {
            UpdateHoverCursor(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            return;
        }

        var point = ClampToSurface(e.GetPosition(AnnotationOverlay));
        if (_editTool == ViewerEditTool.Pen)
        {
            _penPoints.Add(point);
            UpdatePenPreviewPath();
        }
        else
        {
            UpdatePreviewShape(point);
        }

        e.Handled = true;
    }

    // 화면 기준 이 크기보다 작게 움직였으면 드래그가 아니라 클릭으로 본다(손떨림으로 작은 객체가 생기는 것 방지).
    private const double ClickGestureDisplayPixels = 4;

    internal static bool IsClickGesture(WpfRect displayExtent) =>
        displayExtent.Width < ClickGestureDisplayPixels && displayExtent.Height < ClickGestureDisplayPixels;

    private void SelectByClick(EditableAnnotation? annotation)
    {
        SelectAnnotation(annotation);
        SetViewerStatus(annotation is null
            ? Strings.Viewer_Status_SelectionClearedDrawHint
            : Strings.Viewer_Status_SelectedDrawHint);
    }

    // 픽셀 영역 도구에서 영역 안에 올리면 이동 커서를 보여 준다. 객체 위 이동 커서는 요소 Cursor가 맡는다.
    private void UpdateHoverCursor(WpfPoint displayPoint)
    {
        if (_editTool != ViewerEditTool.PixelSelect || _spacePanActive)
        {
            return;
        }

        AnnotationOverlay.Cursor = _pixelSelection is { } selection && ContainsPixel(selection, DisplayToPixel(displayPoint))
            ? WpfCursors.SizeAll
            : WpfCursors.Cross;
    }

    private void OnImageMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // 누른 객체 기억은 이번 누름 한 번에만 유효하다(팬·이동 등 다른 경로로 끝나도 비운다).
        var pressedAnnotation = _pressedAnnotation;
        _pressedAnnotation = null;
        if (TryEndCropDrag())
        {
            e.Handled = true;
            return;
        }

        if (_bgDragging)
        {
            EndBackgroundDrag();
            e.Handled = true;
            return;
        }

        if (_isMaskPainting)
        {
            EndMaskPaint();
            e.Handled = true;
            return;
        }

        if (_isMaskShapeDragging)
        {
            EndMaskShape(commit: true);
            e.Handled = true;
            return;
        }

        if (_isPixelQuickDragging)
        {
            EndPixelQuick();
            e.Handled = true;
            return;
        }

        if (_isPixelStroke)
        {
            EndPixelStroke();
            e.Handled = true;
            return;
        }

        if (_isZoomDragging)
        {
            EndZoomDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)), e.GetPosition(ImageScrollViewer));
            e.Handled = true;
            return;
        }

        if (_isPanning)
        {
            _isPanning = false;
            AnnotationOverlay.ReleaseMouseCapture();
            AnnotationOverlay.Cursor = GetToolCursor();
            ScheduleCurrentImageViewStateSave();
            e.Handled = true;
            return;
        }

        if (_isDraggingControlPoint)
        {
            EndControlPointDrag();
            e.Handled = true;
            return;
        }

        if (_isMovingAnnotation || _isResizingAnnotation)
        {
            EndAnnotationDrag();
            e.Handled = true;
            return;
        }

        if (_isMovingPixelSelection)
        {
            _isMovingPixelSelection = false;
            if (_pixelSelection is { } movedTo)
            {
                ShiftPixelSelectionMask(_pixelSelectionStartRect, movedTo);
            }

            AnnotationOverlay.ReleaseMouseCapture();
            UpdateHoverCursor(ClampToSurface(e.GetPosition(AnnotationOverlay)));
            if (_pixelSelection is { } moved)
            {
                SetViewerStatus(string.Format(Strings.Viewer_Status_PixelRegion, moved.Width, moved.Height, moved.X, moved.Y));
            }

            e.Handled = true;
            return;
        }

        if (!_isDrawing)
        {
            return;
        }

        var endPoint = ClampToSurface(e.GetPosition(AnnotationOverlay));
        if (_editTool == ViewerEditTool.Pen)
        {
            _penPoints.Add(endPoint);
            RemovePreviewShape();
            if (IsClickGesture(GetPixelPointsBounds(_penPoints)))
            {
                SelectByClick(pressedAnnotation);
            }
            else
            {
                AddPenAnnotation(_penPoints);
            }

            _penPoints.Clear();
            _isDrawing = false;
            AnnotationOverlay.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        var rect = GetPixelRect(_drawStartPoint, endPoint);
        RemovePreviewShape();

        // 그리기 도구에서 짧은 클릭은 새로 만들지 않고, 누른 객체를 선택(빈 곳이면 해제)한다. 끌어야 새로 그린다.
        if (_editTool != ViewerEditTool.PixelSelect && IsClickGesture(new WpfRect(_drawStartPoint, endPoint)))
        {
            SelectByClick(pressedAnnotation);
            _isDrawing = false;
            AnnotationOverlay.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        if (_editTool == ViewerEditTool.PixelSelect)
        {
            CommitPixelSelectionDrag(rect);
            _isDrawing = false;
            AnnotationOverlay.ReleaseMouseCapture();
            RenderAnnotations();
            UpdateToolContext();
            SetViewerStatus(_pixelSelection is null
                ? Strings.Viewer_Status_PixelRegionCleared
                : string.Format(Strings.Viewer_Status_PixelRegionHint, _pixelSelection!.Value.Width, _pixelSelection.Value.Height));
            e.Handled = true;
            return;
        }

        if (rect.Width >= 2 && rect.Height >= 2)
        {
            if (_editTool == ViewerEditTool.Mosaic)
            {
                AddMosaicAnnotation(rect);
            }
            else if (_editTool == ViewerEditTool.Arrow)
            {
                AddArrowAnnotation(_drawStartPoint, endPoint);
            }
            else
            {
                AddShapeAnnotation(rect, _editTool == ViewerEditTool.Ellipse);
            }
        }

        _isDrawing = false;
        AnnotationOverlay.ReleaseMouseCapture();
        e.Handled = true;
    }
}
