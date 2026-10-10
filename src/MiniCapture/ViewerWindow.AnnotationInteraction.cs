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
    private void OnAnnotationElementMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: EditableAnnotation annotation })
        {
            return;
        }

        // 본문 드래그 이동은 객체 선택 도구에서만 한다. 그리기 도구에서는 누른 객체만 기억하고 캔버스로 넘겨,
        // 놓을 때 클릭이면 선택, 끌었으면 새로 그린다(텍스트 상자 자체 클릭은 상자가 처리).
        if (_editTool != ViewerEditTool.Select)
        {
            if (_editTool == ViewerEditTool.Text && annotation.Element is not System.Windows.Controls.TextBox)
            {
                // 텍스트 도구는 누르는 순간 상자를 만들므로, 기존 객체 위 클릭은 새 상자 대신 선택으로 처리한다.
                SelectByClick(annotation);
                e.Handled = true;
            }
            else if (_editTool is not (ViewerEditTool.Pan or ViewerEditTool.PixelSelect))
            {
                _pressedAnnotation = annotation;
            }

            return;
        }

        // 점 편집(켜짐)은 이미 선택된 꺾은선을 다시 눌렀을 때만 일어난다. 처음 선택하는 클릭이 점을 만들지 않게 한다.
        var wasSelected = ReferenceEquals(_selectedAnnotation, annotation);
        SelectAnnotation(annotation);
        if (wasSelected && TryEditLineVertex(annotation, e.GetPosition(AnnotationOverlay)))
        {
            e.Handled = true;
            return;
        }

        SelectSegmentNear(annotation, e.GetPosition(AnnotationOverlay));
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
        {
            return;
        }

        // 텍스트는 더블클릭하면 편집으로 들어간다(Greenshot·Flameshot·ksnip 관례). 한 번 클릭·드래그는 이동.
        if (e.ClickCount >= 2 && annotation.Element is System.Windows.Controls.TextBox textBox)
        {
            _isMovingAnnotation = false;
            AnnotationOverlay.ReleaseMouseCapture();
            textBox.Focus();
            textBox.CaretIndex = textBox.Text.Length;
            SetViewerStatus(Strings.Viewer_Status_EditingText);
            e.Handled = true;
            return;
        }

        _isMovingAnnotation = true;
        BeginDragGesture(e);
        _dragStartSnapshot = CaptureEditSnapshot();
        _annotationDragStartPoint = ClampToSurface(e.GetPosition(AnnotationOverlay));
        _annotationStartBounds = GetAnnotationBounds(annotation);
        _annotationStartPoints = annotation.PixelPoints.ToList();
        _annotationStartSegments = annotation.Segments.Select(segment => segment.Clone()).ToList();
        AnnotationOverlay.CaptureMouse();
        e.Handled = true;
    }

    private void OnAnnotationElementMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMovingAnnotation && !_isResizingAnnotation)
        {
            return;
        }

        UpdateSelectedAnnotationDrag(ClampToSurface(e.GetPosition(AnnotationOverlay)));
        e.Handled = true;
    }

    private void OnAnnotationElementMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMovingAnnotation && !_isResizingAnnotation)
        {
            return;
        }

        EndAnnotationDrag();
        e.Handled = true;
    }

    private void EndAnnotationDrag()
    {
        _isMovingAnnotation = false;
        _isResizingAnnotation = false;
        AnnotationOverlay.ReleaseMouseCapture();
        // 클릭만 하고 움직이지 않았으면 수정으로 치지 않는다(더블클릭 편집 진입 전 첫 클릭 포함).
        // 꺾은선은 위치가 그대로여도 도형 연결이 끊겼으면(끌었다가 원위치로 돌려놓은 경우) 수정으로 친다.
        var anchorsReleased = _selectedAnnotation is { Kind: ViewerAnnotationKind.Line, HasAnchors: false } released &&
            _dragStartSnapshot?.Annotations.FirstOrDefault(before => before.Id == released.Id) is { HasAnchors: true };
        if (_selectedAnnotation is not null && (anchorsReleased || GetAnnotationBounds(_selectedAnnotation) != _annotationStartBounds))
        {
            if (_dragStartSnapshot is { } before)
            {
                RecordUndo(before);
            }

            MarkAnnotationChanged(Strings.Viewer_Status_SelectionModified);
        }

        _dragStartSnapshot = null;
    }

    private void OnResizeHandleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_selectedAnnotation is null || sender is not FrameworkElement { Tag: ResizeEdges edges })
        {
            return;
        }

        _activeResizeEdges = edges;
        _isResizingAnnotation = true;
        BeginDragGesture(e);
        _dragStartSnapshot = CaptureEditSnapshot();
        _annotationDragStartPoint = ClampToSurface(e.GetPosition(AnnotationOverlay));
        _annotationStartBounds = GetAnnotationBounds(_selectedAnnotation);
        _annotationStartPoints = _selectedAnnotation.PixelPoints.ToList();
        _annotationStartSegments = _selectedAnnotation.Segments.Select(segment => segment.Clone()).ToList();
        AnnotationOverlay.CaptureMouse();
        e.Handled = true;
    }

    // 누른 지점(창 좌표). 이동·크기 조절·제어점 드래그는 여기서 일정 거리 움직인 뒤에야 시작한다.
    // 객체를 누르는 순간 설정 줄이 나타나거나 사라지면 스테이지 크기·화면 맞춤 배율이 바뀌고 WPF가 가짜 MouseMove를 보내는데,
    // 그 이동량이 객체 이동으로 계산되면 선택·해제 때마다 좌표가 밀린다.
    private WpfPoint _dragPressWindowPoint;
    private bool _dragThresholdPassed;

    private void BeginDragGesture(MouseButtonEventArgs e)
    {
        _dragPressWindowPoint = e.GetPosition(this);
        _dragThresholdPassed = false;
    }

    // 창 좌표 기준으로 충분히 움직였는가(손떨림·레이아웃 변경에 의한 가짜 이동 제외). 처음 넘는 순간 true를 돌려준다.
    internal static bool HasExceededDragThreshold(Vector movedFromPress) =>
        Math.Abs(movedFromPress.X) >= ClickGestureDisplayPixels || Math.Abs(movedFromPress.Y) >= ClickGestureDisplayPixels;

    private bool PassedDragThreshold()
    {
        if (_dragThresholdPassed)
        {
            return true;
        }

        if (!HasExceededDragThreshold(Mouse.GetPosition(this) - _dragPressWindowPoint))
        {
            return false;
        }

        _dragThresholdPassed = true;
        return true;
    }

    private void UpdateSelectedAnnotationDrag(WpfPoint displayPoint)
    {
        if (_selectedAnnotation is null || _editableImage is null)
        {
            return;
        }

        if (!_dragThresholdPassed)
        {
            if (!PassedDragThreshold())
            {
                return;
            }

            // 누른 뒤 레이아웃이 바뀌었을 수 있으니, 기준점을 지금 레이아웃의 화면 좌표로 다시 잡는다(시작 상태는 픽셀 좌표라 그대로 유효).
            _annotationDragStartPoint = displayPoint;
        }

        var startPixel = DisplayToPixel(_annotationDragStartPoint);
        var currentPixel = DisplayToPixel(displayPoint);
        var delta = currentPixel - startPixel;

        if (_isResizingAnnotation)
        {
            var resized = ClampPixelRect(ResizeBounds(_annotationStartBounds, _activeResizeEdges, delta, 8));
            _selectedAnnotation.PixelBounds = resized;
            ResizeAnnotationPoints(_selectedAnnotation, resized);
        }
        else if (_isMovingAnnotation)
        {
            MoveAnnotation(_selectedAnnotation, delta);
        }

        RefreshAnnotationVisual(_selectedAnnotation);
        UpdateAnchoredLines(_selectedAnnotation);
        RenderSelectionFrame();
    }

    // 도형이 움직이거나 크기가 바뀌면, 그 도형에 붙은 꺾은선의 꼭짓점이 연결 위치로 따라간다.
    private void UpdateAnchoredLines(EditableAnnotation target)
    {
        if (target.Kind == ViewerAnnotationKind.Line)
        {
            return;
        }

        var bounds = GetAnnotationBounds(target);
        foreach (var line in _annotations)
        {
            if (line.Kind != ViewerAnnotationKind.Line)
            {
                continue;
            }

            var followed = false;
            for (var i = 0; i < Math.Min(line.Anchors.Count, line.PixelPoints.Count); i++)
            {
                if (line.Anchors[i] is { } anchor && anchor.TargetId == target.Id)
                {
                    line.PixelPoints[i] = anchor.Resolve(bounds);
                    followed = true;
                }
            }

            if (followed)
            {
                line.PixelBounds = GetAnnotationBounds(line);
                RefreshAnnotationVisual(line);
            }
        }
    }

    private void MoveAnnotation(EditableAnnotation annotation, Vector delta)
    {
        annotation.PixelBounds = ClampPixelRect(new WpfRect(
            _annotationStartBounds.X + delta.X,
            _annotationStartBounds.Y + delta.Y,
            _annotationStartBounds.Width,
            _annotationStartBounds.Height));

        if (annotation.Kind == ViewerAnnotationKind.Line && delta.LengthSquared > 0)
        {
            // 꺾은선 자체를 옮기면 도형과의 연결은 끊는다(점들이 도형에서 떨어져 나가므로).
            annotation.ClearAnchors();
        }

        if (UsesPoints(annotation.Kind))
        {
            for (var i = 0; i < annotation.PixelPoints.Count; i++)
            {
                var startPoint = i < _annotationStartPoints.Count ? _annotationStartPoints[i] : annotation.PixelPoints[i];
                annotation.PixelPoints[i] = new WpfPoint(
                    Math.Clamp(startPoint.X + delta.X, 0, _editableImage?.PixelWidth ?? 1),
                    Math.Clamp(startPoint.Y + delta.Y, 0, _editableImage?.PixelHeight ?? 1));
            }
        }
    }

    // 잡은 핸들의 변만 움직이고 반대편 변은 고정한다. 최소 크기에서 멈추며 뒤집히지 않는다.
    internal static WpfRect ResizeBounds(WpfRect start, ResizeEdges edges, Vector delta, double minSize)
    {
        var left = start.Left;
        var top = start.Top;
        var right = start.Right;
        var bottom = start.Bottom;

        if (edges.Horizontal < 0)
        {
            left = Math.Min(start.Left + delta.X, start.Right - minSize);
        }
        else if (edges.Horizontal > 0)
        {
            right = Math.Max(start.Right + delta.X, start.Left + minSize);
        }

        if (edges.Vertical < 0)
        {
            top = Math.Min(start.Top + delta.Y, start.Bottom - minSize);
        }
        else if (edges.Vertical > 0)
        {
            bottom = Math.Max(start.Bottom + delta.Y, start.Top + minSize);
        }

        return new WpfRect(left, top, right - left, bottom - top);
    }

    private void ResizeAnnotationPoints(EditableAnnotation annotation, WpfRect newBounds)
    {
        if (!UsesPoints(annotation.Kind) || _annotationStartPoints.Count == 0)
        {
            return;
        }

        var scaleX = newBounds.Width / Math.Max(1, _annotationStartBounds.Width);
        var scaleY = newBounds.Height / Math.Max(1, _annotationStartBounds.Height);
        annotation.PixelPoints.Clear();
        foreach (var point in _annotationStartPoints)
        {
            annotation.PixelPoints.Add(new WpfPoint(
                newBounds.X + ((point.X - _annotationStartBounds.X) * scaleX),
                newBounds.Y + ((point.Y - _annotationStartBounds.Y) * scaleY)));
        }

        if (annotation.Kind == ViewerAnnotationKind.Line)
        {
            annotation.ClearAnchors();

            // 곡선의 불룩한 정도(변위)도 같은 비율로 늘리고 줄인다.
            for (var s = 0; s < Math.Min(annotation.Segments.Count, _annotationStartSegments.Count); s++)
            {
                var start = _annotationStartSegments[s];
                for (var i = 0; i < Math.Min(start.Offsets.Count, annotation.Segments[s].Offsets.Count); i++)
                {
                    annotation.Segments[s].Offsets[i] = new Vector(start.Offsets[i].X * scaleX, start.Offsets[i].Y * scaleY);
                }
            }
        }

        annotation.PixelBounds = GetAnnotationBounds(annotation);
    }

    private void RefreshAnnotationVisual(EditableAnnotation annotation)
    {
        if (annotation.Element is WpfPath path)
        {
            path.Data = annotation.Kind switch
            {
                ViewerAnnotationKind.Arrow => CreateDisplayArrowGeometry(annotation),
                ViewerAnnotationKind.Line => CreateDisplayLineGeometry(annotation),
                _ => CreateDisplayPenGeometry(annotation)
            };
        }
        else if (annotation.Element is System.Windows.Controls.Image mosaicImage && annotation.Kind == ViewerAnnotationKind.Mosaic)
        {
            mosaicImage.Source = GetMosaicPatch(annotation, out _);
        }

        PositionAnnotationElement(annotation);
    }

    private void DeleteSelectedAnnotation()
    {
        if (_selectedAnnotation is null)
        {
            return;
        }

        if (_selectedAnnotation.Element is not null)
        {
            AnnotationOverlay.Children.Remove(_selectedAnnotation.Element);
        }

        PushUndoSnapshot();
        var deletedId = _selectedAnnotation.Id;
        _annotations.Remove(_selectedAnnotation);
        // 지운 도형에 붙어 있던 꺾은선 점은 그 자리에 둔 채 연결만 푼다.
        foreach (var line in _annotations)
        {
            for (var i = 0; i < line.Anchors.Count; i++)
            {
                if (line.Anchors[i]?.TargetId == deletedId)
                {
                    line.Anchors[i] = null;
                }
            }
        }

        SelectAnnotation(null);
        MarkAnnotationChanged(Strings.Viewer_Status_SelectionDeleted);
    }

    private void ClearAnnotations()
    {
        DiscardPieceForImageChange();
        CancelLineDrawing();
        _annotations.Clear();
        SelectAnnotation(null);
        AnnotationOverlay.Children.Clear();

        // Layers live and die with the annotations: a new image, a closed image or a merge into the background resets them.
        _layers = [];
        _selectedLayerId = null;
        _annotationsHidden = false;
        RefreshLayers();
    }

    private void MarkAnnotationChanged(string status)
    {
        _isDirty = true;
        UpdateDirtyIndicator();
        UpdateEditButtons();
        SetViewerStatus(status);
    }

    // 호출 측이 먼저 PushUndoSnapshot()으로 주석이 살아 있는 직전 상태를 남긴다(합성과 뒤 작업이 한 동작).
    private void CommitAnnotationsToBitmap(string status)
    {
        if (_editableImage is null || (_annotations.Count == 0 && _layers.Count == 0))
        {
            return;
        }

        // Hidden annotations / layers are not part of the composed image and are cleared with it (undo brings them back).
        var droppedHidden = (_annotationsHidden && _annotations.Count > 0) || _layers.Any(layer => !layer.Visible);
        SetEditableImage(ComposeImageForExport(), droppedHidden ? $"{status} {Strings.Layers_Status_HiddenDropped}" : status);
        ClearAnnotations();
    }

}
