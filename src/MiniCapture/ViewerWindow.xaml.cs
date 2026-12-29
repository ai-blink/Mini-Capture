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

internal enum ViewerEditTool
{
    Pan,
    Select,
    PixelSelect,
    Rectangle,
    Ellipse,
    Mosaic,
    Text,
    Pen,
    Arrow,
    Line,
    SeedFill,
    Mask,
    BackgroundRemove,
    ZoomIn,
    ZoomOut,
    PixelPen,
    Filter
}

// 크기 조절 핸들이 움직이는 변. -1 = 왼쪽/위, 0 = 고정, 1 = 오른쪽/아래.
internal readonly record struct ResizeEdges(int Horizontal, int Vertical);

internal enum ViewerMosaicType
{
    Block,
    Blur
}

internal enum ViewerAnnotationKind
{
    Rectangle,
    Ellipse,
    Text,
    Pen,
    Arrow,
    Mosaic,
    Line
}

internal enum ViewerFileSortColumn
{
    Name,
    ModifiedDate,
    Type,
    Size
}

public partial class ViewerWindow : Window
{
    private static readonly SemaphoreSlim ImageDecodeGate = new(1, 1);
    private const double MinZoom = 0.1;
    private const double MaxZoom = 8.0;
    private const double ZoomStep = 1.25;
    private const int MaxUndoSnapshots = 20;
    private const int FilePopulateBatchSize = 160;
    internal const int MaxIconViewFiles = 300;
    private const double MinStoredViewerWidth = 980;
    private const double MinStoredViewerHeight = 580;
    private const double MaxStoredPanelWidth = 1200;
    private const int MaxStoredImageViewStates = 200;

    private sealed record ViewerIndexSnapshot(
        ObservableCollection<FolderTreeNode> FolderNodes,
        string? TargetPath,
        string TargetFolder);

    // 편집 동작 직전 상태. 이미지는 frozen이라 참조를 공유하고, 주석은 화면 요소 없이 복제해 둔다.
    private sealed record EditSnapshot(BitmapSource Image, IReadOnlyList<EditableAnnotation> Annotations, IReadOnlyList<ImageLayer> Layers);

    internal sealed class EditableAnnotation
    {
        // 복제(되돌리기 스냅샷)해도 유지되는 식별자. 꺾은선이 붙은 도형을 이 값으로 가리킨다.
        public Guid Id { get; init; } = Guid.NewGuid();

        public ViewerAnnotationKind Kind { get; init; }

        public WpfColor Color { get; init; }

        public double StrokeThickness { get; init; }

        public WpfRect PixelBounds { get; set; }

        public List<WpfPoint> PixelPoints { get; } = new();

        public string Text { get; set; } = string.Empty;

        // 꺾은선(Line) 전용. 닫힘·점선·둥근 끝.
        public bool IsClosed { get; set; }

        // 채우기: 사각형·타원·닫힌 꺾은선. 색이 null이면 선 색을 따른다. 알파는 0~255.
        public bool IsFilled { get; set; }

        public WpfColor? FillColor { get; set; }

        public byte FillAlpha { get; set; } = DefaultFillAlpha;

        public const byte DefaultFillAlpha = 72;

        public bool IsDashed { get; set; }

        public bool IsRoundCap { get; set; } = true;

        // 선분마다 하나. 개수 = 열린 선은 점 수 - 1, 닫힌 도형은 점 수(마지막 점 → 시작점 포함).
        public List<LineSegmentShape> Segments { get; } = new();

        // 꼭짓점마다 하나(PixelPoints와 같은 순서). null이면 어느 도형에도 붙지 않은 점.
        public List<LineAnchor?> Anchors { get; } = new();

        public bool HasAnchors => Anchors.Any(anchor => anchor is not null);

        public void EnsureAnchors()
        {
            while (Anchors.Count < PixelPoints.Count)
            {
                Anchors.Add(null);
            }

            if (Anchors.Count > PixelPoints.Count)
            {
                Anchors.RemoveRange(PixelPoints.Count, Anchors.Count - PixelPoints.Count);
            }
        }

        public void ClearAnchors() => Anchors.Clear();

        public int SegmentCount => PixelPoints.Count < 2 ? 0 : IsClosed ? PixelPoints.Count : PixelPoints.Count - 1;

