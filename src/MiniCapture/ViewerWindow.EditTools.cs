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

        // The toolbox has one "select area" button; it returns to the selection kind used last (region, mask or background removal).
        if (tool == ViewerEditTool.PixelSelect && !IsSelectionKindTool(_editTool))
        {
            tool = !_advancedMode && IsAdvancedOnlyTool(_lastSelectionTool) ? ViewerEditTool.PixelSelect : _lastSelectionTool;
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
        CancelPixelQuick();
        if (tool != ViewerEditTool.Filter)
        {
            ResetFilter();
        }

        if (tool != ViewerEditTool.BackgroundRemove)
        {
            CancelBackgroundRemove();
        }

        _editTool = tool;
        RefreshMaskVisuals();
        RefreshBackgroundRemoveVisuals();
        RefreshFilterVisuals();
        if (tool != ViewerEditTool.SeedFill)
        {
            ClearSeedPreview();
        }

        if (tool != ViewerEditTool.Select)
        {
            SelectAnnotation(null);
        }

        UpdateToolButtons();
        UpdateEditButtons(); // undo / redo availability depends on the active tool (mask and background-removal histories)
        var moveHint = Strings.Viewer_Hint_Move;
        SetViewerStatus(tool switch
        {
            ViewerEditTool.Pan => Strings.Viewer_ToolHint_Pan,
            ViewerEditTool.Select => Strings.Viewer_ToolHint_Select,
            ViewerEditTool.PixelSelect => Strings.Viewer_ToolHint_PixelSelect,
            ViewerEditTool.Filter => Strings.Viewer_Status_FilterPick,
            ViewerEditTool.Rectangle => Strings.Viewer_ToolHint_Rectangle + moveHint,
            ViewerEditTool.Ellipse => Strings.Viewer_ToolHint_Ellipse + moveHint,
            ViewerEditTool.Mosaic => Strings.Viewer_ToolHint_Mosaic + moveHint,
            ViewerEditTool.Pen => Strings.Viewer_ToolHint_Pen + moveHint,
            ViewerEditTool.Arrow => Strings.Viewer_ToolHint_Arrow + moveHint,
            ViewerEditTool.Line => Strings.Viewer_ToolHint_Line,
            ViewerEditTool.SeedFill => Strings.Viewer_ToolHint_SeedFill,
            ViewerEditTool.Mask => Strings.Viewer_ToolHint_Mask,
            ViewerEditTool.BackgroundRemove => Strings.Viewer_ToolHint_BackgroundRemove,
            ViewerEditTool.ZoomIn => Strings.Viewer_ToolHint_ZoomIn,
            ViewerEditTool.ZoomOut => Strings.Viewer_ToolHint_ZoomOut,
            ViewerEditTool.PixelPen => Strings.Viewer_ToolHint_PixelPen,
            _ => Strings.Viewer_ToolHint_Text + moveHint
        });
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
}
