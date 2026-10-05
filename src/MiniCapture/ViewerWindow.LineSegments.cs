using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfEllipse = System.Windows.Shapes.Ellipse;
using WpfPath = System.Windows.Shapes.Path;
using WpfPoint = System.Windows.Point;
using WpfShape = System.Windows.Shapes.Shape;
using MiniCapture.Resources;

namespace MiniCapture;

// 꺾은선의 선분 선택·제어점 편집. 곡선 계산 자체는 LineCurveMath(순수 함수)에 있고, 여기는 화면·입력 연결만 한다.
public partial class ViewerWindow
{
    private static readonly WpfColor ControlAccent = WpfColor.FromRgb(0, 120, 212);
    private static readonly WpfColor ControlActive = WpfColor.FromRgb(249, 115, 22);

    private bool TryGetSelectedSegment(out EditableAnnotation line, out LineSegmentShape shape, out WpfPoint start, out WpfPoint end)
    {
        if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Line } selected && _selectedSegment >= 0)
        {
            selected.EnsureSegments();
            if (_selectedSegment < selected.SegmentCount)
            {
                line = selected;
                shape = selected.Segments[_selectedSegment];
                (start, end) = selected.GetSegmentEnds(_selectedSegment);
                return true;
            }
        }

        line = null!;
        shape = null!;
        start = end = default;
        return false;
    }

    // 선·점을 눌렀다고 보는 거리(픽셀 단위). 화면에서 최소 8px + 선 굵기 절반을 확대 배율로 나눈 값.
    private double GetLineHitTolerance(EditableAnnotation annotation)
    {
        var imageWidth = _editableImage?.PixelWidth ?? 1;
        var scale = Math.Max(1e-6, AnnotationOverlay.ActualWidth / Math.Max(1, imageWidth));
        return Math.Max(8, (annotation.StrokeThickness * scale / 2) + 6) / scale;
    }

    // 점 편집이 켜져 있고 이미 선택된 꺾은선을 눌렀을 때: 점 근처면 삭제, 선분 위면 그 자리에 점 추가. 처리했으면 true.
    private bool TryEditLineVertex(EditableAnnotation line, WpfPoint displayPoint)
    {
        if (!_lineVertexEdit || line.Kind != ViewerAnnotationKind.Line || _editableImage is null)
        {
            return false;
        }

        line.EnsureSegments();
        var pixel = DisplayToPixel(displayPoint);
        var tolerance = GetLineHitTolerance(line);

        var vertexIndex = -1;
        var vertexDistance = double.MaxValue;
        for (var i = 0; i < line.PixelPoints.Count; i++)
        {
            var distance = (line.PixelPoints[i] - pixel).Length;
            if (distance < vertexDistance)
            {
                vertexDistance = distance;
                vertexIndex = i;
            }
        }

        if (vertexDistance <= tolerance)
        {
            if (!line.CanRemoveVertex())
            {
                SetViewerStatus(Strings.Viewer_Status_LineVertexMinimum);
                return true;
            }

            PushUndoSnapshot();
            line.RemoveVertex(vertexIndex);
            _selectedSegment = -1;
            AfterLineVertexEdited(line, Strings.Viewer_Status_LineVertexRemoved);
            return true;
        }

        var segmentIndex = -1;
        var segmentDistance = double.MaxValue;
        var insertPoint = default(WpfPoint);
        for (var s = 0; s < line.SegmentCount; s++)
        {
            var (start, end) = line.GetSegmentEnds(s);
            var (closest, distance) = LineCurveMath.ClosestPointOnPolyline(pixel, LineCurveMath.Flatten(start, end, line.Segments[s]));
            if (distance < segmentDistance)
            {
                segmentDistance = distance;
                segmentIndex = s;
                insertPoint = closest;
            }
        }

        if (segmentIndex < 0 || segmentDistance > tolerance)
        {
            return false;
        }

        PushUndoSnapshot();
        line.InsertVertex(segmentIndex, insertPoint);
        _selectedSegment = segmentIndex;
        _activeControlPoint = LineCurveMath.CenterInteriorIndex(line.Segments[segmentIndex].ControlCount);
        AfterLineVertexEdited(line, Strings.Viewer_Status_LineVertexAdded);
        return true;
    }

    private void AfterLineVertexEdited(EditableAnnotation line, string status)
    {
        line.PixelBounds = GetAnnotationBounds(line);
        RefreshAnnotationVisual(line);
        RenderSelectionFrame();
        UpdateToolContext();
        MarkAnnotationChanged(status);
    }

    private void OnLineDetachClick(object sender, RoutedEventArgs e)
    {
        if (_selectedAnnotation is not { Kind: ViewerAnnotationKind.Line } line || !line.HasAnchors)
        {
            return;
        }

        PushUndoSnapshot();
        line.ClearAnchors();
        RenderSelectionFrame();
        UpdateToolContext();
        MarkAnnotationChanged(Strings.Viewer_Status_LineDetached);
    }

    private void OnLineVertexEditToggled(object sender, RoutedEventArgs e)
    {
        if (LineVertexEditToggle is null)
        {
            return;
        }

        _lineVertexEdit = LineVertexEditToggle.IsChecked == true;
        RenderSelectionFrame();
        SetViewerStatus(_lineVertexEdit ? Strings.Viewer_Status_LineVertexEditOn : Strings.Viewer_Status_LineVertexEditOff);
    }

    // 객체 선택 도구에서 꺾은선을 눌렀을 때, 누른 곳에 가장 가까운 선분을 고른다. 멀면 선분 선택 없이 객체만 선택한다.
    private void SelectSegmentNear(EditableAnnotation annotation, WpfPoint displayPoint)
    {
        var previous = _selectedSegment;
        _selectedSegment = -1;
        if (annotation.Kind == ViewerAnnotationKind.Line && _editableImage is not null)
        {
            annotation.EnsureSegments();
            var pixel = DisplayToPixel(displayPoint);
            var tolerance = GetLineHitTolerance(annotation);
            var bestDistance = double.MaxValue;
            for (var s = 0; s < annotation.SegmentCount; s++)
            {
                var (start, end) = annotation.GetSegmentEnds(s);
                var distance = LineCurveMath.DistanceToPolyline(pixel, LineCurveMath.Flatten(start, end, annotation.Segments[s]));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    _selectedSegment = s;
                }
            }

            if (bestDistance > tolerance)
            {
                _selectedSegment = -1;
            }
        }

        if (_selectedSegment != previous && _selectedSegment >= 0 && TryGetSelectedSegment(out _, out var shape, out _, out _))
        {
            _activeControlPoint = LineCurveMath.CenterInteriorIndex(shape.ControlCount);
            SetViewerStatus(Strings.Viewer_Status_LineSegmentSelected);
        }

        RenderSelectionFrame();
        UpdateToolContext();
    }

    // 선택한 선분의 강조선과 제어점 손잡이. 안쪽 점은 끌 수 있고(직선 모드에서는 숨김), 끝점은 위치 표시만 한다.
    private void RenderControlHandles()
    {
        foreach (var handle in _controlHandles)
        {
            AnnotationOverlay.Children.Remove(handle);
        }

        _controlHandles.Clear();
        if (_segmentHighlight is not null)
        {
            AnnotationOverlay.Children.Remove(_segmentHighlight);
            _segmentHighlight = null;
        }

        // 도형에 붙은 꼭짓점은 주황 채운 원으로 표시해, 도형을 옮기면 따라올 점이 어느 것인지 보이게 한다.
        if (_selectedAnnotation is { Kind: ViewerAnnotationKind.Line } connector)
        {
            for (var i = 0; i < Math.Min(connector.Anchors.Count, connector.PixelPoints.Count); i++)
            {
                if (connector.Anchors[i] is null)
                {
                    continue;
                }

                var dot = new WpfEllipse
                {
                    Width = 10,
                    Height = 10,
                    Fill = new SolidColorBrush(ControlActive),
                    Stroke = WpfBrushes.White,
                    StrokeThickness = 1.5,
                    IsHitTestVisible = false
                };
                var dotCenter = PixelToDisplayPoint(connector.PixelPoints[i]);
                Canvas.SetLeft(dot, dotCenter.X - 5);
                Canvas.SetTop(dot, dotCenter.Y - 5);
                AnnotationOverlay.Children.Add(dot);
                _controlHandles.Add(dot);
            }
        }

        // 점 편집이 켜져 있으면 선택된 꺾은선의 모든 꼭짓점에 네모 표시를 해, 어디를 눌러야 삭제되는지 보이게 한다.
        if (_lineVertexEdit && _selectedAnnotation is { Kind: ViewerAnnotationKind.Line } selectedLine)
        {
            foreach (var vertex in selectedLine.PixelPoints)
            {
                var marker = new System.Windows.Shapes.Rectangle
                {
                    Width = 9,
                    Height = 9,
                    Fill = WpfBrushes.White,
                    Stroke = new SolidColorBrush(ControlActive),
                    StrokeThickness = 2,
                    IsHitTestVisible = false
                };
                var markerCenter = PixelToDisplayPoint(vertex);
                Canvas.SetLeft(marker, markerCenter.X - 4.5);
                Canvas.SetTop(marker, markerCenter.Y - 4.5);
                AnnotationOverlay.Children.Add(marker);
                _controlHandles.Add(marker);
            }
        }

        if (!TryGetSelectedSegment(out _, out var shape, out var start, out var end))
        {
            return;
        }

        var flattened = LineCurveMath.Flatten(start, end, shape, 16).Select(PixelToDisplayPoint).ToList();
        _segmentHighlight = new WpfPath
        {
            Stroke = new SolidColorBrush(WpfColor.FromArgb(150, ControlAccent.R, ControlAccent.G, ControlAccent.B)),
            StrokeThickness = 4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Fill = WpfBrushes.Transparent,
            IsHitTestVisible = false,
            Data = CreatePolylineGeometry(flattened, closed: false, filled: false)
        };
        AnnotationOverlay.Children.Add(_segmentHighlight);

        var controls = LineCurveMath.GetControlPoints(start, end, shape);
        for (var k = 0; k < controls.Count; k++)
        {
            var isEnd = k == 0 || k == controls.Count - 1;
            if (!isEnd && shape.Mode == LineSegmentMode.Straight)
            {
                continue;
            }

            var interiorIndex = k - 1;
            var active = !isEnd && interiorIndex == _activeControlPoint;
            var size = isEnd ? 8 : 13;
            var handle = new WpfEllipse
            {
                Width = size,
                Height = size,
                Fill = isEnd ? WpfBrushes.White : new SolidColorBrush(active ? ControlActive : ControlAccent),
                Stroke = isEnd ? new SolidColorBrush(ControlAccent) : WpfBrushes.White,
                StrokeThickness = isEnd ? 2 : 1.5,
                IsHitTestVisible = !isEnd,
                Tag = interiorIndex
            };
            if (!isEnd)
            {
                handle.Cursor = WpfCursors.SizeAll;
                handle.ToolTip = Strings.Viewer_ControlHandleTip;
                AutomationProperties.SetName(handle, Strings.Viewer_ControlHandle);
                handle.PreviewMouseLeftButtonDown += OnControlHandleMouseLeftButtonDown;
            }

            var center = PixelToDisplayPoint(controls[k]);
            Canvas.SetLeft(handle, center.X - (size / 2.0));
            Canvas.SetTop(handle, center.Y - (size / 2.0));
            AnnotationOverlay.Children.Add(handle);
            _controlHandles.Add(handle);
        }
    }

    private List<double> _dragStartOffsetsFlat = new();

    private static List<double> FlattenOffsets(LineSegmentShape shape) =>
        shape.Offsets.SelectMany(offset => new[] { offset.X, offset.Y }).ToList();

    private void OnControlHandleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!TryGetSelectedSegment(out _, out var shape, out _, out _) || sender is not FrameworkElement { Tag: int index })
        {
            return;
        }

        _activeControlPoint = index;
        _isDraggingControlPoint = true;
        BeginDragGesture(e);
        _dragStartSnapshot = CaptureEditSnapshot();
        _dragStartOffsetsFlat = FlattenOffsets(shape);
        AnnotationOverlay.CaptureMouse();
        RenderControlHandles();
        e.Handled = true;
    }

    private void UpdateControlPointDrag(WpfPoint displayPoint)
    {
        if (!TryGetSelectedSegment(out var line, out var shape, out var start, out var end))
        {
            return;
        }

        if (_activeControlPoint < 0 || _activeControlPoint >= shape.Offsets.Count)
        {
            return;
        }

        var pointerPixel = DisplayToPixel(displayPoint);
        if (!_dragThresholdPassed)
        {
            if (!PassedDragThreshold())
            {
                return;
            }

            // 손잡이를 누른 위치가 점 중심과 달라도 클릭만으로 점이 커서로 튀지 않게, 움직이기 시작하는 순간의 어긋남을 기억한다.
            var current = LineCurveMath.StraightPosition(start, end, _activeControlPoint, shape.ControlCount) + shape.Offsets[_activeControlPoint];
            _controlGrabOffset = current - pointerPixel;
        }

        var target = pointerPixel + _controlGrabOffset;
        LineCurveMath.SetInteriorPoint(start, end, shape, _activeControlPoint, target);
        AfterSegmentShapeEdited(line);
    }

    private Vector _controlGrabOffset;

    private void EndControlPointDrag()
    {
        _isDraggingControlPoint = false;
        AnnotationOverlay.ReleaseMouseCapture();
        // 눌렀다 떼기만 하고 움직이지 않았으면 수정으로 치지 않는다.
        if (TryGetSelectedSegment(out _, out var shape, out _, out _) &&
            !FlattenOffsets(shape).SequenceEqual(_dragStartOffsetsFlat))
        {
            if (_dragStartSnapshot is { } before)
            {
                RecordUndo(before);
            }

            MarkAnnotationChanged(Strings.Viewer_Status_LineShapeChanged);
        }

        _dragStartSnapshot = null;
    }

    private void AfterSegmentShapeEdited(EditableAnnotation line)
    {
        line.PixelBounds = GetAnnotationBounds(line);
        RefreshAnnotationVisual(line);
        RenderSelectionFrame();
    }

    // 선택한 선분의 활성 제어점을 방향키로 움직인다(1px, Shift = 10px). 처리했으면 true.
    private bool TryNudgeControlPoint(Key key, bool shift)
    {
        if (_editTool != ViewerEditTool.Select || _editableImage is null ||
            !TryGetSelectedSegment(out var line, out var shape, out var start, out var end) ||
            shape.Mode == LineSegmentMode.Straight ||
            _activeControlPoint < 0 || _activeControlPoint >= shape.Offsets.Count)
        {
            return false;
        }

        var step = shift ? 10 : 1;
        var delta = key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            Key.Down => new Vector(0, step),
            _ => default
        };
        if (delta == default)
        {
            return false;
        }

        // 키를 누르고 있는 동안의 연속 이동은 되돌리기 한 번으로 묶는다.
        PushUndoSnapshot((line, _selectedSegment, _activeControlPoint, "nudge"));
        var current = LineCurveMath.StraightPosition(start, end, _activeControlPoint, shape.ControlCount) + shape.Offsets[_activeControlPoint];
        var target = current + delta;
        target = new WpfPoint(
            Math.Clamp(target.X, 0, _editableImage.PixelWidth - 1),
            Math.Clamp(target.Y, 0, _editableImage.PixelHeight - 1));
        LineCurveMath.SetInteriorPoint(start, end, shape, _activeControlPoint, target);
        AfterSegmentShapeEdited(line);
        MarkAnnotationChanged(Strings.Viewer_Status_LineShapeChanged);
        return true;
    }

    // 설정 줄을 선택한 선분의 값으로 맞춘다(핸들러가 객체를 다시 바꾸지 않게 동기화 표시).
    private void SyncLineSegmentOptions()
    {
        if (LineSegmentGroup is null)
        {
            return;
        }

        var hasSegment = TryGetSelectedSegment(out _, out var shape, out _, out _);
        LineSegmentGroup.Visibility = hasSegment ? Visibility.Visible : Visibility.Collapsed;
        if (!hasSegment)
        {
            return;
        }

        _isSyncingLineOptions = true;
        LineControlCountSlider.Value = shape.ControlCount;
        LineControlCountText.Text = string.Format(Strings.Viewer_Line_ControlCountFormat, shape.ControlCount);
        _isSyncingLineOptions = false;
        SetViewButtonState(LineModeStraightButton, shape.Mode == LineSegmentMode.Straight);
        SetViewButtonState(LineModeSmoothButton, shape.Mode == LineSegmentMode.Smooth);
        SetViewButtonState(LineModeSymmetricButton, shape.Mode == LineSegmentMode.Symmetric);
    }

    private void OnLineControlCountChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        var count = (int)Math.Round(e.NewValue);
        if (LineControlCountText is not null)
        {
            LineControlCountText.Text = string.Format(Strings.Viewer_Line_ControlCountFormat, count);
        }

        if (_isSyncingLineOptions || !TryGetSelectedSegment(out var line, out var shape, out var start, out var end) ||
            shape.ControlCount == count)
        {
            return;
        }

        // 슬라이더를 끄는 동안 쏟아지는 값 변경은 한 동작으로 묶는다.
        PushUndoSnapshot((line, _selectedSegment, nameof(LineSegmentShape.ControlCount)));
        LineCurveMath.Resample(shape, count);
        if (shape.Mode == LineSegmentMode.Symmetric)
        {
            LineCurveMath.MakeSymmetric(shape, start, end);
        }

        _activeControlPoint = LineCurveMath.CenterInteriorIndex(shape.ControlCount);
        AfterSegmentShapeEdited(line);
        MarkAnnotationChanged(Strings.Viewer_Status_LineShapeChanged);
    }

    // 슬라이더 드래그가 끝나면 묶음을 끊어, 다음 조작이 별도 되돌리기 단계가 되게 한다.
    private void OnLineControlCountGestureEnd(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_undoCoalesceKey is ValueTuple<EditableAnnotation, int, string> { Item3: nameof(LineSegmentShape.ControlCount) })
        {
            _undoCoalesceKey = null;
        }
    }

    private void OnLineModeButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } ||
            !Enum.TryParse<LineSegmentMode>(tag, out var mode) ||
            !TryGetSelectedSegment(out var line, out var shape, out var start, out var end) ||
            shape.Mode == mode)
        {
            return;
        }

        PushUndoSnapshot();
        shape.Mode = mode;
        if (mode == LineSegmentMode.Symmetric)
        {
            LineCurveMath.MakeSymmetric(shape, start, end);
        }

        AfterSegmentShapeEdited(line);
        MarkAnnotationChanged(Strings.Viewer_Status_LineShapeChanged);
        UpdateToolContext();
    }
}