        public (WpfPoint Start, WpfPoint End) GetSegmentEnds(int segmentIndex) =>
            (PixelPoints[segmentIndex], PixelPoints[(segmentIndex + 1) % PixelPoints.Count]);

        // 선분(segmentIndex) 위에 꼭짓점을 하나 넣어 두 선분으로 나눈다. 닫는 선분(마지막 → 시작점)이면 목록 끝에 붙는다.
        // 나뉜 두 선분은 원래 모드·제어점 수를 물려받고 곡선 변위는 0으로 시작한다(곡선이었다면 점을 지나는 꺾임이 된다).
        public void InsertVertex(int segmentIndex, WpfPoint point)
        {
            EnsureSegments();
            EnsureAnchors();
            var original = Segments[segmentIndex];
            PixelPoints.Insert(segmentIndex + 1, point);
            Anchors.Insert(segmentIndex + 1, null);
            Segments[segmentIndex] = LineSegmentShape.Create(original.ControlCount, original.Mode);
            Segments.Insert(segmentIndex + 1, LineSegmentShape.Create(original.ControlCount, original.Mode));
        }

        // 열린 선의 마지막 점과 시작점을 잇는 변을 더해 닫힌 도형으로 만든다. 점이 3개 미만이거나 이미 닫혀 있으면 false.
        public bool CloseShape()
        {
            if (IsClosed || PixelPoints.Count < 3)
            {
                return false;
            }

            IsClosed = true;
            EnsureSegments();
            EnsureAnchors();
            return true;
        }

        // 열린 선은 2점, 닫힌 도형은 3점이 최소다.
        public bool CanRemoveVertex() => PixelPoints.Count > (IsClosed ? 3 : 2);

        // 꼭짓점을 지우고 이웃한 두 선분을 하나로 합친다(합쳐진 선분은 변위 0). 끝점이면 그쪽 선분만 사라진다.
        public bool RemoveVertex(int index)
        {
            if (!CanRemoveVertex() || index < 0 || index >= PixelPoints.Count)
            {
                return false;
            }

            EnsureSegments();
            EnsureAnchors();
            var last = PixelPoints.Count - 1;
            if (!IsClosed && index == 0)
            {
                Segments.RemoveAt(0);
            }
            else if (!IsClosed && index == last)
            {
                Segments.RemoveAt(Segments.Count - 1);
            }
            else
            {
                var previous = (index - 1 + PixelPoints.Count) % PixelPoints.Count;
                var reference = Segments[previous];
                Segments[previous] = LineSegmentShape.Create(reference.ControlCount, reference.Mode);
                Segments.RemoveAt(index);
            }

            PixelPoints.RemoveAt(index);
            Anchors.RemoveAt(index);
            EnsureSegments();
            return true;
        }

        // 점이 늘거나 줄어도 선분 모양 목록이 항상 선분 수와 맞도록 보정한다.
        public void EnsureSegments()
        {
            while (Segments.Count < SegmentCount)
            {
                Segments.Add(LineSegmentShape.Create());
            }

            if (Segments.Count > SegmentCount)
            {
                Segments.RemoveRange(SegmentCount, Segments.Count - SegmentCount);
            }
        }

        public ViewerMosaicType MosaicType { get; set; }

        public int MosaicBlockSize { get; set; }

        // 원본 이미지에서 계산한 모자이크 조각 캐시. 키(영역·종류·크기·원본)가 바뀌면 다시 만든다.
        public BitmapSource? MosaicPatch { get; set; }

        public object? MosaicPatchKey { get; set; }

        public FrameworkElement? Element { get; set; }

        // 화면 요소(Element)는 복제하지 않는다. 복원할 때 다시 그린다. 모자이크 조각은 frozen이라 공유한다.
        public EditableAnnotation Clone()
        {
            var clone = new EditableAnnotation
            {
                Id = Id,
                Kind = Kind,
                Color = Color,
                StrokeThickness = StrokeThickness,
                PixelBounds = PixelBounds,
                Text = Text,
                IsClosed = IsClosed,
                IsFilled = IsFilled,
                FillColor = FillColor,
                FillAlpha = FillAlpha,
                IsDashed = IsDashed,
                IsRoundCap = IsRoundCap,
                MosaicType = MosaicType,
                MosaicBlockSize = MosaicBlockSize,
                MosaicPatch = MosaicPatch,
                MosaicPatchKey = MosaicPatchKey
            };
            clone.PixelPoints.AddRange(PixelPoints);
            clone.Segments.AddRange(Segments.Select(segment => segment.Clone()));
            clone.Anchors.AddRange(Anchors);
            return clone;
        }
    }

