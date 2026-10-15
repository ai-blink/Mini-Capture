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
    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var control = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (control && key == Key.F)
        {
            FocusSearchBox();
            e.Handled = true;
            return;
        }

        if (ShortcutHelpOverlay.Visibility == Visibility.Visible)
        {
            if (key is Key.Escape or Key.F1 or Key.OemQuestion)
            {
                ToggleShortcutHelp();
            }

            e.Handled = true;
            return;
        }

        if (!control && !IsTextInputFocused() && HandlePieceKey(key, shift))
        {
            e.Handled = true;
            return;
        }

        if (!control && !IsTextInputFocused() && HandlePixelPenKey(key, shift))
        {
            e.Handled = true;
            return;
        }

        if (IsTextInputFocused())
        {
            if (key == Key.Escape && IsEditingAnnotationText())
            {
                EndAnnotationTextEditing();
                e.Handled = true;
                return;
            }

            if (control && key == Key.S)
            {
                OnSaveClick(sender, new RoutedEventArgs());
                e.Handled = true;
            }

            return;
        }

        if (!control && key is Key.F1 or Key.OemQuestion)
        {
            ToggleShortcutHelp();
            e.Handled = true;
            return;
        }

        if (control)
        {
            switch (key)
            {
                case Key.S:
                    OnSaveClick(sender, new RoutedEventArgs());
                    e.Handled = true;
                    return;
                case Key.C:
                    if (shift)
                    {
                        OnCopyPathClick(sender, new RoutedEventArgs());
                    }
                    else if (_pixelSelection is not null)
                    {
                        CopyPixelSelection();
                    }
                    else
                    {
                        OnCopyImageClick(sender, new RoutedEventArgs());
                    }

                    e.Handled = true;
                    return;
                case Key.X:
                    CutPixelSelection();
                    e.Handled = true;
                    return;
                case Key.V:
                    PasteIntoPixelSelection();
                    e.Handled = true;
                    return;
                case Key.Z:
                    UndoEdit();
                    e.Handled = true;
                    return;
                case Key.Y:
                    RedoEdit();
                    e.Handled = true;
                    return;
                case Key.L:
                    RotateImage(-90);
                    e.Handled = true;
                    return;
                case Key.R:
                    RotateImage(90);
                    e.Handled = true;
                    return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.None && TryGetToolShortcut(key, out var shortcutTool))
        {
            SetEditTool(shortcutTool);
            e.Handled = true;
            return;
        }

        // 선분을 고른 상태의 방향키는 제어점 미세 이동이 우선(이미지 넘기기보다 먼저 가로챈다).
        if ((key is Key.Left or Key.Right or Key.Up or Key.Down) && TryNudgeControlPoint(key, shift))
        {
            e.Handled = true;
            return;
        }

        switch (key)
        {
            case Key.Escape:
                HandleEscape();
                e.Handled = true;
                break;
            case Key.Enter when _linePoints.Count > 0:
                FinishLine(closed: false);
                e.Handled = true;
                break;
            case Key.Enter when FilterActive:
                _ = ApplyFilterAsync();
                e.Handled = true;
                break;
            case Key.Enter when IsBackgroundRemoveTool && _bgSubject is not null:
                ApplyBackgroundRemoval();
                e.Handled = true;
                break;
            case Key.Enter when IsMaskTool && _maskRegionPoints.Count > 0:
                FinishMaskRegion();
                e.Handled = true;
                break;
            case Key.Back when _linePoints.Count > 0:
                RemoveLastLinePoint();
                e.Handled = true;
                break;
            case Key.Back when IsMaskTool && _maskTool == MaskSubTool.Point && _maskPoints.Count > 0:
                RemoveLastMaskPoint();
                e.Handled = true;
                break;
            case Key.F5:
                _ = RefreshCurrentFolderAsync();
                e.Handled = true;
                break;
            case Key.Left:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Right:
                MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Add:
            case Key.OemPlus:
                SetZoom(_zoom * ZoomStep);
                e.Handled = true;
                break;
            case Key.Subtract:
            case Key.OemMinus:
                SetZoom(_zoom / ZoomStep);
                e.Handled = true;
                break;
            case Key.D1:
                SetZoom(1.0);
                e.Handled = true;
                break;
            case Key.F:
                _fitMode = true;
                FitToStage();
                e.Handled = true;
                break;
            case Key.Space:
                _spacePanActive = true;
                UpdateToolButtons();
                e.Handled = true;
                break;
            case Key.Delete:
                DeleteSelectedAnnotation();
                e.Handled = true;
                break;
        }
    }

    private void OnKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // 방향키를 떼면 제어점 미세 이동 한 번이 끝난 것이다. 다음 입력은 새 되돌리기 단계가 되도록 묶음을 끊는다.
        if ((key is Key.Left or Key.Right or Key.Up or Key.Down) &&
            _undoCoalesceKey is ValueTuple<EditableAnnotation, int, int, string> { Item4: "nudge" })
        {
            _undoCoalesceKey = null;
        }

        if (key == Key.Space && _spacePanActive)
        {
            _spacePanActive = false;
            UpdateToolButtons();
            e.Handled = true;
        }
    }

    // 도구 단축키. Greenshot·ShareX·Flameshot에서 겹치는 글자를 우선했다(R/E/A/T, 모자이크 B는 Flameshot).
    internal static bool TryGetToolShortcut(Key key, out ViewerEditTool tool)
    {
        tool = key switch
        {
            Key.V => ViewerEditTool.Select,
            Key.M => ViewerEditTool.PixelSelect,
            Key.R => ViewerEditTool.Rectangle,
            Key.E => ViewerEditTool.Ellipse,
            Key.A => ViewerEditTool.Arrow,
            Key.L => ViewerEditTool.Line,
            Key.T => ViewerEditTool.Text,
            Key.P => ViewerEditTool.Pen,
            Key.B => ViewerEditTool.Mosaic,
            Key.H => ViewerEditTool.Pan,
            Key.G => ViewerEditTool.SeedFill,
            Key.I => ViewerEditTool.Filter,
            Key.Q => ViewerEditTool.Mask,
            Key.K => ViewerEditTool.BackgroundRemove,
            Key.Z => ViewerEditTool.ZoomIn,
            Key.D => ViewerEditTool.PixelPen,
            Key.X => ViewerEditTool.ZoomOut,
            _ => (ViewerEditTool)(-1)
        };
        return Enum.IsDefined(tool);
    }

    // Esc 단계: 자르기 취소 → 그리던 것 취소 → 객체·픽셀 영역 선택 해제 → 객체 선택 도구로 전환 (ShareX 방식).
    private void HandleEscape()
    {
        if (_isCropMode)
        {
            CloseCropMode();
            SetViewerStatus(Strings.Viewer_Status_CropCancelled);
            return;
        }

        // 제어점을 끄는 중이면 선택을 풀기 전에 드래그를 먼저 마무리한다(안 그러면 변경만 남고 되돌리기 기록이 사라진다).
        if (_isDraggingControlPoint)
        {
            EndControlPointDrag();
            return;
        }

        if (_linePoints.Count > 0)
        {
            CancelLineDrawing();
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
            return;
        }

        if (CancelFilter() || CancelBackgroundRemove() || CancelPixelQuick())
        {
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
            return;
        }

        if (_isMaskPainting)
        {
            EndMaskPaint();
            return;
        }

        if (CancelMaskRegion())
        {
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
            return;
        }

        if (_isDrawing)
        {
            _isDrawing = false;
            _penPoints.Clear();
            RemovePreviewShape();
            AnnotationOverlay.ReleaseMouseCapture();
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
            return;
        }

        if (_selectedAnnotation is not null || _pixelSelection is not null)
        {
            SelectAnnotation(null);
            ClearPixelSelection();
            UpdateToolContext();
            SetViewerStatus(Strings.Viewer_Status_SelectionCleared);
            return;
        }

        if (_editTool != ViewerEditTool.Select)
        {
            SetEditTool(ViewerEditTool.Select);
        }
    }

    private static bool IsTextInputFocused()
    {
        return Keyboard.FocusedElement is System.Windows.Controls.TextBox;
    }
}
