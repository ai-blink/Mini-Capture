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
    private const double LensCellDip = 16;
    private bool _adjustEnabled;
    private bool _adjusting;
    private DrawingRectangle _adjustRect; // device pixels relative to the virtual-screen origin
    private ImageSource? _lensSource;
    private ImageBrush? _lensBrush;
    private WpfPoint? _reselectStart;
    private int _adjustStep = 1;
    private readonly System.Windows.Threading.DispatcherTimer _lensHideTimer;

    public DrawingRectangle? SelectedRegion { get; private set; }

    public RegionCaptureOverlay()
    {
        InitializeComponent();
        _lensHideTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _lensHideTimer.Tick += (_, _) =>
        {
            _lensHideTimer.Stop();
            Lens.Visibility = Visibility.Collapsed;
        };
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
                _reselectStart = e.GetPosition(OverlayCanvas);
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
            // The lens belongs to key/number nudging only; moving the mouse dismisses it instead of popping it up.
            Lens.Visibility = Visibility.Collapsed;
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

    private void NudgeAdjust(int dx, int dy, bool resize)
    {
        var bounds = new DrawingRectangle(0, 0, _virtualBounds.Width, _virtualBounds.Height);
        ApplyAdjustFields(); // keep a value that was typed but not committed yet
        _adjustRect = resize
            ? RegionAdjustMath.Resize(_adjustRect, dx, dy, bounds)
            : RegionAdjustMath.Move(_adjustRect, dx, dy, bounds);
        RefreshAdjust(forceFields: true);
        var focus = resize ? new WpfPoint(_adjustRect.Right - 1, _adjustRect.Bottom - 1) : new WpfPoint(_adjustRect.Left, _adjustRect.Top);
        ShowLens((int)focus.X, (int)focus.Y, _fromDevice.Transform(focus));
        _lensHideTimer.Stop();
        _lensHideTimer.Start();
    }

    // On-screen buttons (no Shift/Alt needed): Tag = "move:dx,dy" or "size:dw,dh", scaled by the 1px/10px step.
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

        NudgeAdjust(x * _adjustStep, y * _adjustStep, resize: parts[0] == "size");
    }

    private void OnAdjustStepClick(object sender, RoutedEventArgs e)
    {
        _adjustStep = _adjustStep == 1 ? 10 : 1;
        AdjustStepButton.Content = $"{_adjustStep}px";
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
        AdjustPanel.Visibility = Visibility.Visible;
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
        AdjustPanel.Visibility = Visibility.Collapsed;
        Lens.Visibility = Visibility.Collapsed;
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

        // Panel goes below the selection, or above it when there is no room.
        AdjustPanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var panel = AdjustPanel.DesiredSize;
        var left = Math.Clamp(topLeft.X, 0, Math.Max(0, OverlayCanvas.ActualWidth - panel.Width));
        var below = bottomRight.Y + 8;
        var top = below + panel.Height > OverlayCanvas.ActualHeight ? Math.Max(0, topLeft.Y - panel.Height - 8) : below;
        System.Windows.Controls.Canvas.SetLeft(AdjustPanel, left);
        System.Windows.Controls.Canvas.SetTop(AdjustPanel, top);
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

    // 16x lens centred on a device pixel (relative to the virtual-screen origin); the grid marks single pixels.
    private void ShowLens(int deviceX, int deviceY, WpfPoint canvasPoint)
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

        const double offset = 24;
        var left = canvasPoint.X + offset + Lens.Width > OverlayCanvas.ActualWidth ? canvasPoint.X - offset - Lens.Width : canvasPoint.X + offset;
        var top = canvasPoint.Y + offset + Lens.Height > OverlayCanvas.ActualHeight ? canvasPoint.Y - offset - Lens.Height : canvasPoint.Y + offset;
        System.Windows.Controls.Canvas.SetLeft(Lens, Math.Max(0, left));
        System.Windows.Controls.Canvas.SetTop(Lens, Math.Max(0, top));
        Lens.Visibility = Visibility.Visible;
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
