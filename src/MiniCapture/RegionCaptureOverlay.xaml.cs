using MiniCapture.Resources;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DrawingRectangle = System.Drawing.Rectangle;
using System.Windows.Controls;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

public partial class RegionCaptureOverlay : Window
{
    private const int MinimumSelectionSize = 3;

    private readonly ImageSource? _frozenPreview;
    private WpfPoint? _dragStart;
    private Matrix _fromDevice = Matrix.Identity;
    private Matrix _toDevice = Matrix.Identity;
    private WpfRect _virtualBoundsDip;
    private DrawingRectangle _virtualBounds;

    // Adjust stage (UX rework S3b): after a drag the selection stays editable (keys, X/Y/W/H fields, 16x lens).
    private const int LensCells = 10;
    private const double LensCellDip = 10;
    private bool _adjustEnabled;
    private bool _adjusting;
    private DrawingRectangle _adjustRect; // device pixels relative to the virtual-screen origin
    private ImageSource? _lensSource;
    private ImageBrush? _lensBrush;
    private WpfPoint? _reselectStart;

    // Handle selection (UX rework: drag handles + fine control of the selected handle).
    private enum AdjustDragKind
    {
        None,
        Body,
        Edges
    }

    private const double HandleHitRadius = 10;
    private const double HandleDrawSize = 9;
    private ResizeEdges? _selectedEdges; // null = the whole region is selected (arrows/buttons move it)
    private AdjustDragKind _adjustDragKind;
    private ResizeEdges _adjustDragEdges;
    private WpfPoint _adjustDragStartDevice;
    private DrawingRectangle _adjustDragStartRect;
    private readonly Dictionary<ResizeEdges, System.Windows.Shapes.Rectangle> _adjustHandles = new();
    private int _adjustStep = 1;
    private bool _panelOnLeft; // fixed bottom corner: right by default, left only while the selection would be covered
    private WpfPoint? _panelUserPosition; // set when the user drags the panel by its grip; stops automatic placement

    public DrawingRectangle? SelectedRegion { get; private set; }

    /// <summary>Open directly in the adjust stage ("영역 지정") instead of waiting for a drag.</summary>
    public bool StartInAdjust { get; set; }

    /// <summary>Last confirmed region (absolute device pixels), offered as the starting rectangle and by the "지난번" button.</summary>
    public DrawingRectangle? LastRegion { get; set; }

    public RegionCaptureOverlay()
    {
        InitializeComponent();
    }

