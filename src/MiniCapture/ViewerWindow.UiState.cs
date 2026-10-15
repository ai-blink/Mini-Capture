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
    private void UpdateNavigationButtons()
    {
        if (SearchActive)
        {
            UpdateSearchNavigationButtons();
            return;
        }

        if (IsDateModeActive)
        {
            UpdateDateNavigationButtons();
            return;
        }

        var index = FileList.SelectedIndex;
        PreviousButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index >= 0 && index < _files.Count - 1;

        if (_currentFile is null)
        {
            return;
        }

        var position = index >= 0 ? index + 1 : 0;
        StatusText.Text = _currentFile.Path;
        UpdateStatusMetadata(position);
    }

    private void UpdateStatusMetadata(int position = 0, int? total = null)
    {
        if (_currentFile is null || _editableImage is null)
        {
            StatusMetaText.Text = string.Empty;
            return;
        }

        var format = IOPath.GetExtension(_currentFile.Path).TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(format))
        {
            format = "IMG";
        }

        var totalCount = total ?? _files.Count;
        var positionText = position > 0 && totalCount > 0
            ? $" | {position}/{totalCount}"
            : string.Empty;
        StatusMetaText.Text = $"{_editableImage.PixelWidth:0}x{_editableImage.PixelHeight:0} | {format} | {_currentFile.SizeText}{positionText}";
    }

    private void UpdateDirtyIndicator()
    {
        var fileName = _currentFile?.FileName ?? IOPath.GetFileName(_lastSavedPath) ?? string.Empty;
        var prefix = _isDirty ? "* " : string.Empty;
        CurrentFileText.Text = $"{prefix}{fileName}";
        Title = string.IsNullOrWhiteSpace(fileName)
            ? "Mini Capture Viewer"
            : $"{prefix}{fileName} - Mini Capture Viewer";
        SaveStateText.Text = _isDirty ? Strings.Viewer_Modified : Strings.Main_Result_Saved;
        SaveStateText.Foreground = _isDirty
            ? new SolidColorBrush(WpfColor.FromRgb(250, 204, 21))
            : new SolidColorBrush(WpfColor.FromRgb(94, 234, 212));
        UpdateSaveButtons();
    }

    // Save is only useful when there is something to save: unsaved changes, annotations still floating over the
    // image, or an overlay piece waiting to be applied.
    private bool CanSave => _editableImage is not null && (_isDirty || _annotations.Count > 0 || _layers.Count > 0 || _pieceActive);

    private void UpdateSaveButtons()
    {
        var enabled = CanSave;
        if (HeaderSaveButton is not null)
        {
            HeaderSaveButton.IsEnabled = enabled;
        }

        if (RibbonSaveButton is not null)
        {
            RibbonSaveButton.IsEnabled = enabled;
        }
    }

    private void UpdateEditButtons()
    {
        RefreshHistoryPanel();

        if (UndoButton is not null)
        {
            UndoButton.IsEnabled = _editHistory.CanUndo || MaskCanUndo || BackgroundCanUndo || FilterActive || PixelSelectionCanUndo;
        }

        if (RedoButton is not null)
        {
            RedoButton.IsEnabled = _editHistory.CanRedo || MaskCanRedo || BackgroundCanRedo || PixelSelectionCanRedo;
        }

        if (DeleteAnnotationButton is not null)
        {
            DeleteAnnotationButton.IsEnabled = _selectedAnnotation is not null;
        }

        UpdateSaveButtons();
    }

    private void UpdateViewButtons()
    {
        SetViewButtonState(DetailsViewButton, _viewMode == ExplorerViewMode.Details);
        SetViewButtonState(SmallViewButton, _viewMode == ExplorerViewMode.SmallIcons);
        SetViewButtonState(MediumViewButton, _viewMode == ExplorerViewMode.MediumIcons);
        SetViewButtonState(LargeViewButton, _viewMode == ExplorerViewMode.LargeIcons);
    }

    private void UpdateToolButtons()
    {
        SetViewButtonState(PanToolButton, _editTool == ViewerEditTool.Pan || _spacePanActive);
        SetViewButtonState(SelectToolButton, _editTool == ViewerEditTool.Select && !_spacePanActive);
        SetViewButtonState(PixelSelectToolButton, IsSelectionKindTool(_editTool) && !_spacePanActive);
        SetViewButtonState(RectangleToolButton, _editTool == ViewerEditTool.Rectangle);
        SetViewButtonState(EllipseToolButton, _editTool == ViewerEditTool.Ellipse);
        SetViewButtonState(TextToolButton, _editTool == ViewerEditTool.Text);
        SetViewButtonState(MosaicToolButton, _editTool == ViewerEditTool.Mosaic);
        SetViewButtonState(PenToolButton, _editTool == ViewerEditTool.Pen);
        SetViewButtonState(ArrowToolButton, _editTool == ViewerEditTool.Arrow);
        SetViewButtonState(LineToolButton, _editTool == ViewerEditTool.Line);
        SetViewButtonState(SeedFillToolButton, _editTool == ViewerEditTool.SeedFill);
        SetViewButtonState(MaskToolButton, _editTool == ViewerEditTool.Mask);
        SetViewButtonState(BackgroundRemoveToolButton, _editTool == ViewerEditTool.BackgroundRemove);
        SetViewButtonState(FilterToolButton, _editTool == ViewerEditTool.Filter);
        SetViewButtonState(PixelPenToolButton, _editTool == ViewerEditTool.PixelPen);
        SetViewButtonState(ZoomInToolButton, _editTool == ViewerEditTool.ZoomIn);
        SetViewButtonState(ZoomOutToolButton, _editTool == ViewerEditTool.ZoomOut);
        SetViewButtonState(CropToolButton, _isCropMode);
        UpdateToolContext();
        AnnotationOverlay.Cursor = GetToolCursor();
        UpdateAnnotationCursors();
        RenderSelectionFrame();
    }

    private System.Windows.Input.Cursor GetToolCursor() => _editTool switch
    {
        ViewerEditTool.Pan => WpfCursors.SizeAll,
        _ when _spacePanActive => WpfCursors.SizeAll,
        ViewerEditTool.Select => WpfCursors.Arrow,
        ViewerEditTool.ZoomIn => ZoomCursors.ZoomIn ?? WpfCursors.Cross,
        ViewerEditTool.ZoomOut => ZoomCursors.ZoomOut ?? WpfCursors.Cross,
        _ => WpfCursors.Cross
    };

    // 객체 선택 도구에서만 객체 위 이동 커서를 보인다. 그 밖의 도구에서는 오버레이 커서를 따른다.
    // 편집 중인 텍스트 상자는 입력 커서(I-beam)를 유지한다.
    private void UpdateAnnotationCursors()
    {
        foreach (var annotation in _annotations)
        {
            if (annotation.Element is not null)
            {
                annotation.Element.Cursor = GetAnnotationCursor(annotation.Element);
            }
        }
    }

    private System.Windows.Input.Cursor? GetAnnotationCursor(FrameworkElement element)
    {
        if (element is System.Windows.Controls.TextBox { IsKeyboardFocused: true })
        {
            return null;
        }

        return _editTool == ViewerEditTool.Select && !_spacePanActive ? WpfCursors.SizeAll : null;
    }

    private void UpdateToolContext()
    {
        var showsStroke = _editTool is ViewerEditTool.Pen or
            ViewerEditTool.Arrow or
            ViewerEditTool.Line or
            ViewerEditTool.Rectangle or
            ViewerEditTool.Ellipse;
        var showsLineOptions = _editTool == ViewerEditTool.Line || _selectedAnnotation?.Kind == ViewerAnnotationKind.Line;
        var showsFill = _editTool is ViewerEditTool.Rectangle or ViewerEditTool.Ellipse or ViewerEditTool.Line ||
            _selectedAnnotation?.Kind is ViewerAnnotationKind.Rectangle or ViewerAnnotationKind.Ellipse or ViewerAnnotationKind.Line;
        var showsText = _editTool == ViewerEditTool.Text;
        var showsSeed = _editTool == ViewerEditTool.SeedFill;
        var showsMask = _editTool == ViewerEditTool.Mask;
        var showsBackgroundRemove = _editTool == ViewerEditTool.BackgroundRemove;
        var showsFilter = _editTool == ViewerEditTool.Filter;
        var showsPixel = _editTool == ViewerEditTool.PixelPen;
        var showsPixelSelect = _editTool == ViewerEditTool.PixelSelect;
        UpdateSelectionKindGroup();
        UpdateSelectionRefineGroup();
        var editsMosaic = _selectedAnnotation?.Kind == ViewerAnnotationKind.Mosaic;
        var showsMosaic = _editTool == ViewerEditTool.Mosaic || editsMosaic;

        // 객체 선택 도구에서는 선택·해제할 때마다 설정 줄이 나타나고 사라지면 이미지 영역 높이가 바뀌어 화면 맞춤 배율과
        // 이미지 위치가 같이 밀리고(그려 둔 객체가 움직인 것처럼 보이고) 끌기 계산도 어긋난다. 그래서 자리는 항상 남기고
        // 내용만 숨긴다(Hidden). 높이는 XAML의 MinHeight가 보장한다. 이동 도구는 보기 전용이라 줄을 접어 공간을 아낀다.
        var hasToolbarContent = showsStroke || showsText || showsMosaic || showsLineOptions || showsFill || showsSeed || showsMask || showsBackgroundRemove || showsPixel || showsPixelSelect || showsFilter;
        ContextToolbar.Visibility = hasToolbarContent
            ? Visibility.Visible
            : _editTool == ViewerEditTool.Select ? Visibility.Hidden : Visibility.Collapsed;
        LineContextGroup.Visibility = showsLineOptions
            ? Visibility.Visible
            : Visibility.Collapsed;
        // 연결 종료는 그리는 중(2점 이상)에만, 도형 닫기는 3점 이상 그리는 중이거나 선택한 열린 꺾은선일 때만 쓸 수 있다.
        // 보이고 숨기는 대신 활성·비활성만 바꿔 설정 줄 폭이 흔들리지 않게 한다.
        LineFinishButton.IsEnabled = _linePoints.Count >= 2;
        LineCloseButton.IsEnabled = _linePoints.Count >= 3 ||
            (_linePoints.Count == 0 && _selectedAnnotation is { Kind: ViewerAnnotationKind.Line, IsClosed: false } openLine && openLine.PixelPoints.Count >= 3);
        LineDetachButton.Visibility = _selectedAnnotation is { Kind: ViewerAnnotationKind.Line, HasAnchors: true }
            ? Visibility.Visible
            : Visibility.Collapsed;
        SyncLineSegmentOptions();
        ColorContextGroup.Visibility = showsStroke || showsText || showsSeed
            ? Visibility.Visible
            : Visibility.Collapsed;
        SeedContextGroup.Visibility = showsSeed
            ? Visibility.Visible
            : Visibility.Collapsed;
        PixelContextGroup.Visibility = showsPixel ? Visibility.Visible : Visibility.Collapsed;
        PixelSelectContextGroup.Visibility = showsPixelSelect ? Visibility.Visible : Visibility.Collapsed;
        if (showsPixelSelect)
        {
            UpdatePixelSelectContext();
        }

        if (showsPixel)
        {
            EnsurePixelPanel();
        }

        LayoutPixelCursor();
        BackgroundRemoveContextGroup.Visibility = showsBackgroundRemove ? Visibility.Visible : Visibility.Collapsed;
        FilterContextGroup.Visibility = showsFilter ? Visibility.Visible : Visibility.Collapsed;
        if (showsFilter)
        {
            UpdateFilterContext();
        }

        MaskContextGroup.Visibility = showsMask
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (showsMask)
        {
            UpdateMaskContext();
        }
        StrokeContextGroup.Visibility = showsStroke
            ? Visibility.Visible
            : Visibility.Collapsed;
        FillContextGroup.Visibility = showsFill
            ? Visibility.Visible
            : Visibility.Collapsed;
        TextContextGroup.Visibility = showsText
            ? Visibility.Visible
            : Visibility.Collapsed;
        MosaicContextGroup.Visibility = showsMosaic
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (showsMosaic)
        {
            SetViewButtonState(MosaicTypeBlockButton, _mosaicType == ViewerMosaicType.Block);
            SetViewButtonState(MosaicTypeBlurButton, _mosaicType == ViewerMosaicType.Blur);
        }

        ContextToolName.Text = editsMosaic ? Strings.Viewer_Settings_SelectedMosaic : _editTool switch
        {
            ViewerEditTool.Pen => Strings.Viewer_Settings_Pen,
            ViewerEditTool.Arrow => Strings.Viewer_Settings_Arrow,
            ViewerEditTool.Line => Strings.Viewer_Settings_Line,
            ViewerEditTool.Rectangle => Strings.Viewer_Settings_Rectangle,
            ViewerEditTool.Ellipse => Strings.Viewer_Settings_Ellipse,
            ViewerEditTool.Text => Strings.Viewer_Settings_Text,
            ViewerEditTool.Mosaic => Strings.Viewer_Settings_Mosaic,
            ViewerEditTool.SeedFill => Strings.Viewer_Settings_SeedFill,
            ViewerEditTool.PixelSelect => Strings.Viewer_Tool_Selection,
            ViewerEditTool.Filter => Strings.Viewer_Settings_Filter,
            ViewerEditTool.Mask => Strings.Viewer_Settings_Mask,
            ViewerEditTool.BackgroundRemove => Strings.Viewer_Settings_BackgroundRemove,
            _ => string.Empty
        };
    }

    private void UpdateColorSwatches()
    {
        if (ColorSwatches is null)
        {
            return;
        }

        foreach (var child in ColorSwatches.Children.OfType<System.Windows.Controls.Button>())
        {
            var selected = child.Tag is string colorText &&
                System.Windows.Media.ColorConverter.ConvertFromString(colorText) is WpfColor color &&
                color.Equals(_selectedColor);
            child.BorderBrush = ThemeBrush(selected ? "ViewerAccentBrush" : "ViewerMutedBorderBrush");
            child.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
            child.Padding = selected ? new Thickness(1) : new Thickness(2);
        }
    }

    private void SetViewerStatus(string message)
    {
        StatusText.Text = message;
        AutomationProperties.SetName(StatusText, message);
    }

    private void ShowFolderLoadFailure(Exception ex)
    {
        FileCountText.Text = Strings.Viewer_ReadFailed;
        SetViewerStatus(string.Format(Strings.Viewer_Status_FolderUnreadable, ex.Message));
    }

    private static void SetViewButtonState(System.Windows.Controls.Button button, bool selected)
    {
        button.Background = selected ? ThemeBrush("ViewerAccentMutedBrush") : WpfBrushes.Transparent;
        button.Foreground = ThemeBrush(selected ? "ViewerAccentBrush" : "ViewerMutedTextBrush");
        button.BorderBrush = selected ? ThemeBrush("ViewerAccentBrush") : WpfBrushes.Transparent;
        button.BorderThickness = selected ? new Thickness(1, 1, 1, 2) : new Thickness(1);
        // Screen readers cannot see the highlight, so the state is also published as text.
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? Strings.Viewer_State_Selected : string.Empty);
    }

    // 현재 테마(Themes/*.xaml)의 색. 앱 리소스에 없으면(테스트 등) 투명으로 둔다.
    private static System.Windows.Media.Brush ThemeBrush(string key) =>
        System.Windows.Application.Current?.TryFindResource(key) as System.Windows.Media.Brush ?? WpfBrushes.Transparent;

    private void SelectFolderPath(string folderPath)
    {
        _isSelectingFolder = true;
        try
        {
            _ = FolderTreeNode.SelectPath(_folderNodes, folderPath);
        }
        finally
        {
            _isSelectingFolder = false;
        }
    }
}
