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
    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        UndoEdit();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        RedoEdit();
    }

    private void OnDeleteAnnotationClick(object sender, RoutedEventArgs e)
    {
        DeleteSelectedAnnotation();
    }

    private void OnRotateLeftClick(object sender, RoutedEventArgs e)
    {
        RotateImage(-90);
    }

    private void OnRotateRightClick(object sender, RoutedEventArgs e)
    {
        RotateImage(90);
    }

    private void OnStrokeSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _strokeThickness = Math.Max(1, e.NewValue);
        if (StrokeText is not null)
        {
            StrokeText.Text = $"{_strokeThickness:0}px";
        }
    }

    private void OnMosaicSizeSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _mosaicBlockSize = Math.Clamp((int)Math.Round(e.NewValue), 6, 64);
        if (MosaicSizeText is not null)
        {
            MosaicSizeText.Text = $"{_mosaicBlockSize}px";
        }

        if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Mosaic } mosaic &&
            mosaic.MosaicBlockSize != _mosaicBlockSize)
        {
            // 슬라이더를 끄는 동안 쏟아지는 값 변경은 한 동작으로 묶는다.
            PushUndoSnapshot((mosaic, nameof(EditableAnnotation.MosaicBlockSize)));
            mosaic.MosaicBlockSize = _mosaicBlockSize;
            RefreshAnnotationVisual(mosaic);
            MarkAnnotationChanged(string.Format(Strings.Viewer_Status_MosaicSizeChanged, _mosaicBlockSize));
        }
    }

    private void OnMosaicTypeButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } ||
            !Enum.TryParse<ViewerMosaicType>(tag, out var mosaicType))
        {
            return;
        }

        _mosaicType = mosaicType;
        if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Mosaic } mosaic &&
            mosaic.MosaicType != _mosaicType)
        {
            PushUndoSnapshot();
            mosaic.MosaicType = _mosaicType;
            RefreshAnnotationVisual(mosaic);
            MarkAnnotationChanged(_mosaicType == ViewerMosaicType.Blur ? Strings.Viewer_Status_ChangedToBlur : Strings.Viewer_Status_ChangedToBlock);
        }

        UpdateToolContext();
    }

    private void OnToolButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } ||
            !Enum.TryParse<ViewerEditTool>(tag, out var tool))
        {
            return;
        }

        SetEditTool(tool);
    }

    // 그리기 도구의 드래그는 항상 새 객체를 만들고, 본문 드래그 이동은 객체 선택 도구에서만 한다.
    // 도구를 바꾸면(객체 선택으로 가는 경우 제외) 객체 선택을 푼다. 버튼·단축키가 모두 이 경로를 쓴다.
    private void SetEditTool(ViewerEditTool tool)
    {
        if (!_advancedMode && IsAdvancedOnlyTool(tool))
        {
            return;
        }

        if (_isCropMode)
        {
            CloseCropMode();
        }

        if (tool != ViewerEditTool.Line)
        {
            // 점을 찍던 중 다른 도구로 가면 2점 이상은 열린 선으로 확정하고, 1점은 버린다.
            FinishLine(closed: false);
            RemoveLineSnapMarker();
        }

        EndMaskPaint();
        CancelMaskRegion();
        _editTool = tool;
        RefreshMaskVisuals();
        if (tool != ViewerEditTool.SeedFill)
        {
            ClearSeedPreview();
        }

        if (tool != ViewerEditTool.Select)
        {
            SelectAnnotation(null);
        }

        UpdateToolButtons();
        var moveHint = Strings.Viewer_Hint_Move;
        SetViewerStatus(tool switch
        {
            ViewerEditTool.Pan => Strings.Viewer_ToolHint_Pan,
            ViewerEditTool.Select => Strings.Viewer_ToolHint_Select,
            ViewerEditTool.PixelSelect => Strings.Viewer_ToolHint_PixelSelect,
            ViewerEditTool.Rectangle => Strings.Viewer_ToolHint_Rectangle + moveHint,
            ViewerEditTool.Ellipse => Strings.Viewer_ToolHint_Ellipse + moveHint,
            ViewerEditTool.Mosaic => Strings.Viewer_ToolHint_Mosaic + moveHint,
            ViewerEditTool.Pen => Strings.Viewer_ToolHint_Pen + moveHint,
            ViewerEditTool.Arrow => Strings.Viewer_ToolHint_Arrow + moveHint,
            ViewerEditTool.Line => Strings.Viewer_ToolHint_Line,
            ViewerEditTool.SeedFill => Strings.Viewer_ToolHint_SeedFill,
            ViewerEditTool.Mask => Strings.Viewer_ToolHint_Mask,
            ViewerEditTool.ZoomIn => Strings.Viewer_ToolHint_ZoomIn,
            ViewerEditTool.ZoomOut => Strings.Viewer_ToolHint_ZoomOut,
            ViewerEditTool.PixelPen => Strings.Viewer_ToolHint_PixelPen,
            _ => Strings.Viewer_ToolHint_Text + moveHint
        });
    }

    // 점을 이 거리(화면 px) 안에서 시작점 가까이 찍으면 도형을 닫는다.
    private const double LineCloseDisplayPixels = 9;

    // 꺾은선: 클릭마다 점을 찍는다. 더블클릭·Enter = 열린 선 확정, 시작점 클릭 = 닫은 도형 확정, Esc = 취소, Backspace = 마지막 점 취소.
    // 점 근처(화면 px)에 도형 연결점이 있으면 그 점에 붙는다(위치도 연결점으로 옮긴다).
    private const double LineSnapDisplayPixels = 16;

    private (WpfPoint Point, LineAnchor Anchor)? FindLineSnapSite(WpfPoint pixel)
    {
        if (_editableImage is null)
        {
            return null;
        }

        var scale = Math.Max(1e-6, AnnotationOverlay.ActualWidth / Math.Max(1, _editableImage.PixelWidth));
        var shapes = _annotations
            .Where(annotation => annotation.Kind is ViewerAnnotationKind.Rectangle or ViewerAnnotationKind.Ellipse or ViewerAnnotationKind.Text)
            .Select(annotation => (annotation.Id, annotation.PixelBounds));
        return LineConnectors.NearestSite(shapes, pixel, LineSnapDisplayPixels / scale);
    }

    private void UpdateLineSnapMarker((WpfPoint Point, LineAnchor Anchor)? snap)
    {
        if (snap is null)
        {
            RemoveLineSnapMarker();
            return;
        }

        if (_lineSnapMarker is null)
        {
            _lineSnapMarker = new WpfEllipse
            {
                Width = 14,
                Height = 14,
                Fill = new SolidColorBrush(WpfColor.FromArgb(70, 249, 115, 22)),
                Stroke = new SolidColorBrush(WpfColor.FromRgb(249, 115, 22)),
                StrokeThickness = 2,
                IsHitTestVisible = false
            };
            AnnotationOverlay.Children.Add(_lineSnapMarker);
        }

        var center = PixelToDisplayPoint(snap.Value.Point);
        Canvas.SetLeft(_lineSnapMarker, center.X - 7);
        Canvas.SetTop(_lineSnapMarker, center.Y - 7);
    }

    private void RemoveLineSnapMarker()
    {
        if (_lineSnapMarker is not null)
        {
            AnnotationOverlay.Children.Remove(_lineSnapMarker);
            _lineSnapMarker = null;
        }
    }

    private void HandleLineClick(WpfPoint displayPosition, int clickCount)
    {
        var pixel = DisplayToPixel(displayPosition);
        var snap = FindLineSnapSite(pixel);
        if (_linePoints.Count == 0)
        {
            if (clickCount >= 2)
            {
                return;
            }

            _linePoints.Add(snap?.Point ?? pixel);
            _linePointAnchors.Add(snap?.Anchor);
            _previewShape = CreateLinePreviewPath();
            AnnotationOverlay.Children.Add(_previewShape);
            UpdateLinePreview(displayPosition);
            SetViewerStatus(Strings.Viewer_Status_LineDrawing);
            UpdateToolContext();
            return;
        }

        if (clickCount >= 2)
        {
            // 더블클릭의 첫 클릭이 이미 점을 찍었으므로 여기서는 확정만 한다. 3점 이상이면 마지막 점과 시작점을 이어 닫는다
            // (열린 선으로 끝내려면 Enter 또는 연결 종료 버튼).
            FinishLine(closed: _linePoints.Count >= 3);
            return;
        }

        if (_linePoints.Count >= 3 &&
            (PixelToDisplayPoint(_linePoints[0]) - displayPosition).Length <= LineCloseDisplayPixels)
        {
            FinishLine(closed: true);
            return;
        }

        if ((PixelToDisplayPoint(_linePoints[^1]) - displayPosition).Length < 2)
        {
            return;
        }

        _linePoints.Add(snap?.Point ?? pixel);
        _linePointAnchors.Add(snap?.Anchor);
        UpdateLinePreview(displayPosition);
        UpdateToolContext();
    }

    private void FinishLine(bool closed)
    {
        if (_linePoints.Count == 0)
        {
            return;
        }

        var points = _linePoints.ToList();
        var anchors = _linePointAnchors.ToList();
        CancelLineDrawing();
        AddLineAnnotation(points, closed, anchors);
    }

    private void CancelLineDrawing()
    {
        _linePoints.Clear();
        _linePointAnchors.Clear();
        RemovePreviewShape();
        RemoveLineSnapMarker();
        UpdateToolContext();
    }

    private void RemoveLastLinePoint()
    {
        if (_linePoints.Count == 0)
        {
            return;
        }

        _linePoints.RemoveAt(_linePoints.Count - 1);
        _linePointAnchors.RemoveAt(_linePointAnchors.Count - 1);
        if (_linePoints.Count == 0)
        {
            RemovePreviewShape();
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
            return;
        }

        UpdateLinePreview(null);
        UpdateToolContext();
    }

    // 연결 종료 버튼 = Enter: 지금까지 찍은 점을 열린 선으로 끝낸다.
    private void OnLineFinishClick(object sender, RoutedEventArgs e) => FinishLine(closed: false);

    // 도형 닫기 버튼: 그리는 중이면 닫힌 도형으로 끝내고, 아니면 선택한 열린 꺾은선을 닫는다.
    private void OnLineCloseClick(object sender, RoutedEventArgs e)
    {
        if (_linePoints.Count >= 3)
        {
            FinishLine(closed: true);
        }
        else if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Line, IsClosed: false } line && line.PixelPoints.Count >= 3)
        {
            PushUndoSnapshot();
            line.CloseShape();
            _selectedSegment = -1;
            line.PixelBounds = GetAnnotationBounds(line);
            RefreshAnnotationVisual(line);
            RenderSelectionFrame();
            UpdateToolContext();
            MarkAnnotationChanged(Strings.Viewer_Status_LineClosed);
        }
    }

    // 확대·축소 등으로 주석을 다시 그릴 때 점을 찍던 중이면 미리보기를 되살린다.
    private void RestoreLinePreview()
    {
        if (_linePoints.Count == 0)
        {
            return;
        }

        _previewShape = CreateLinePreviewPath();
        AnnotationOverlay.Children.Add(_previewShape);
        UpdateLinePreview(null);
    }

    private void OnLineOptionChanged(object sender, RoutedEventArgs e)
    {
        // IsChecked="True" 초기값이 InitializeComponent 중 Checked를 일으켜, 아직 없는 컨트롤을 건드리지 않게 막는다.
        if (_isSyncingLineOptions || LineDashToggle is null || LineRoundCapToggle is null)
        {
            return;
        }

        _lineDashed = LineDashToggle.IsChecked == true;
        _lineRoundCap = LineRoundCapToggle.IsChecked == true;
        if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Line } line &&
            (line.IsDashed != _lineDashed || line.IsRoundCap != _lineRoundCap))
        {
            PushUndoSnapshot();
            line.IsDashed = _lineDashed;
            line.IsRoundCap = _lineRoundCap;
            ReplaceAnnotationElement(line);
            MarkAnnotationChanged(Strings.Viewer_Status_LineStyleChanged);
        }
    }

    // 스타일(채우기·점선·끝 모양)은 요소 생성 시 정해지므로, 바뀌면 요소를 다시 만든다.
    // 저장 이미지는 _annotations 순서로 겹쳐 그리므로, 화면 요소도 원래 자리(겹침 순서)에 다시 끼워 두면 둘이 일치한다.
    private void ReplaceAnnotationElement(EditableAnnotation annotation)
    {
        var index = annotation.Element is null ? -1 : AnnotationOverlay.Children.IndexOf(annotation.Element);
        if (annotation.Element is not null)
        {
            AnnotationOverlay.Children.Remove(annotation.Element);
        }

        RenderAnnotation(annotation);
        if (index >= 0 && annotation.Element is not null)
        {
            AnnotationOverlay.Children.Remove(annotation.Element);
            AnnotationOverlay.Children.Insert(Math.Min(index, AnnotationOverlay.Children.Count), annotation.Element);
        }

        RenderSelectionFrame();
    }

    private bool IsEditingAnnotationText() =>
        Keyboard.FocusedElement is System.Windows.Controls.TextBox { Tag: EditableAnnotation };

    private void EndAnnotationTextEditing()
    {
        if (IsEditingAnnotationText())
        {
            Focus();
            SetViewerStatus(Strings.Viewer_Status_TextEditEnded);
        }
    }

    private void OnCropToolClick(object sender, RoutedEventArgs e)
    {
        if (_editableImage is null)
        {
            SetViewerStatus(Strings.Viewer_Status_NothingToCrop);
            return;
        }

        if (_isCropMode)
        {
            CloseCropMode();
            SetViewerStatus(Strings.Viewer_Status_CropCancelled);
            return;
        }

        FinishLine(closed: false);
        _isCropMode = true;
        _editTool = ViewerEditTool.Pan;
        SelectAnnotation(null);
        ResetCropControls();
        CropPanel.Visibility = Visibility.Visible;
        UpdateToolButtons();
        RenderAnnotations();
        SetViewerStatus(Strings.Viewer_Status_CropStarted);
    }

    private void OnCropValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingCropControls || !_isCropMode)
        {
            return;
        }

        SynchronizeCropControls();
        RenderAnnotations();
    }

    private void OnCropTextLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        ApplyCropTextValue(sender as System.Windows.Controls.TextBox);
    }

    private void OnCropTextPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        ApplyCropTextValue(sender as System.Windows.Controls.TextBox);
        e.Handled = true;
    }

    private void OnCancelCropClick(object sender, RoutedEventArgs e)
    {
        CloseCropMode();
        SetViewerStatus(Strings.Viewer_Status_CropCancelled);
    }

    private void OnApplyCropClick(object sender, RoutedEventArgs e)
    {
        ApplyCrop();
    }

    private void OnColorSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string colorText })
        {
            return;
        }

        if (System.Windows.Media.ColorConverter.ConvertFromString(colorText) is WpfColor color)
        {
            _selectedColor = color;
            UpdateColorSwatches();
            SetViewerStatus(Strings.Viewer_Status_ColorSelected);
        }
    }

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
            if (_pixelSelection is { } selection && ContainsPixel(selection, DisplayToPixel(position)))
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

        if (_isMaskPainting)
        {
            ContinueMaskPaint(ClampToSurface(e.GetPosition(AnnotationOverlay)));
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

        if (_isMaskPainting)
        {
            EndMaskPaint();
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
            _pixelSelection = rect.Width >= 2 && rect.Height >= 2 ? rect : null;
            _isDrawing = false;
            AnnotationOverlay.ReleaseMouseCapture();
            RenderAnnotations();
            UpdateToolContext();
            SetViewerStatus(_pixelSelection is null
                ? Strings.Viewer_Status_PixelRegionCleared
                : string.Format(Strings.Viewer_Status_PixelRegionHint, rect.Width, rect.Height));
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