    private readonly ObservableCollection<CaptureImageFile> _files = new();
    private readonly List<EditableAnnotation> _annotations = new();
    private readonly List<WpfPoint> _penPoints = new();
    // 꺾은선 도구로 클릭해 찍는 중인 점(화면 좌표). 비어 있으면 그리는 중이 아니다.
    private readonly List<WpfPoint> _linePoints = new();
    // _linePoints와 같은 순서. 점을 찍을 때 도형 연결점에 붙었으면 그 정보, 아니면 null.
    private readonly List<LineAnchor?> _linePointAnchors = new();
    // 꺾은선 도구를 쓰는 동안 커서가 붙을 연결점을 보여 주는 표시.
    private WpfShape? _lineSnapMarker;
    // 채우기 도구 상태(새 객체에 쓰이고, 객체를 선택하면 그 값으로 바뀐다). 색이 null이면 선 색을 따른다.
    private bool _fillOn;
    private WpfColor? _fillColor;
    private byte _fillAlpha = EditableAnnotation.DefaultFillAlpha;
    private bool _isSyncingFillOptions;
    private bool _lineDashed;
    private bool _lineRoundCap = true;
    private bool _isSyncingLineOptions;
    // 켜면 선택된 꺾은선에서 선분 클릭 = 점 추가, 점 클릭 = 삭제. 끄면 클릭은 선택·선분 고르기만 한다.
    private bool _lineVertexEdit;
    // 선택한 꺾은선에서 고른 선분(-1 = 선분 미선택)과 방향키로 움직일 안쪽 제어점 번호.
    private int _selectedSegment = -1;
    private int _activeControlPoint;
    private bool _isDraggingControlPoint;
    private readonly List<WpfShape> _controlHandles = new();
    private WpfPath? _segmentHighlight;
    // 크기 조절을 시작할 때의 선분 모양(변위를 시작값에 비례해 늘리고 줄이려고 보관).
    private List<LineSegmentShape> _annotationStartSegments = new();
    private readonly EditHistory<EditSnapshot> _editHistory = new(MaxUndoSnapshots);
    // 연속 입력(텍스트 타이핑·모자이크 크기 슬라이더)을 한 동작으로 묶는 키. 같은 키가 이어지면 새 스냅샷을 쌓지 않는다.
    private object? _undoCoalesceKey;
    // 이동·크기 변경 드래그를 시작할 때 잡은 직전 상태. 실제로 바뀌었을 때만 히스토리에 넣는다.
    private EditSnapshot? _dragStartSnapshot;
    private readonly DispatcherTimer _viewStateSaveTimer;
    private CancellationTokenSource? _imageLoadCancellation;
    private CancellationTokenSource? _loadCancellation;
    private ObservableCollection<FolderTreeNode> _folderNodes = new();
    private BitmapSource? _editableImage;
    private WpfShape? _previewShape;
    private WpfPath? _cropPreviewMask;
    private WpfRectangle? _cropPreviewFrame;
    private WpfRectangle? _pixelSelectionFrame;
    private readonly List<WpfRectangle> _resizeHandles = new();
    private ResizeEdges _activeResizeEdges;
    private WpfRectangle? _selectionFrame;
    private EditableAnnotation? _selectedAnnotation;
    // 그리기 도구에서 누른 객체. 놓을 때 클릭(거의 안 움직임)이면 이 객체를 선택한다.
    private EditableAnnotation? _pressedAnnotation;
    private string? _pendingPath;
    private string? _currentFolderPath;
    private string? _lastSavedPath;
    private CaptureImageFile? _currentFile;
    private ViewerEditTool _editTool = ViewerEditTool.Pan;
    private bool _fitMode = true;
    private bool _isDirty;
    private bool _isDrawing;
    private bool _isExternalFolder;
    private bool _isLoadingSelection;
    private bool _isCropMode;
    private bool _isSelectingFolder;
    private bool _isUpdatingCropControls;
    private bool _isPanning;
    private bool _isResizingAnnotation;
    private bool _isMovingAnnotation;
    private bool _isMovingPixelSelection;
    private bool _isRestoringImageViewState;
    private bool _isUpdatingZoomSlider;
    private bool _spacePanActive;
    private int _activeFolderFileCount;
    private WpfPoint _annotationDragStartPoint;
    private WpfRect _annotationStartBounds;
    private List<WpfPoint> _annotationStartPoints = new();
    private WpfPoint _drawStartPoint;
    private WpfPoint _panStartPoint;
    private Int32Rect? _pixelSelection;
    private Int32Rect _pixelSelectionStartRect;
    private double _panStartHorizontalOffset;
    private double _panStartVerticalOffset;
    private WpfColor _selectedColor = WpfColor.FromRgb(239, 68, 68);
    private double _strokeThickness = 4.0;
    private int _mosaicBlockSize = 14;
    private ViewerMosaicType _mosaicType = ViewerMosaicType.Block;
    private double _zoom = 1.0;
    private ExplorerViewMode _viewMode = ExplorerViewMode.Details;
    private ViewerFileSortColumn _fileSortColumn = ViewerFileSortColumn.ModifiedDate;
    private ListSortDirection _fileSortDirection = ListSortDirection.Descending;

