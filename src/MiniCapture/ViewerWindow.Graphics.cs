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

namespace MiniCapture;

public partial class ViewerWindow
{
    private void SetEditableImage(BitmapSource bitmap, string status, bool markDirty = true)
    {
        if (bitmap.CanFreeze && !bitmap.IsFrozen)
        {
            bitmap.Freeze();
        }

        InvalidateMaskIfSizeChanged(bitmap);
        if (BackgroundRemoveActive)
        {
            ResetBackgroundRemove();
        }

        if (_filterKind is not null)
        {
            ResetFilter();
        }

        _editableImage = bitmap;
        _isDirty = markDirty || _isDirty;
        PreviewImage.Source = _editableImage;
        EmptyMessage.Visibility = Visibility.Collapsed;

        if (_fitMode)
        {
            FitToStage();
        }
        else
        {
            ApplyZoom();
        }

        SetViewerStatus(status);
        UpdateDirtyIndicator();
        UpdateEditButtons();
    }

    private static BitmapSource ConvertToPbgra32(BitmapSource source)
    {
        if (source.Format == PixelFormats.Pbgra32)
        {
            return source;
        }

        var converted = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        converted.Freeze();
        return converted;
    }

    private static BitmapSource ConvertToBgra32(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgra32)
        {
            return source;
        }

        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        return converted;
    }

    private static BitmapSource RenderBitmap(DrawingVisual visual, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private double GetPixelStrokeThickness()
    {
        return Math.Clamp(_strokeThickness / Math.Max(_zoom, MinZoom), 1.0, 48.0);
    }

    private WpfShape CreatePreviewShape()
    {
        var stroke = new SolidColorBrush(_selectedColor);
        WpfShape shape = _editTool switch
        {
            ViewerEditTool.Ellipse => new WpfEllipse(),
            ViewerEditTool.Arrow => new WpfPath(),
            _ => new WpfRectangle()
        };

        shape.Stroke = stroke;
        shape.StrokeThickness = 2;
        shape.Fill = WpfBrushes.Transparent;
        if (_editTool == ViewerEditTool.Mosaic)
        {
            shape.Fill = new SolidColorBrush(WpfColor.FromArgb(42, 37, 99, 235));
            shape.StrokeDashArray = new DoubleCollection { 4, 3 };
        }

        return shape;
    }

    private WpfShape CreatePixelSelectionPreview()
    {
        WpfShape shape = _pixelShapeEllipse ? new WpfEllipse() : new WpfRectangle();
        shape.Stroke = new SolidColorBrush(WpfColor.FromRgb(37, 99, 235));
        shape.StrokeThickness = 1.5;
        shape.StrokeDashArray = new DoubleCollection { 4, 3 };
        shape.Fill = new SolidColorBrush(WpfColor.FromArgb(30, 37, 99, 235));
        shape.IsHitTestVisible = false;
        return shape;
    }

    private void UpdatePreviewShape(WpfPoint currentPoint)
    {
        if (_previewShape is null)
        {
            return;
        }

        if (_editTool == ViewerEditTool.Arrow && _previewShape is WpfPath path)
        {
            path.Data = CreateArrowPreviewGeometry(_drawStartPoint, currentPoint);
            return;
        }

        var rect = new WpfRect(_drawStartPoint, currentPoint);
        Canvas.SetLeft(_previewShape, rect.Left);
        Canvas.SetTop(_previewShape, rect.Top);
        _previewShape.Width = Math.Max(1, rect.Width);
        _previewShape.Height = Math.Max(1, rect.Height);
    }

    private WpfShape CreatePenPreviewPath()
    {
        return new WpfPath
        {
            Stroke = new SolidColorBrush(_selectedColor),
            StrokeThickness = _strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
    }

    private void UpdatePenPreviewPath()
    {
        if (_previewShape is not WpfPath path || _penPoints.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(_penPoints[0], isFilled: false, isClosed: false);
            for (var i = 1; i < _penPoints.Count; i++)
            {
                context.LineTo(_penPoints[i], isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        path.Data = geometry;
    }

    private Geometry CreateArrowPreviewGeometry(WpfPoint start, WpfPoint end)
    {
        var vector = start - end;
        if (vector.Length < 1)
        {
            return Geometry.Empty;
        }

        vector.Normalize();
        var headLength = Math.Max(10, _strokeThickness * 4.5);
        var headWidth = Math.Max(7, _strokeThickness * 2.8);
        var perpendicular = new Vector(-vector.Y, vector.X);
        var p1 = end + (vector * headLength) + (perpendicular * headWidth);
        var p2 = end + (vector * headLength) - (perpendicular * headWidth);
        var group = new GeometryGroup();
        group.Children.Add(new LineGeometry(start, end));

        var head = new StreamGeometry();
        using (var context = head.Open())
        {
            context.BeginFigure(end, isFilled: true, isClosed: true);
            context.LineTo(p1, isStroked: true, isSmoothJoin: true);
            context.LineTo(p2, isStroked: true, isSmoothJoin: true);
        }

        head.Freeze();
        group.Children.Add(head);
        group.Freeze();
        return group;
    }

    private Geometry CreateDisplayArrowGeometry(EditableAnnotation annotation)
    {
        if (annotation.PixelPoints.Count < 2)
        {
            return Geometry.Empty;
        }

        return CreateArrowPreviewGeometry(PixelToDisplayPoint(annotation.PixelPoints[0]), PixelToDisplayPoint(annotation.PixelPoints[1]));
    }

    private Geometry CreateDisplayPenGeometry(EditableAnnotation annotation)
    {
        var geometry = new StreamGeometry();
        if (annotation.PixelPoints.Count < 2)
        {
            return geometry;
        }

        using (var context = geometry.Open())
        {
            context.BeginFigure(PixelToDisplayPoint(annotation.PixelPoints[0]), isFilled: false, isClosed: false);
            for (var i = 1; i < annotation.PixelPoints.Count; i++)
            {
                context.LineTo(PixelToDisplayPoint(annotation.PixelPoints[i]), isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private static Geometry CreatePixelPenGeometry(EditableAnnotation annotation)
    {
        var geometry = new StreamGeometry();
        if (annotation.PixelPoints.Count < 2)
        {
            return geometry;
        }

        using (var context = geometry.Open())
        {
            context.BeginFigure(annotation.PixelPoints[0], isFilled: false, isClosed: false);
            for (var i = 1; i < annotation.PixelPoints.Count; i++)
            {
                context.LineTo(annotation.PixelPoints[i], isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private void RemovePreviewShape()
    {
        if (_previewShape is not null)
        {
            AnnotationOverlay.Children.Remove(_previewShape);
            _previewShape = null;
        }
    }

    private WpfPoint ClampToSurface(WpfPoint point)
    {
        var width = Math.Max(1, AnnotationOverlay.ActualWidth);
        var height = Math.Max(1, AnnotationOverlay.ActualHeight);
        return new WpfPoint(Math.Clamp(point.X, 0, width), Math.Clamp(point.Y, 0, height));
    }

    private WpfPoint PixelToDisplayPoint(WpfPoint point)
    {
        if (_editableImage is null)
        {
            return new WpfPoint();
        }

        var displayWidth = Math.Max(1, AnnotationOverlay.ActualWidth);
        var displayHeight = Math.Max(1, AnnotationOverlay.ActualHeight);
        return new WpfPoint(
            point.X / Math.Max(1, _editableImage.PixelWidth) * displayWidth,
            point.Y / Math.Max(1, _editableImage.PixelHeight) * displayHeight);
    }

    private WpfRect PixelToDisplayRect(WpfRect rect)
    {
        var topLeft = PixelToDisplayPoint(rect.TopLeft);
        var bottomRight = PixelToDisplayPoint(rect.BottomRight);
        return new WpfRect(topLeft, bottomRight);
    }

    private WpfPoint DisplayToPixel(WpfPoint point)
    {
        if (_editableImage is null)
        {
            return new WpfPoint();
        }

        var displayWidth = Math.Max(1, AnnotationOverlay.ActualWidth);
        var displayHeight = Math.Max(1, AnnotationOverlay.ActualHeight);
        return new WpfPoint(
            Math.Clamp(point.X / displayWidth * _editableImage.PixelWidth, 0, _editableImage.PixelWidth - 1),
            Math.Clamp(point.Y / displayHeight * _editableImage.PixelHeight, 0, _editableImage.PixelHeight - 1));
    }

    private Int32Rect GetPixelRect(WpfPoint startPoint, WpfPoint endPoint)
    {
        if (_editableImage is null)
        {
            return new Int32Rect();
        }

        var start = DisplayToPixel(startPoint);
        var end = DisplayToPixel(endPoint);
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var right = Math.Max(start.X, end.X);
        var bottom = Math.Max(start.Y, end.Y);

        var x = (int)Math.Floor(left);
        var y = (int)Math.Floor(top);
        var width = Math.Max(1, (int)Math.Ceiling(right) - x);
        var height = Math.Max(1, (int)Math.Ceiling(bottom) - y);

        x = Math.Clamp(x, 0, _editableImage.PixelWidth - 1);
        y = Math.Clamp(y, 0, _editableImage.PixelHeight - 1);
        width = Math.Clamp(width, 1, _editableImage.PixelWidth - x);
        height = Math.Clamp(height, 1, _editableImage.PixelHeight - y);
        return new Int32Rect(x, y, width, height);
    }

    private WpfRect ClampPixelRect(WpfRect rect)
    {
        if (_editableImage is null)
        {
            return rect;
        }

        var x = Math.Clamp(rect.X, 0, Math.Max(0, _editableImage.PixelWidth - 1));
        var y = Math.Clamp(rect.Y, 0, Math.Max(0, _editableImage.PixelHeight - 1));
        var width = Math.Clamp(rect.Width, 1, Math.Max(1, _editableImage.PixelWidth - x));
        var height = Math.Clamp(rect.Height, 1, Math.Max(1, _editableImage.PixelHeight - y));
        return new WpfRect(x, y, width, height);
    }

    private static WpfRect GetPixelPointsBounds(IReadOnlyList<WpfPoint> points)
    {
        if (points.Count == 0)
        {
            return WpfRect.Empty;
        }

        var left = points.Min(point => point.X);
        var top = points.Min(point => point.Y);
        var right = points.Max(point => point.X);
        var bottom = points.Max(point => point.Y);
        return new WpfRect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    private static WpfRect GetAnnotationBounds(EditableAnnotation annotation)
    {
        if (annotation.Kind == ViewerAnnotationKind.Line)
        {
            return GetPixelPointsBounds(GetLineBoundsPoints(annotation));
        }

        return UsesPoints(annotation.Kind)
            ? GetPixelPointsBounds(annotation.PixelPoints)
            : annotation.PixelBounds;
    }

    // 점 목록으로 모양이 정해지는 종류. 이동·크기 조절·위치 지정이 PixelBounds 대신 PixelPoints를 쓴다.
    private static bool UsesPoints(ViewerAnnotationKind kind) =>
        kind is ViewerAnnotationKind.Pen or ViewerAnnotationKind.Arrow or ViewerAnnotationKind.Line;

    private static Geometry CreatePolylineGeometry(IReadOnlyList<WpfPoint> points, bool closed, bool filled)
    {
        var geometry = new StreamGeometry();
        if (points.Count < 2)
        {
            return geometry;
        }

        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], isFilled: filled && closed, isClosed: closed);
            for (var i = 1; i < points.Count; i++)
            {
                context.LineTo(points[i], isStroked: true, isSmoothJoin: false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private Geometry CreateDisplayLineGeometry(EditableAnnotation annotation) =>
        CreateLineGeometry(annotation, PixelToDisplayPoint);

    private static Geometry CreatePixelLineGeometry(EditableAnnotation annotation) =>
        CreateLineGeometry(annotation, point => point);

    // 선분마다 직선이거나 제어점을 지나는 곡선. 화면·저장이 같은 함수를 쓰고 좌표 변환(map)만 다르다.
    private static Geometry CreateLineGeometry(EditableAnnotation annotation, Func<WpfPoint, WpfPoint> map)
    {
        annotation.EnsureSegments();
        var geometry = new StreamGeometry();
        if (annotation.SegmentCount < 1)
        {
            return geometry;
        }

        using (var context = geometry.Open())
        {
            context.BeginFigure(map(annotation.PixelPoints[0]), isFilled: annotation.IsFilled && annotation.IsClosed, isClosed: annotation.IsClosed);
            for (var s = 0; s < annotation.SegmentCount; s++)
            {
                var (start, end) = annotation.GetSegmentEnds(s);
                var shape = annotation.Segments[s];
                if (shape.IsStraight)
                {
                    context.LineTo(map(end), isStroked: true, isSmoothJoin: false);
                    continue;
                }

                var bezierPoints = new List<WpfPoint>();
                foreach (var (control1, control2, bezierEnd) in LineCurveMath.BuildBeziers(LineCurveMath.GetControlPoints(start, end, shape)))
                {
                    bezierPoints.Add(map(control1));
                    bezierPoints.Add(map(control2));
                    bezierPoints.Add(map(bezierEnd));
                }

                context.PolyBezierTo(bezierPoints, isStroked: true, isSmoothJoin: false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    // 꺾은선의 경계: 꼭짓점과, 곡선인 선분의 안쪽 제어점을 모두 포함한다(곡선이 불룩해도 선택 틀 안에 든다).
    private static List<WpfPoint> GetLineBoundsPoints(EditableAnnotation annotation)
    {
        var points = annotation.PixelPoints.ToList();
        for (var s = 0; s < Math.Min(annotation.SegmentCount, annotation.Segments.Count); s++)
        {
            var shape = annotation.Segments[s];
            if (shape.IsStraight)
            {
                continue;
            }

            var (start, end) = annotation.GetSegmentEnds(s);
            var controls = LineCurveMath.GetControlPoints(start, end, shape);
            points.AddRange(controls.Skip(1).Take(controls.Count - 2));
        }

        return points;
    }

    // 채우기 색(없으면 선 색)을 객체의 알파로 깐다(원본이 비치게). 화면·저장이 같은 값을 쓴다.
    internal static System.Windows.Media.Brush CreateFillBrush(EditableAnnotation annotation)
    {
        var color = annotation.FillColor ?? annotation.Color;
        var brush = new SolidColorBrush(WpfColor.FromArgb(annotation.FillAlpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static System.Windows.Media.Brush GetFillBrushOrTransparent(EditableAnnotation annotation) =>
        annotation.IsFilled ? CreateFillBrush(annotation) : WpfBrushes.Transparent;

    private static readonly DoubleCollection LineDashPattern = new() { 4, 3 };

    private WpfShape CreateLinePreviewPath()
    {
        var path = new WpfPath
        {
            Stroke = new SolidColorBrush(_selectedColor),
            StrokeThickness = Math.Max(1, _strokeThickness),
            StrokeStartLineCap = _lineRoundCap ? PenLineCap.Round : PenLineCap.Flat,
            StrokeEndLineCap = _lineRoundCap ? PenLineCap.Round : PenLineCap.Flat,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = WpfBrushes.Transparent,
            IsHitTestVisible = false
        };
        if (_lineDashed)
        {
            path.StrokeDashArray = LineDashPattern;
            path.StrokeDashCap = PenLineCap.Flat;
        }

        return path;
    }

    // 점을 찍는 동안의 미리보기: 찍은 점들 + 커서까지 늘어나는 고무줄 선분.
    private void UpdateLinePreview(WpfPoint? cursor)
    {
        if (_previewShape is not WpfPath path)
        {
            return;
        }

        var points = _linePoints.Select(PixelToDisplayPoint).ToList();
        if (cursor is { } tip)
        {
            points.Add(tip);
        }

        path.Data = CreatePolylineGeometry(points, closed: false, filled: false);
    }
}