    public RegionCaptureOverlay(ImageSource frozenPreview)
        : this()
    {
        _frozenPreview = frozenPreview;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _virtualBounds = ScreenCaptureService.GetVirtualScreenBounds();
        var source = PresentationSource.FromVisual(this);
        _fromDevice = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        _toDevice = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        _virtualBoundsDip = DeviceRectangleToDip(_virtualBounds);

        Left = _virtualBoundsDip.Left;
        Top = _virtualBoundsDip.Top;
        Width = _virtualBoundsDip.Width;
        Height = _virtualBoundsDip.Height;

        if (_frozenPreview is not null)
        {
            OverlayCanvas.Background = new ImageBrush(_frozenPreview)
            {
                Stretch = Stretch.Fill
            };
            HintText.Text = Strings.Overlay_RegionHintFrozen;
        }

        Activate();
        Focus();
        StartKeyboardCutout();
        if (StartInAdjust)
        {
            // After layout, so the panel can be positioned against the real canvas size.
            Dispatcher.BeginInvoke(new Action(() => BeginAdjusting(StartRectangle())), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private DrawingRectangle StartRectangle()
    {
        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        var relative = LastRegion is { } last
            ? RegionAdjustMath.Clamp(last.X - _virtualBounds.Left, last.Y - _virtualBounds.Top, last.Width, last.Height, bounds)
            : RegionAdjustMath.Clamp((bounds.Width - 480) / 2, (bounds.Height - 320) / 2, 480, 320, bounds);
        return new DrawingRectangle(relative.X + _virtualBounds.Left, relative.Y + _virtualBounds.Top, relative.Width, relative.Height);
    }

    // On-screen preset buttons of the adjust stage (Tag = center | full | last); no modifier keys needed.
    private void OnAdjustPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag })
        {
            return;
        }

        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        ApplyAdjustFields();
        _adjustRect = tag switch
        {
            "center" => RegionAdjustMath.Clamp((bounds.Width - _adjustRect.Width) / 2, (bounds.Height - _adjustRect.Height) / 2, _adjustRect.Width, _adjustRect.Height, bounds),
            "full" => bounds,
            _ when LastRegion is { } last => RegionAdjustMath.Clamp(last.X - _virtualBounds.Left, last.Y - _virtualBounds.Top, last.Width, last.Height, bounds),
            _ => _adjustRect
        };
        RefreshAdjust(forceFields: true);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var settings = MiniCaptureSettingsStore.Load();
        _adjustEnabled = settings.RegionAdjustAfterSelect;
        NativeWindowApi.TrySetCaptureExclusion(
            new WindowInteropHelper(this).Handle,
            settings.CaptureUiExcludedFromCapture);
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_adjusting)
        {
            if (!IsInsideAdjustPanel(e.OriginalSource))
            {
                // Clicks elsewhere (e.g. on an on-screen keyboard that sits over this overlay) must not touch the
                // selection; only a real drag restarts it (see OnMouseMove).
                var position = e.GetPosition(OverlayCanvas);
                if (TryBeginAdjustDrag(position))
                {
                    Mouse.Capture(this);
                    e.Handled = true;
                    return;
                }

                _reselectStart = position;
                Mouse.Capture(this);
                e.Handled = true;
            }

            return;
        }

