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
}
