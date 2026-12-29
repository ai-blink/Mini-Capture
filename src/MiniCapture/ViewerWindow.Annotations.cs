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
    private void AddShapeAnnotation(Int32Rect pixelRect, bool ellipse)
    {
        var annotation = new EditableAnnotation
        {
            Kind = ellipse ? ViewerAnnotationKind.Ellipse : ViewerAnnotationKind.Rectangle,
            Color = _selectedColor,
            StrokeThickness = GetPixelStrokeThickness(),
            PixelBounds = new WpfRect(pixelRect.X, pixelRect.Y, pixelRect.Width, pixelRect.Height),
            IsFilled = _fillOn,
            FillColor = _fillColor,
            FillAlpha = _fillAlpha
        };

        AddAnnotation(annotation, ellipse ? Strings.Viewer_Status_EllipseAdded : Strings.Viewer_Status_RectangleAdded);
    }

    private void AddMosaicAnnotation(Int32Rect pixelRect)
    {
        var annotation = new EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Mosaic,
            Color = _selectedColor,
            StrokeThickness = 1,
            PixelBounds = new WpfRect(pixelRect.X, pixelRect.Y, pixelRect.Width, pixelRect.Height),
            MosaicType = _mosaicType,
            MosaicBlockSize = _mosaicBlockSize
        };

        AddAnnotation(annotation, (_mosaicType == ViewerMosaicType.Blur ? Strings.Viewer_Status_BlurMosaicAdded : Strings.Viewer_Status_MosaicAdded) +
            Strings.Viewer_Status_MosaicAddedHint);
    }

    private void AddTextAnnotation(WpfPoint displayPoint)
    {
        if (_editableImage is null)
        {
            return;
        }

        var pixelPoint = DisplayToPixel(displayPoint);
        var text = string.IsNullOrWhiteSpace(AnnotationTextBox.Text)
            ? Strings.Viewer_Tool_Text
            : AnnotationTextBox.Text.Trim();
        var annotation = new EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Text,
            Color = _selectedColor,
            StrokeThickness = GetPixelStrokeThickness(),
            PixelBounds = new WpfRect(
                pixelPoint.X,
                pixelPoint.Y,
                Math.Min(320, Math.Max(120, _editableImage.PixelWidth - pixelPoint.X)),
                56),
            Text = text
        };

        AddAnnotation(annotation, Strings.Viewer_Status_TextBoxAdded);
        // 만든 직후 이어서 입력한 글자는 "텍스트 상자 추가"와 한 동작으로 되돌린다.
        _undoCoalesceKey = TextUndoKey(annotation);
        if (annotation.Element is System.Windows.Controls.TextBox textBox)
        {
            textBox.Focus();
            textBox.SelectAll();
        }
    }

    private void AddPenAnnotation(IReadOnlyList<WpfPoint> displayPoints)
    {
        if (_editableImage is null || displayPoints.Count < 2)
        {
            return;
        }

        var annotation = new EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Pen,
            Color = _selectedColor,
            StrokeThickness = GetPixelStrokeThickness()
        };
        foreach (var point in displayPoints)
        {
            annotation.PixelPoints.Add(DisplayToPixel(point));
        }

        annotation.PixelBounds = GetPixelPointsBounds(annotation.PixelPoints);
        AddAnnotation(annotation, Strings.Viewer_Status_PenAdded);
    }

    private void AddArrowAnnotation(WpfPoint displayStart, WpfPoint displayEnd)
    {
        var annotation = new EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Arrow,
            Color = _selectedColor,
            StrokeThickness = GetPixelStrokeThickness()
        };
        annotation.PixelPoints.Add(DisplayToPixel(displayStart));
        annotation.PixelPoints.Add(DisplayToPixel(displayEnd));
        annotation.PixelBounds = GetPixelPointsBounds(annotation.PixelPoints);
        AddAnnotation(annotation, Strings.Viewer_Status_ArrowAdded);
    }

    private void AddLineAnnotation(IReadOnlyList<WpfPoint> pixelPoints, bool closed, IReadOnlyList<LineAnchor?>? anchors = null)
    {
        if (_editableImage is null || pixelPoints.Count < 2 || (closed && pixelPoints.Count < 3))
        {
            return;
        }

        var annotation = new EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Line,
            Color = _selectedColor,
            StrokeThickness = GetPixelStrokeThickness(),
            IsClosed = closed,
            IsFilled = closed && _fillOn,
            FillColor = _fillColor,
            FillAlpha = _fillAlpha,
            IsDashed = _lineDashed,
            IsRoundCap = _lineRoundCap
        };
        annotation.PixelPoints.AddRange(pixelPoints);
        if (anchors is not null)
        {
            annotation.Anchors.AddRange(anchors);
        }

        annotation.EnsureAnchors();
        annotation.EnsureSegments();
        annotation.PixelBounds = GetPixelPointsBounds(annotation.PixelPoints);
        var status = closed ? Strings.Viewer_Status_PolygonAdded : Strings.Viewer_Status_LineAdded;
        AddAnnotation(annotation, annotation.HasAnchors ? Strings.Viewer_Status_LineConnected : status);
    }

    private void AddAnnotation(EditableAnnotation annotation, string status)
    {
        PushUndoSnapshot();
        _annotations.Add(annotation);
        RenderAnnotation(annotation);
        // 캡처 편집기 관례(Greenshot·ShareX): 방금 그린 객체는 도구를 바꾸지 않고 선택 상태로 두어
        // 핸들·설정 줄로 바로 고칠 수 있게 한다. 본문 드래그 이동은 객체 선택 도구에서만.
        SelectAnnotation(annotation);
        MarkAnnotationChanged(status);
    }

    private void RenderAnnotations()
    {
        AnnotationOverlay.Children.Clear();
        _lineSnapMarker = null;
        foreach (var annotation in _annotations)
        {
            RenderAnnotation(annotation);
        }

        RenderCropPreview();
        RenderSelectionFrame();
        RenderPixelSelectionFrame();
        RestoreLinePreview();
        RefreshMaskVisuals();
        RefreshBackgroundRemoveVisuals();
        RefreshFilterVisuals();
    }

    private void RenderCropPreview()
    {
        _cropPreviewMask = null;
        _cropPreviewFrame = null;
        if (!_isCropMode || _editableImage is null || AnnotationOverlay.ActualWidth <= 0 || AnnotationOverlay.ActualHeight <= 0)
        {
            return;
        }

        var crop = GetCropPixelRect();
        var rect = PixelToDisplayRect(new WpfRect(crop.X, crop.Y, crop.Width, crop.Height));
        var maskGeometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        maskGeometry.Children.Add(new RectangleGeometry(new WpfRect(0, 0, AnnotationOverlay.ActualWidth, AnnotationOverlay.ActualHeight)));
        maskGeometry.Children.Add(new RectangleGeometry(rect));
        _cropPreviewMask = new WpfPath
        {
            Data = maskGeometry,
            Fill = new SolidColorBrush(WpfColor.FromArgb(150, 8, 15, 15)),
            IsHitTestVisible = false
        };
        _cropPreviewFrame = new WpfRectangle
        {
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stroke = new SolidColorBrush(WpfColor.FromRgb(94, 234, 212)),
            StrokeThickness = 1.5,
            Fill = WpfBrushes.Transparent,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_cropPreviewFrame, rect.Left);
        Canvas.SetTop(_cropPreviewFrame, rect.Top);
        AnnotationOverlay.Children.Add(_cropPreviewMask);
        AnnotationOverlay.Children.Add(_cropPreviewFrame);
        AddCropHandles(rect);
    }

    private void RenderPixelSelectionFrame()
    {
        _pixelSelectionFrame = null;
        RenderPixelSelectionMask();
        if (_pixelSelection is not { } selection || _editableImage is null)
        {
            return;
        }

        var rect = PixelToDisplayRect(new WpfRect(selection.X, selection.Y, selection.Width, selection.Height));
        _pixelSelectionFrame = new WpfRectangle
        {
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stroke = new SolidColorBrush(WpfColor.FromRgb(37, 99, 235)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            Fill = WpfBrushes.Transparent,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_pixelSelectionFrame, rect.Left);
        Canvas.SetTop(_pixelSelectionFrame, rect.Top);
        AnnotationOverlay.Children.Add(_pixelSelectionFrame);
    }

    private void RenderAnnotation(EditableAnnotation annotation)
    {
        var element = CreateAnnotationElement(annotation);
        annotation.Element = element;
        element.Tag = annotation;
        element.PreviewMouseLeftButtonDown += OnAnnotationElementMouseLeftButtonDown;
        element.PreviewMouseMove += OnAnnotationElementMouseMove;
        element.PreviewMouseLeftButtonUp += OnAnnotationElementMouseLeftButtonUp;
        element.Cursor = GetAnnotationCursor(element);
        AnnotationOverlay.Children.Add(element);
        PositionAnnotationElement(annotation);
    }

    private FrameworkElement CreateAnnotationElement(EditableAnnotation annotation)
    {
        var brush = new SolidColorBrush(annotation.Color);
        return annotation.Kind switch
        {
            ViewerAnnotationKind.Ellipse => new WpfEllipse
            {
                Stroke = brush,
                StrokeThickness = Math.Max(1, annotation.StrokeThickness * _zoom),
                Fill = GetFillBrushOrTransparent(annotation)
            },
            ViewerAnnotationKind.Text => CreateAnnotationTextBox(annotation, brush),
            ViewerAnnotationKind.Mosaic => CreateMosaicElement(annotation),
            ViewerAnnotationKind.Pen => new WpfPath
            {
                Stroke = brush,
                StrokeThickness = Math.Max(1, annotation.StrokeThickness * _zoom),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = WpfBrushes.Transparent,
                Data = CreateDisplayPenGeometry(annotation)
            },
            ViewerAnnotationKind.Arrow => new WpfPath
            {
                Stroke = brush,
                StrokeThickness = Math.Max(1, annotation.StrokeThickness * _zoom),
                Fill = brush,
                Data = CreateDisplayArrowGeometry(annotation)
            },
            ViewerAnnotationKind.Line => CreateLineElement(annotation, brush),
            _ => new WpfRectangle
            {
                Stroke = brush,
                StrokeThickness = Math.Max(1, annotation.StrokeThickness * _zoom),
                Fill = GetFillBrushOrTransparent(annotation)
            }
        };
    }

    private WpfPath CreateLineElement(EditableAnnotation annotation, System.Windows.Media.Brush brush)
    {
        var cap = annotation.IsRoundCap ? PenLineCap.Round : PenLineCap.Flat;
        var path = new WpfPath
        {
            Stroke = brush,
            StrokeThickness = Math.Max(1, annotation.StrokeThickness * _zoom),
            StrokeStartLineCap = cap,
            StrokeEndLineCap = cap,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = GetFillBrushOrTransparent(annotation),
            Data = CreateDisplayLineGeometry(annotation)
        };
        if (annotation.IsDashed)
        {
            path.StrokeDashArray = LineDashPattern;
            path.StrokeDashCap = PenLineCap.Flat;
        }

        return path;
    }

    private System.Windows.Controls.Image CreateMosaicElement(EditableAnnotation annotation)
    {
        var image = new System.Windows.Controls.Image
        {
            Source = GetMosaicPatch(annotation, out _),
            Stretch = Stretch.Fill
        };
        AutomationProperties.SetAutomationId(image, "ViewerMosaicObject");
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        return image;
    }

    private System.Windows.Controls.TextBox CreateAnnotationTextBox(EditableAnnotation annotation, System.Windows.Media.Brush brush)
    {
        var textBox = new System.Windows.Controls.TextBox
        {
            AcceptsReturn = true,
            Background = new SolidColorBrush(WpfColor.FromArgb(42, 0, 0, 0)),
            BorderBrush = brush,
            BorderThickness = new Thickness(1),
            Foreground = brush,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = Math.Clamp(annotation.StrokeThickness * 5 * _zoom, 12, 96),
            MinWidth = 48,
            MinHeight = 28,
            Padding = new Thickness(6, 3, 6, 3),
            Text = annotation.Text,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(textBox, "ViewerEditableTextBox");
        textBox.TextChanged += (_, _) =>
        {
            PushUndoSnapshot(TextUndoKey(annotation));
            annotation.Text = textBox.Text;
            MarkAnnotationChanged(Strings.Viewer_Status_TextModified);
        };
        textBox.GotKeyboardFocus += (_, _) =>
        {
            textBox.Cursor = null;
            SelectAnnotation(annotation);
        };
        textBox.LostKeyboardFocus += (_, _) => textBox.Cursor = GetAnnotationCursor(textBox);
        return textBox;
    }

    private void PositionAnnotationElement(EditableAnnotation annotation)
    {
        if (annotation.Element is null)
        {
            return;
        }

        if (UsesPoints(annotation.Kind))
        {
            Canvas.SetLeft(annotation.Element, 0);
            Canvas.SetTop(annotation.Element, 0);
            annotation.Element.Width = AnnotationOverlay.Width;
            annotation.Element.Height = AnnotationOverlay.Height;
            return;
        }

        var rect = PixelToDisplayRect(annotation.PixelBounds);
        Canvas.SetLeft(annotation.Element, rect.Left);
        Canvas.SetTop(annotation.Element, rect.Top);
        annotation.Element.Width = Math.Max(1, rect.Width);
        annotation.Element.Height = Math.Max(1, rect.Height);
    }

    private static object TextUndoKey(EditableAnnotation annotation) => (annotation, nameof(EditableAnnotation.Text));

    private void SelectAnnotation(EditableAnnotation? annotation)
    {
        if (!ReferenceEquals(annotation, _selectedAnnotation))
        {
            // 다른 객체로 옮겨 가면 연속 입력 묶음을 끊는다.
            _undoCoalesceKey = null;
            _selectedSegment = -1;
        }

        if (annotation is null)
        {
            _selectedSegment = -1;
        }

        _selectedAnnotation = annotation;
        if (annotation is { Kind: ViewerAnnotationKind.Mosaic })
        {
            // 선택한 모자이크의 값을 설정 줄에 반영한다. 슬라이더 핸들러는 값이 같으면 객체를 건드리지 않는다.
            _mosaicType = annotation.MosaicType;
            MosaicSizeSlider.Value = annotation.MosaicBlockSize;
        }
        else if (annotation is { Kind: ViewerAnnotationKind.Line })
        {
            // 선택한 꺾은선의 옵션을 설정 줄에 반영한다(핸들러가 객체를 다시 바꾸지 않게 동기화 표시).
            _isSyncingLineOptions = true;
            _lineDashed = annotation.IsDashed;
            _lineRoundCap = annotation.IsRoundCap;
            LineDashToggle.IsChecked = _lineDashed;
            LineRoundCapToggle.IsChecked = _lineRoundCap;
            _isSyncingLineOptions = false;
        }

        if (annotation is { Kind: ViewerAnnotationKind.Rectangle or ViewerAnnotationKind.Ellipse or ViewerAnnotationKind.Line })
        {
            SyncFillOptionsFrom(annotation);
        }

        RenderSelectionFrame();
        UpdateEditButtons();
        UpdateToolContext();
    }

    private void RenderSelectionFrame()
    {
        if (_selectionFrame is not null)
        {
            AnnotationOverlay.Children.Remove(_selectionFrame);
            _selectionFrame = null;
        }

        foreach (var handle in _resizeHandles)
        {
            AnnotationOverlay.Children.Remove(handle);
        }

        _resizeHandles.Clear();
        if (_selectedAnnotation is null)
        {
            RenderControlHandles();
            return;
        }

        var rect = PixelToDisplayRect(GetAnnotationBounds(_selectedAnnotation));
        _selectionFrame = new WpfRectangle
        {
            Stroke = new SolidColorBrush(WpfColor.FromRgb(0, 120, 212)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            Fill = WpfBrushes.Transparent,
            IsHitTestVisible = false,
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height)
        };
        Canvas.SetLeft(_selectionFrame, rect.Left);
        Canvas.SetTop(_selectionFrame, rect.Top);
        AnnotationOverlay.Children.Add(_selectionFrame);

        // 선분을 골랐을 때는 크기 핸들 대신 제어점 손잡이만 보인다(겹쳐서 헷갈리지 않게). 객체 안쪽을 누르면 다시 크기 핸들이 나온다.
        if (_selectedAnnotation.Kind == ViewerAnnotationKind.Line && _selectedSegment >= 0)
        {
            RenderControlHandles();
            return;
        }

        RenderControlHandles();

        // 네 모서리 + 네 변 중앙, 8개 핸들(Greenshot·Flameshot 관례). 어느 도구에서든 선택된 객체의 크기를 바꾼다.
        foreach (var edges in ResizeHandleEdges)
        {
            var handle = new WpfRectangle
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(WpfColor.FromRgb(0, 120, 212)),
                Stroke = WpfBrushes.White,
                StrokeThickness = 1,
                Cursor = GetResizeCursor(edges),
                ToolTip = Strings.Viewer_ResizeHandleTip,
                Tag = edges
            };
            AutomationProperties.SetName(handle, Strings.Viewer_ResizeHandle);
            handle.PreviewMouseLeftButtonDown += OnResizeHandleMouseLeftButtonDown;
            var x = edges.Horizontal switch { < 0 => rect.Left, 0 => rect.Left + rect.Width / 2, _ => rect.Right };
            var y = edges.Vertical switch { < 0 => rect.Top, 0 => rect.Top + rect.Height / 2, _ => rect.Bottom };
            Canvas.SetLeft(handle, x - 5);
            Canvas.SetTop(handle, y - 5);
            AnnotationOverlay.Children.Add(handle);
            _resizeHandles.Add(handle);
        }
    }

    private static readonly ResizeEdges[] ResizeHandleEdges =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(1, 0), new(1, 1), new(0, 1),
        new(-1, 1), new(-1, 0)
    ];

    private static System.Windows.Input.Cursor GetResizeCursor(ResizeEdges edges) => edges switch
    {
        { Horizontal: 0 } => WpfCursors.SizeNS,
        { Vertical: 0 } => WpfCursors.SizeWE,
        _ when edges.Horizontal == edges.Vertical => WpfCursors.SizeNWSE,
        _ => WpfCursors.SizeNESW
    };

}