        _dragStart = e.GetPosition(OverlayCanvas);
        HintText.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        UpdateSelection(_dragStart.Value, _dragStart.Value);
        Mouse.Capture(this);
        e.Handled = true;
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_adjusting)
        {
            if (_adjustDragKind != AdjustDragKind.None)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    UpdateAdjustDrag(e.GetPosition(OverlayCanvas));
                }
                else
                {
                    EndAdjustDrag();
                }

                e.Handled = true;
                return;
            }

            if (_reselectStart is null)
            {
                UpdateAdjustHoverCursor(e.GetPosition(OverlayCanvas));
            }

            if (_reselectStart is { } pending && e.LeftButton == MouseButtonState.Pressed &&
                (e.GetPosition(OverlayCanvas) - pending).Length >= MinimumSelectionSize)
            {
                _reselectStart = null;
                EndAdjusting();
                _dragStart = pending;
                HintText.Visibility = Visibility.Collapsed;
                SelectionBorder.Visibility = Visibility.Visible;
                UpdateSelection(pending, e.GetPosition(OverlayCanvas));
                e.Handled = true;
            }

            if (_adjusting)
            {
                return;
            }
        }

        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        UpdateSelection(start, e.GetPosition(OverlayCanvas));
        e.Handled = true;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_adjustDragKind != AdjustDragKind.None)
        {
            EndAdjustDrag();
            e.Handled = true;
            return;
        }

        if (_reselectStart is not null)
        {
            _reselectStart = null;
            Mouse.Capture(null);
            e.Handled = true;
            return;
        }

        if (_dragStart is not { } start)
        {
            return;
        }

        Mouse.Capture(null);
        var selected = ToScreenRectangle(start, e.GetPosition(OverlayCanvas));
        if (selected.Width < MinimumSelectionSize || selected.Height < MinimumSelectionSize)
        {
            Cancel();
            return;
        }

        // Adjust stage: when enabled in settings, or when Shift is held while releasing.
        if (_adjustEnabled || (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
        {
            BeginAdjusting(selected);
            e.Handled = true;
            return;
        }

        SelectedRegion = selected;
        DialogResult = true;
        Close();
        e.Handled = true;
    }

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
            return;
        }

        if (!_adjusting)
        {
            return;
        }

        var inTextBox = e.OriginalSource is System.Windows.Controls.TextBox;
        if (key == Key.Enter)
        {
            if (inTextBox)
            {
                CommitAdjustFields();
            }
            else
            {
                ConfirmAdjust();
            }

            e.Handled = true;
            return;
        }

        if (inTextBox)
        {
            return;
        }

        var step = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 10 : _adjustStep;
        var resize = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        var (dx, dy) = key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            Key.Down => (0, step),
            _ => (0, 0)
        };
        if (dx == 0 && dy == 0)
        {
            return;
        }

        NudgeAdjust(dx, dy, resize);
        e.Handled = true;
    }

    private void NudgeAdjust(int dx, int dy, bool resize, bool wholeRegion = false)
    {
        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        ApplyAdjustFields(); // keep a value that was typed but not committed yet
        if (resize)
        {
            _adjustRect = RegionAdjustMath.Resize(_adjustRect, dx, dy, bounds);
        }
        else if (!wholeRegion && _selectedEdges is { } edges)
        {
            _adjustRect = RegionAdjustMath.MoveEdges(_adjustRect, edges.Horizontal, edges.Vertical, dx, dy, bounds);
        }
        else
        {
            _adjustRect = RegionAdjustMath.Move(_adjustRect, dx, dy, bounds);
        }

        RefreshAdjust(forceFields: true);
    }

    // On-screen buttons (no Shift/Alt needed): Tag = "move:dx,dy" (selected edge or whole region), "pos:dx,dy" (whole region) or "size:dw,dh", scaled by the 1px/10px step. Hold-repeat buttons raise this repeatedly.
    private void OnAdjustNudgeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag })
        {
            return;
        }

        var parts = tag.Split(':', ',');
        if (parts.Length != 3 || !int.TryParse(parts[1], out var x) || !int.TryParse(parts[2], out var y))
        {
            return;
        }

        NudgeAdjust(x * _adjustStep, y * _adjustStep, resize: parts[0] == "size", wholeRegion: parts[0] == "pos");
    }

    private void OnAdjustStepClick(object sender, RoutedEventArgs e)
    {
        _adjustStep = _adjustStep == 1 ? 10 : 1;
        AdjustStepButton.Content = $"{_adjustStep}px";
        foreach (var button in FindHoldRepeatButtons(AdjustPanel))
        {
            button.Accelerate = _adjustStep == 1; // only fine steps speed up while held
        }
    }

    private static IEnumerable<HoldRepeatButton> FindHoldRepeatButtons(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is HoldRepeatButton button)
            {
                yield return button;
            }

            foreach (var nested in FindHoldRepeatButtons(child))
            {
                yield return nested;
            }
        }
    }

    private void OnPanelGripDrag(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        var current = _panelUserPosition ?? new WpfPoint(System.Windows.Controls.Canvas.GetLeft(AdjustPanel), System.Windows.Controls.Canvas.GetTop(AdjustPanel));
        _panelUserPosition = new WpfPoint(
            Math.Clamp(current.X + e.HorizontalChange, 0, Math.Max(0, OverlayCanvas.ActualWidth - AdjustPanel.ActualWidth)),
            Math.Clamp(current.Y + e.VerticalChange, 0, Math.Max(0, OverlayCanvas.ActualHeight - AdjustPanel.ActualHeight)));
        RefreshAdjust();
    }

    private void OnPanelResetClick(object sender, RoutedEventArgs e)
    {
        _panelUserPosition = null;
        RefreshAdjust();
    }

    // ---- adjust stage -------------------------------------------------------------------------

    private bool IsInsideAdjustPanel(object? source)
    {
        var node = source as DependencyObject;
        while (node is not null)
        {
            if (ReferenceEquals(node, AdjustPanel))
            {
                return true;
            }

            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return false;
    }

    private void BeginAdjusting(DrawingRectangle selectedScreen)
    {
        _dragStart = null;
        _adjusting = true;
        _adjustRect = new DrawingRectangle(selectedScreen.X - _virtualBounds.Left, selectedScreen.Y - _virtualBounds.Top, selectedScreen.Width, selectedScreen.Height);
        HintText.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        AdjustPanel.Visibility = Visibility.Visible;
        AdjustLastButton.IsEnabled = LastRegion is not null;
        _selectedEdges = null;
        EnsureHandles();
        Cursor = System.Windows.Input.Cursors.Arrow;
        RefreshAdjust();
        Focus();
    }

    private void EndAdjusting()
    {
        if (!_adjusting)
        {
            return;
        }

        _adjusting = false;
        _adjustDragKind = AdjustDragKind.None;
        foreach (var handle in _adjustHandles.Values)
        {
            handle.Visibility = Visibility.Collapsed;
        }

        AdjustPanel.Visibility = Visibility.Collapsed;
        Cursor = System.Windows.Input.Cursors.Cross;
    }

    private void RefreshAdjust(bool forceFields = false)
    {
        var topLeft = _fromDevice.Transform(new WpfPoint(_adjustRect.Left, _adjustRect.Top));
        var bottomRight = _fromDevice.Transform(new WpfPoint(_adjustRect.Right, _adjustRect.Bottom));
        System.Windows.Controls.Canvas.SetLeft(SelectionBorder, topLeft.X);
        System.Windows.Controls.Canvas.SetTop(SelectionBorder, topLeft.Y);
        SelectionBorder.Width = Math.Max(1, bottomRight.X - topLeft.X);
        SelectionBorder.Height = Math.Max(1, bottomRight.Y - topLeft.Y);

        void Put(System.Windows.Controls.TextBox box, int value)
        {
            if (forceFields || !box.IsKeyboardFocusWithin)
            {
                box.Text = value.ToString();
            }
        }

        Put(AdjustXBox, _adjustRect.X);
        Put(AdjustYBox, _adjustRect.Y);
        Put(AdjustWBox, _adjustRect.Width);
        Put(AdjustHBox, _adjustRect.Height);

        RefreshHandles(topLeft, bottomRight);

        // The panel is fixed to a bottom corner (hops sideways only to stay off the selection); a dragged panel keeps the user's position.
        AdjustPanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var panelSize = AdjustPanel.DesiredSize;
        var canvasSize = new System.Windows.Size(OverlayCanvas.ActualWidth, OverlayCanvas.ActualHeight);
        var (cornerAt, onLeft) = RegionPanelPlacement.Choose(new WpfRect(topLeft, bottomRight), panelSize, canvasSize, _panelOnLeft);
        _panelOnLeft = onLeft;
        var panelAt = _panelUserPosition ?? cornerAt;
        System.Windows.Controls.Canvas.SetLeft(AdjustPanel, panelAt.X);
        System.Windows.Controls.Canvas.SetTop(AdjustPanel, panelAt.Y);

        // The lens follows the edge being adjusted: the selected handle's point, else the top-left corner.
        var focus = _selectedEdges is { } selected
            ? new WpfPoint(
                selected.Horizontal switch { < 0 => _adjustRect.Left, > 0 => _adjustRect.Right - 1, _ => _adjustRect.Left + (_adjustRect.Width / 2) },
                selected.Vertical switch { < 0 => _adjustRect.Top, > 0 => _adjustRect.Bottom - 1, _ => _adjustRect.Top + (_adjustRect.Height / 2) })
            : new WpfPoint(_adjustRect.Left, _adjustRect.Top);
        UpdateLens((int)focus.X, (int)focus.Y);
    }

    private void ApplyAdjustFields()
    {
        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        int Parse(System.Windows.Controls.TextBox box, int fallback) => int.TryParse(box.Text, out var value) ? value : fallback;
        _adjustRect = RegionAdjustMath.Clamp(
            Parse(AdjustXBox, _adjustRect.X),
            Parse(AdjustYBox, _adjustRect.Y),
            Parse(AdjustWBox, _adjustRect.Width),
            Parse(AdjustHBox, _adjustRect.Height),
            bounds);
    }

    private void CommitAdjustFields()
    {
        ApplyAdjustFields();
        Keyboard.ClearFocus();
        Focus();
        RefreshAdjust(forceFields: true);
    }

    private void ConfirmAdjust()
    {
        if (!_adjusting)
        {
            return;
        }

        SelectedRegion = new DrawingRectangle(_adjustRect.X + _virtualBounds.Left, _adjustRect.Y + _virtualBounds.Top, _adjustRect.Width, _adjustRect.Height);
        DialogResult = true;
        Close();
    }

    private void OnAdjustConfirmClick(object sender, RoutedEventArgs e)
    {
        CommitAdjustFields();
        ConfirmAdjust();
    }

    private void OnAdjustCancelClick(object sender, RoutedEventArgs e) => Cancel();

    // Lens centred on a device pixel (relative to the virtual-screen origin); the grid marks single pixels.
    private void UpdateLens(int deviceX, int deviceY)
    {
        if (_lensSource is null)
        {
            if (_frozenPreview is not null)
            {
                _lensSource = _frozenPreview;
            }
            else
            {
                using var snapshot = ScreenCaptureService.CaptureSnapshot();
                _lensSource = snapshot.CreatePreviewSource(); // an independent copy; the snapshot's bitmap is freed here
            }
        }

        if (_lensSource is null || _virtualBounds.Width <= 0 || _virtualBounds.Height <= 0)
        {
            return;
        }

        if (_lensBrush is null)
        {
            _lensBrush = new ImageBrush(_lensSource) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox };
            Lens.Background = _lensBrush;
            BuildLensGrid();
        }

        var width = (double)LensCells / _virtualBounds.Width;
        var height = (double)LensCells / _virtualBounds.Height;
        _lensBrush.Viewbox = new WpfRect(((deviceX + 0.5) / _virtualBounds.Width) - (width / 2), ((deviceY + 0.5) / _virtualBounds.Height) - (height / 2), width, height);
    }

    private void BuildLensGrid()
    {
        var inner = Lens.Width - (Lens.BorderThickness.Left * 2);
        var line = new SolidColorBrush(System.Windows.Media.Color.FromArgb(70, 255, 255, 255));
        for (var i = 0; i <= LensCells; i++)
        {
            var position = (i * LensCellDip) + ((inner - (LensCells * LensCellDip)) / 2);
            LensGrid.Children.Add(new System.Windows.Shapes.Rectangle { Width = 1, Height = inner, Fill = line, Margin = new Thickness(position, 0, 0, 0) });
            LensGrid.Children.Add(new System.Windows.Shapes.Rectangle { Width = inner, Height = 1, Fill = line, Margin = new Thickness(0, position, 0, 0) });
        }

        // Centre pixel (the one being adjusted).
        var centre = (inner - LensCellDip) / 2;
        LensGrid.Children.Add(new System.Windows.Shapes.Rectangle
        {
            Width = LensCellDip,
            Height = LensCellDip,
            Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 61, 203)),
            StrokeThickness = 1.5,
            Margin = new Thickness(centre, centre, 0, 0)
        });
    }

    private void UpdateSelection(WpfPoint start, WpfPoint end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var width = Math.Abs(end.X - start.X);
        var height = Math.Abs(end.Y - start.Y);

        System.Windows.Controls.Canvas.SetLeft(SelectionBorder, left);
        System.Windows.Controls.Canvas.SetTop(SelectionBorder, top);
        SelectionBorder.Width = width;
        SelectionBorder.Height = height;
    }

    private DrawingRectangle ToScreenRectangle(WpfPoint start, WpfPoint end)
    {
        var leftDip = _virtualBoundsDip.Left + Math.Min(start.X, end.X);
        var topDip = _virtualBoundsDip.Top + Math.Min(start.Y, end.Y);
        var rightDip = _virtualBoundsDip.Left + Math.Max(start.X, end.X);
        var bottomDip = _virtualBoundsDip.Top + Math.Max(start.Y, end.Y);

        var topLeft = _toDevice.Transform(new WpfPoint(leftDip, topDip));
        var bottomRight = _toDevice.Transform(new WpfPoint(rightDip, bottomDip));
        var left = (int)Math.Round(topLeft.X);
        var top = (int)Math.Round(topLeft.Y);
        var right = (int)Math.Round(bottomRight.X);
        var bottom = (int)Math.Round(bottomRight.Y);
        return new DrawingRectangle(left, top, right - left, bottom - top);
    }

    private WpfRect DeviceRectangleToDip(DrawingRectangle rectangle)
    {
        var topLeft = _fromDevice.Transform(new WpfPoint(rectangle.Left, rectangle.Top));
        var bottomRight = _fromDevice.Transform(new WpfPoint(rectangle.Right, rectangle.Bottom));
        return new WpfRect(topLeft, bottomRight);
    }

    private void Cancel()
    {
        Mouse.Capture(null);
        DialogResult = false;
        Close();
    }

    // ---- drag handles -------------------------------------------------------------------------

    private static readonly ResizeEdges[] AllHandles =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1, 0), new(1, 0),
        new(-1, 1), new(0, 1), new(1, 1)
    ];

    private void EnsureHandles()
    {
        if (_adjustHandles.Count > 0)
        {
            return;
        }

        foreach (var edges in AllHandles)
        {
            var handle = new System.Windows.Shapes.Rectangle
            {
                Width = HandleDrawSize,
                Height = HandleDrawSize,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 127, 120)),
                StrokeThickness = 1.5,
                Fill = System.Windows.Media.Brushes.White,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _adjustHandles[edges] = handle;
            OverlayCanvas.Children.Add(handle);
        }
    }

    private WpfPoint HandlePosition(ResizeEdges edges, WpfPoint topLeft, WpfPoint bottomRight) => new(
        edges.Horizontal switch { < 0 => topLeft.X, > 0 => bottomRight.X, _ => (topLeft.X + bottomRight.X) / 2 },
        edges.Vertical switch { < 0 => topLeft.Y, > 0 => bottomRight.Y, _ => (topLeft.Y + bottomRight.Y) / 2 });

    private void RefreshHandles(WpfPoint topLeft, WpfPoint bottomRight)
    {
        foreach (var (edges, handle) in _adjustHandles)
        {
            var center = HandlePosition(edges, topLeft, bottomRight);
            System.Windows.Controls.Canvas.SetLeft(handle, center.X - (HandleDrawSize / 2));
            System.Windows.Controls.Canvas.SetTop(handle, center.Y - (HandleDrawSize / 2));
            var selected = _selectedEdges is { } chosen && chosen == edges;
            handle.Fill = selected ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(230, 51, 143)) : System.Windows.Media.Brushes.White;
            handle.Visibility = _adjusting ? Visibility.Visible : Visibility.Collapsed;
        }

        AdjustSelectionText.Text = _selectedEdges is { } sel
            ? $"{Strings.Overlay_Selected}: {HandleGlyph(sel)}"
            : $"{Strings.Overlay_Selected}: {Strings.Overlay_WholeRegion}";
    }

    private static string HandleGlyph(ResizeEdges e) => (e.Horizontal, e.Vertical) switch
    {
        (-1, -1) => "\u2196",
        (0, -1) => "\u25B2",
        (1, -1) => "\u2197",
        (-1, 0) => "\u25C0",
        (1, 0) => "\u25B6",
        (-1, 1) => "\u2199",
        (0, 1) => "\u25BC",
        _ => "\u2198"
    };

    private ResizeEdges? HitTestHandle(WpfPoint position)
    {
        var topLeft = _fromDevice.Transform(new WpfPoint(_adjustRect.Left, _adjustRect.Top));
        var bottomRight = _fromDevice.Transform(new WpfPoint(_adjustRect.Right, _adjustRect.Bottom));
        ResizeEdges? best = null;
        var bestDistance = HandleHitRadius;
        foreach (var edges in AllHandles)
        {
            var distance = (HandlePosition(edges, topLeft, bottomRight) - position).Length;
            if (distance <= bestDistance)
            {
                best = edges;
                bestDistance = distance;
            }
        }

        return best;
    }

    private bool IsInsideRegion(WpfPoint position)
    {
        var topLeft = _fromDevice.Transform(new WpfPoint(_adjustRect.Left, _adjustRect.Top));
        var bottomRight = _fromDevice.Transform(new WpfPoint(_adjustRect.Right, _adjustRect.Bottom));
        return new WpfRect(topLeft, bottomRight).Contains(position);
    }

    private bool TryBeginAdjustDrag(WpfPoint position)
    {
        ApplyAdjustFields(); // keep typed-but-uncommitted values before the drag snapshot is taken
        var hit = HitTestHandle(position);
        if (hit is { } edges)
        {
            _selectedEdges = edges;
            _adjustDragKind = AdjustDragKind.Edges;
            _adjustDragEdges = edges;
        }
        else if (IsInsideRegion(position))
        {
            _selectedEdges = null;
            _adjustDragKind = AdjustDragKind.Body;
        }
        else
        {
            return false;
        }

        // Leave any number box so arrow keys act on the selected handle instead of moving a text caret.
        Keyboard.ClearFocus();
        Focus();
        _adjustDragStartDevice = _toDevice.Transform(position);
        _adjustDragStartRect = _adjustRect;
        RefreshAdjust(forceFields: true);
        return true;
    }

    private void UpdateAdjustDrag(WpfPoint position)
    {
        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        var device = _toDevice.Transform(position);
        if (_adjustDragKind == AdjustDragKind.Body)
        {
            _adjustRect = RegionAdjustMath.Move(
                _adjustDragStartRect,
                (int)Math.Round(device.X - _adjustDragStartDevice.X),
                (int)Math.Round(device.Y - _adjustDragStartDevice.Y),
                bounds);
        }
        else
        {
            _adjustRect = RegionAdjustMath.SetEdges(
                _adjustDragStartRect,
                _adjustDragEdges.Horizontal,
                _adjustDragEdges.Vertical,
                (int)Math.Round(device.X),
                (int)Math.Round(device.Y),
                bounds);
        }

        RefreshAdjust(forceFields: true);
    }

    private void EndAdjustDrag()
    {
        _adjustDragKind = AdjustDragKind.None;
        Mouse.Capture(null);
    }

    private void UpdateAdjustHoverCursor(WpfPoint position)
    {
        Cursor = HitTestHandle(position) is { } edges
            ? (edges.Horizontal, edges.Vertical) switch
            {
                (0, _) => System.Windows.Input.Cursors.SizeNS,
                (_, 0) => System.Windows.Input.Cursors.SizeWE,
                var (h, v) when h == v => System.Windows.Input.Cursors.SizeNWSE,
                _ => System.Windows.Input.Cursors.SizeNESW
            }
            : IsInsideRegion(position) ? System.Windows.Input.Cursors.SizeAll : System.Windows.Input.Cursors.Cross;
    }

    // ---- on-screen keyboard cut-out ------------------------------------------------------------
    // The overlay is a full-screen topmost window (an opaque snapshot in frozen/timer mode), so it covers osk.exe and the
    // keyboard cannot be clicked. Clip the keyboard's rectangle out of the overlay so the real, live keyboard shows
    // through and receives the clicks (osk.exe never takes focus, so the overlay keeps it).
    private System.Windows.Threading.DispatcherTimer? _keyboardTimer;
    private string _keyboardCutoutSignature = string.Empty;

    private void StartKeyboardCutout()
    {
        UpdateKeyboardCutout();
        _keyboardTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _keyboardTimer.Tick += (_, _) => UpdateKeyboardCutout();
        _keyboardTimer.Start();
        Closed += (_, _) => _keyboardTimer?.Stop();
    }

    // A window counts as an on-screen keyboard when it is a visible, topmost, non-activating window of another process
    // and looks like a keyboard: the Windows one (class OSKMainClass), or any whose process/title/class mentions
    // osk / keyboard / 키보드 / tabtip (e.g. the third-party FlowType.OSK "FlowKey OSK").
    private List<(int Left, int Top, int Right, int Bottom)> FindKeyboardRectangles(NativeRect window)
    {
        const int ExTopmost = 0x00000008;
        const int ExNoActivate = 0x08000000;
        var found = new List<(int, int, int, int)>();
        var ownProcess = (uint)Environment.ProcessId;
        var overlay = new WindowInteropHelper(this).Handle;
        _ = EnumWindows((handle, parameter) =>
        {
            if (handle == overlay || !IsWindowVisible(handle))
            {
                return true;
            }

            var style = GetWindowLong(handle, -20);
            if ((style & ExTopmost) == 0 || (style & ExNoActivate) == 0)
            {
                return true;
            }

            _ = GetWindowThreadProcessId(handle, out var processId);
            if (processId == ownProcess || !GetWindowRect(handle, out var rect) || rect.Right - rect.Left < 120 || rect.Bottom - rect.Top < 60)
            {
                return true;
            }

            var className = new System.Text.StringBuilder(128);
            var title = new System.Text.StringBuilder(128);
            _ = GetClassName(handle, className, 128);
            _ = GetWindowText(handle, title, 128);
            var processName = string.Empty;
            try
            {
                processName = System.Diagnostics.Process.GetProcessById((int)processId).ProcessName;
            }
            catch (Exception)
            {
                // The process may have exited meanwhile; fall back to class/title only.
            }

            var text = $"{processName}|{title}|{className}";
            if (className.ToString() == "OSKMainClass" ||
                text.Contains("osk", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("keyboard", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("키보드", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("tabtip", StringComparison.OrdinalIgnoreCase))
            {
                found.Add((rect.Left - window.Left, rect.Top - window.Top, rect.Right - window.Left, rect.Bottom - window.Top));
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private void UpdateKeyboardCutout()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var window))
            {
                return;
            }

            var keyboards = FindKeyboardRectangles(window);
            var signature = string.Join(";", keyboards);
            if (signature == _keyboardCutoutSignature)
            {
                return;
            }

            _keyboardCutoutSignature = signature;
            if (keyboards.Count == 0)
            {
                OverlayCanvas.Clip = null;
                return;
            }

            // Clipped-out pixels are fully transparent; Windows lets mouse input fall through such pixels of a layered
            // window, so the live keyboard underneath is both visible and clickable.
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var (left, top, right, bottom) in keyboards)
            {
                holes.Children.Add(new RectangleGeometry(new WpfRect(
                    _fromDevice.Transform(new WpfPoint(left, top)),
                    _fromDevice.Transform(new WpfPoint(right, bottom)))));
            }

            var clip = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(new WpfRect(new WpfPoint(0, 0), _fromDevice.Transform(new WpfPoint(window.Right - window.Left, window.Bottom - window.Top)))),
                holes);
            clip.Freeze();
            OverlayCanvas.Clip = clip;
        }
        catch (Exception)
        {
            // Best effort: without the cut-out the overlay simply behaves as before.
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);
}