    public ViewerWindow(string? imagePath)
    {
        InitializeComponent();
        AskUnsavedEdits = ShowUnsavedEditsDialog;
        AskHiddenAnnotations = ShowHiddenAnnotationsDialog;
        _pendingPath = imagePath;
        FileList.ItemsSource = _files;
        _viewStateSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _viewStateSaveTimer.Tick += OnViewStateSaveTimerTick;
        ApplyStoredViewerLayout();
        UpdateToolButtons();
        UpdateColorSwatches();
        BuildFillSwatches();
        InitializeSeedFill();
    }

    public void OpenImage(string? imagePath)
    {
        if (TryOpenImageFromCurrentFolder(imagePath))
        {
            RestoreAndActivate();
            return;
        }

        _pendingPath = imagePath;
        _ = RefreshIndexAsync();
        RestoreAndActivate();
    }

    public void RestoreAndActivate()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>
    /// A capture was saved while the viewer is open: list it if it belongs to the displayed folder,
    /// without changing the selection or taking focus (the user may be editing another image).
    /// </summary>
    public void NotifyFileSaved(string path)
    {
        _ = TryAddFileFromCurrentFolder(path, out _);
        if (IsDateModeActive)
        {
            RefreshDateView();
        }
    }

    private bool TryAddFileFromCurrentFolder(string? imagePath, out CaptureImageFile? file)
    {
        file = null;
        if (!CanIncrementallyOpenImage(_currentFolderPath, imagePath) ||
            !CaptureFileIndex.TryCreateOpenCandidate(imagePath, out var imageFile) ||
            imageFile is null)
        {
            return false;
        }

        file = FindFile(imagePath);
        if (file is null)
        {
            _files.Insert(GetSortedFileInsertIndex(imageFile), imageFile);
            _activeFolderFileCount = _files.Count;
            FileCountText.Text = string.Format(Strings.Viewer_FileCount, _files.Count);
            UpdateNavigationButtons();
            file = imageFile;
        }
        else
        {
            file.RefreshFromDisk();
            MoveFileToSortedPosition(file);
        }

        return true;
    }

    private bool TryOpenImageFromCurrentFolder(string? imagePath)
    {
        if (!TryAddFileFromCurrentFolder(imagePath, out var file) || file is null)
        {
            return false;
        }

        if (!string.Equals(_currentFile?.Path, file.Path, StringComparison.OrdinalIgnoreCase))
        {
            SelectFile(file);
        }

        return true;
    }

    internal static bool CanIncrementallyOpenImage(string? currentFolderPath, string? imagePath) =>
        CaptureFileIndex.IsOpenCandidatePath(imagePath) &&
        IsSameFolderSelection(currentFolderPath, IOPath.GetDirectoryName(imagePath));

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateSaveButtons();
        await RefreshIndexAsync();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!ConfirmClose())
        {
            e.Cancel = true;
            return;
        }

        FlushCurrentImageViewState();
        SaveViewerLayout();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewStateSaveTimer.Stop();
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = null;
        _imageLoadCancellation?.Cancel();
        _imageLoadCancellation?.Dispose();
        _imageLoadCancellation = null;
        base.OnClosed(e);
    }

}
