using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfImage = System.Windows.Controls.Image;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfTextBox = System.Windows.Controls.TextBox;
using MiniCapture.Resources;
using WpfPoint = System.Windows.Point;

namespace MiniCapture;

// Image overlay "piece" (UX rework S2b): one picture floated over the image, moved/scaled/rotated until applied.
// It is NOT an annotation: PushUndoSnapshot() auto-applies it, so every other edit works on the merged image.
public partial class ViewerWindow
{
    private const double PieceMinScale = 0.02;
    private const double PieceMaxScale = 50;
    private const double PieceHandleSize = 10;

    private bool _pieceActive;
    private bool _pieceApplying;
    private bool _pieceRotateMode;
    private bool _pieceSharp;
    private BitmapSource? _pieceSource;
    private double _pieceCx;
    private double _pieceCy;
    private double _pieceScale = 1;
    private double _pieceAngle;
    private double _pieceOpacity = 1;

    private WpfImage? _pieceImage;
    private WpfRectangle? _pieceFrame;
    private readonly WpfRectangle[] _pieceHandles = new WpfRectangle[4];
    private readonly Dictionary<string, WpfTextBox> _pieceFields = new();
    private System.Windows.Controls.Button? _pieceMoveModeButton;
    private System.Windows.Controls.Button? _pieceRotateModeButton;

    // drag state
    private string _pieceDragKind = string.Empty; // "move" | "scale" | "rotate"
    private WpfPoint _pieceDragStart;
    private double _pieceDragStartCx;
    private double _pieceDragStartCy;
    private double _pieceDragStartScale;
    private double _pieceDragStartAngle;
    private double _pieceDragStartDistance;
    private double _pieceDragStartAtan;

    // ---- entry points -------------------------------------------------------------------------

    private void OnAddImageClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var fromFile = new MenuItem { Header = Strings.Piece_FromFile };
        fromFile.Click += (_, _) => PieceFromFile();
        var fromClipboard = new MenuItem { Header = Strings.Piece_FromClipboard };
        fromClipboard.Click += (_, _) => PieceFromClipboard();
        menu.Items.Add(fromFile);
        menu.Items.Add(fromClipboard);
        menu.IsOpen = true;
    }

    private void PieceFromFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Piece_DialogTitle,
            Filter = Strings.Piece_FileFilter,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            PieceFromPath(dialog.FileName);
        }
    }

    private void PieceFromPath(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            StartPiece(bitmap);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException or UnauthorizedAccessException)
        {
            SetViewerStatus(string.Format(Strings.Piece_LoadFailed, ex.Message));
        }
    }

    private void PieceFromClipboard()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsImage() && System.Windows.Clipboard.GetImage() is { } image)
            {
                image.Freeze();
                StartPiece(image);
                return;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            SetViewerStatus(string.Format(Strings.Piece_LoadFailed, ex.Message));
            return;
        }

        SetViewerStatus(Strings.Piece_NoClipboardImage);
    }

    private void OnStageDragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void OnStageDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            PieceFromPath(files[0]);
            e.Handled = true;
        }
    }

    private void StartPiece(BitmapSource source)
    {
        if (_editableImage is null)
        {
            SetViewerStatus(Strings.Viewer_NoImage);
            return;
        }

        EnsurePieceUi();
        _pieceSource = source;
        _pieceImage!.Source = source;
        _pieceCx = _editableImage.PixelWidth / 2.0;
        _pieceCy = _editableImage.PixelHeight / 2.0;
        _pieceScale = Math.Min(1, Math.Min(0.8 * _editableImage.PixelWidth / source.PixelWidth, 0.8 * _editableImage.PixelHeight / source.PixelHeight));
        _pieceAngle = 0;
        _pieceOpacity = 1;
        _pieceRotateMode = false;
        _pieceActive = true;
        PieceCanvas.Visibility = Visibility.Visible;
        PiecePanel.Visibility = Visibility.Visible;
        UpdateSaveButtons();
        LayoutPiece();
        SetViewerStatus(Strings.Piece_Status_Added);
    }

    // ---- apply / cancel -----------------------------------------------------------------------

    private void ApplyPiece()
    {
        if (!_pieceActive || _pieceSource is null || _editableImage is null)
        {
            return;
        }

        _pieceApplying = true;
        try
        {
            // Advanced editor: the piece becomes a layer (movable, fadable, reorderable). Simple editor, or a full layer stack: burn it in as before.
            if (_advancedMode && _layers.Count < ImageLayer.MaxLayers)
            {
                var source = _pieceSource;
                var (cx, cy, scale, angle, opacity, sharp) = (_pieceCx, _pieceCy, _pieceScale, _pieceAngle, _pieceOpacity, _pieceSharp);
                HidePiece();
                AddLayerFromPiece(source, cx, cy, scale, angle, opacity, sharp);
                return;
            }

            PushUndoSnapshot();
            CommitAnnotationsToBitmap(Strings.Viewer_Status_CommittedBeforeEdit);
            var merged = ImageTransformService.Overlay(ConvertToPbgra32(_editableImage), _pieceSource, _pieceCx, _pieceCy, _pieceScale, _pieceAngle, _pieceOpacity, _pieceSharp);
            HidePiece();
            SetEditableImage(merged, Strings.Piece_Status_Applied);
        }
        finally
        {
            _pieceApplying = false;
        }
    }

    private void CancelPiece()
    {
        if (_pieceActive)
        {
            HidePiece();
            SetViewerStatus(Strings.Piece_Status_Cancelled);
        }
    }

    private void HidePiece()
    {
        _pieceActive = false;
        _pieceSource = null;
        if (_pieceImage is not null)
        {
            _pieceImage.Source = null;
        }

        PieceCanvas.Visibility = Visibility.Collapsed;
        PiecePanel.Visibility = Visibility.Collapsed;
        UpdateSaveButtons();
    }

    // Called from ClearAnnotations (image switched/closed): a pending piece belongs to the old image.
    private void DiscardPieceForImageChange()
    {
        if (_pieceActive && !_pieceApplying)
        {
            HidePiece();
        }
    }

    // Undo/redo while a piece floats = cancel the piece (it has no history entry yet).
    private bool TryCancelPieceForHistory()
    {
        if (!_pieceActive)
        {
            return false;
        }

        CancelPiece();
        return true;
    }

    // ---- keyboard -----------------------------------------------------------------------------

    private bool HandlePieceKey(Key key, bool shift)
    {
        if (!_pieceActive)
        {
            return false;
        }

        var step = shift ? 10 : 1;
        switch (key)
        {
            case Key.Left: _pieceCx -= step; break;
            case Key.Right: _pieceCx += step; break;
            case Key.Up: _pieceCy -= step; break;
            case Key.Down: _pieceCy += step; break;
            case Key.R:
                SetPieceMode(!_pieceRotateMode);
                return true;
            case Key.Enter:
                ApplyPiece();
                return true;
            case Key.Escape:
            case Key.Delete:
                CancelPiece();
                return true;
            default:
                return false;
        }

        LayoutPiece();
        return true;
    }

    private void SetPieceMode(bool rotate)
    {
        _pieceRotateMode = rotate;
        LayoutPiece();
    }

    // ---- visuals ------------------------------------------------------------------------------

    private void EnsurePieceUi()
    {
        if (_pieceImage is not null)
        {
            return;
        }

        _pieceImage = new WpfImage { Stretch = Stretch.Fill, Cursor = System.Windows.Input.Cursors.SizeAll };
        _pieceImage.MouseLeftButtonDown += (_, e) => OnPieceBodyDown(e);
        _pieceImage.MouseMove += (_, e) => OnPieceMouseMove(e);
        _pieceImage.MouseLeftButtonUp += (_, e) => OnPieceMouseUp(e, _pieceImage);
        PieceCanvas.Children.Add(_pieceImage);

        _pieceFrame = new WpfRectangle
        {
            Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 127, 120)),
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 3],
            IsHitTestVisible = false
        };
        PieceCanvas.Children.Add(_pieceFrame);

        for (var i = 0; i < _pieceHandles.Length; i++)
        {
            var handle = new WpfRectangle
            {
                Width = PieceHandleSize,
                Height = PieceHandleSize,
                Stroke = System.Windows.Media.Brushes.White,
                StrokeThickness = 1.5,
                Tag = i
            };
            handle.MouseLeftButtonDown += (s, e) => OnPieceHandleDown((WpfRectangle)s, e);
            handle.MouseMove += (_, e) => OnPieceMouseMove(e);
            handle.MouseLeftButtonUp += (s, e) => OnPieceMouseUp(e, (UIElement)s);
            _pieceHandles[i] = handle;
            PieceCanvas.Children.Add(handle);
        }

        BuildPiecePanel();
    }

    private void LayoutPiece()
    {
        if (!_pieceActive || _pieceSource is null || _pieceImage is null || _pieceFrame is null)
        {
            return;
        }

        var width = _pieceSource.PixelWidth * _pieceScale * _zoom;
        var height = _pieceSource.PixelHeight * _pieceScale * _zoom;
        var centerX = _pieceCx * _zoom;
        var centerY = _pieceCy * _zoom;
        var rotation = new RotateTransform(_pieceAngle, width / 2, height / 2);

        RenderOptions.SetBitmapScalingMode(_pieceImage, _pieceSharp ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        _pieceImage.Width = width;
        _pieceImage.Height = height;
        _pieceImage.Opacity = _pieceOpacity;
        _pieceImage.RenderTransform = rotation;
        Canvas.SetLeft(_pieceImage, centerX - (width / 2));
        Canvas.SetTop(_pieceImage, centerY - (height / 2));

        _pieceFrame.Width = width;
        _pieceFrame.Height = height;
        _pieceFrame.RenderTransform = rotation;
        Canvas.SetLeft(_pieceFrame, centerX - (width / 2));
        Canvas.SetTop(_pieceFrame, centerY - (height / 2));

        var radians = _pieceAngle * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var handleFill = _pieceRotateMode
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 140, 0))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 127, 120));
        for (var i = 0; i < _pieceHandles.Length; i++)
        {
            var dx = (i % 2 == 0 ? -1 : 1) * width / 2;
            var dy = (i < 2 ? -1 : 1) * height / 2;
            _pieceHandles[i].Fill = handleFill;
            _pieceHandles[i].Cursor = _pieceRotateMode ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.SizeNWSE;
            Canvas.SetLeft(_pieceHandles[i], centerX + (dx * cos) - (dy * sin) - (PieceHandleSize / 2));
            Canvas.SetTop(_pieceHandles[i], centerY + (dx * sin) + (dy * cos) - (PieceHandleSize / 2));
        }

        SyncPiecePanel();
    }

    // ---- mouse --------------------------------------------------------------------------------

    private WpfPoint PiecePointerPosition(WpfMouseEventArgs e) => e.GetPosition(PieceCanvas);

    private void BeginPieceDrag(string kind, MouseButtonEventArgs e, UIElement source)
    {
        _pieceDragKind = kind;
        _pieceDragStart = PiecePointerPosition(e);
        _pieceDragStartCx = _pieceCx;
        _pieceDragStartCy = _pieceCy;
        _pieceDragStartScale = _pieceScale;
        _pieceDragStartAngle = _pieceAngle;
        var dx = _pieceDragStart.X - (_pieceCx * _zoom);
        var dy = _pieceDragStart.Y - (_pieceCy * _zoom);
        _pieceDragStartDistance = Math.Max(1, Math.Sqrt((dx * dx) + (dy * dy)));
        _pieceDragStartAtan = Math.Atan2(dy, dx);
        source.CaptureMouse();
        e.Handled = true;
    }

    private void OnPieceBodyDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            SetPieceMode(!_pieceRotateMode);
            e.Handled = true;
            return;
        }

        BeginPieceDrag("move", e, _pieceImage!);
    }

    private void OnPieceHandleDown(WpfRectangle handle, MouseButtonEventArgs e) =>
        BeginPieceDrag(_pieceRotateMode ? "rotate" : "scale", e, handle);

    private void OnPieceMouseMove(WpfMouseEventArgs e)
    {
        if (_pieceDragKind.Length == 0 || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = PiecePointerPosition(e);
        switch (_pieceDragKind)
        {
            case "move":
                _pieceCx = _pieceDragStartCx + ((position.X - _pieceDragStart.X) / _zoom);
                _pieceCy = _pieceDragStartCy + ((position.Y - _pieceDragStart.Y) / _zoom);
                break;
            case "scale":
            {
                var dx = position.X - (_pieceCx * _zoom);
                var dy = position.Y - (_pieceCy * _zoom);
                var distance = Math.Sqrt((dx * dx) + (dy * dy));
                _pieceScale = Math.Clamp(_pieceDragStartScale * distance / _pieceDragStartDistance, PieceMinScale, PieceMaxScale);
                break;
            }

            default:
            {
                var dx = position.X - (_pieceCx * _zoom);
                var dy = position.Y - (_pieceCy * _zoom);
                var angle = _pieceDragStartAngle + ((Math.Atan2(dy, dx) - _pieceDragStartAtan) * 180 / Math.PI);
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                {
                    angle = Math.Round(angle / 15) * 15;
                }

                _pieceAngle = NormalizeAngle(angle);
                break;
            }
        }

        LayoutPiece();
        e.Handled = true;
    }

    private void OnPieceMouseUp(MouseButtonEventArgs e, UIElement source)
    {
        if (_pieceDragKind.Length == 0)
        {
            return;
        }

        _pieceDragKind = string.Empty;
        source.ReleaseMouseCapture();
        e.Handled = true;
    }

    private static double NormalizeAngle(double angle)
    {
        angle %= 360;
        if (angle > 180)
        {
            angle -= 360;
        }
        else if (angle <= -180)
        {
            angle += 360;
        }

        return angle;
    }

    // ---- numeric panel ------------------------------------------------------------------------

    private void BuildPiecePanel()
    {
        var stack = new StackPanel { Margin = new Thickness(10) };
        PiecePanel.Child = stack;

        var title = new TextBlock { Text = Strings.Piece_Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        stack.Children.Add(title);

        var modes = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        _pieceMoveModeButton = PanelButton(Strings.Piece_ModeMove, () => SetPieceMode(false));
        _pieceRotateModeButton = PanelButton(Strings.Piece_ModeRotate, () => SetPieceMode(true));
        modes.Children.Add(_pieceMoveModeButton);
        modes.Children.Add(_pieceRotateModeButton);
        stack.Children.Add(modes);

        AddPieceRow(stack, "x", Strings.Piece_X, () => _pieceCx, v => _pieceCx = v, double.MinValue, double.MaxValue, 1);
        AddPieceRow(stack, "y", Strings.Piece_Y, () => _pieceCy, v => _pieceCy = v, double.MinValue, double.MaxValue, 1);
        AddPieceRow(stack, "angle", Strings.Piece_Angle, () => _pieceAngle, v => _pieceAngle = NormalizeAngle(v), -360, 360, 1);
        AddPieceRow(stack, "scale", Strings.Piece_Scale, () => _pieceScale * 100, v => _pieceScale = Math.Clamp(v, PieceMinScale * 100, PieceMaxScale * 100) / 100, PieceMinScale * 100, PieceMaxScale * 100, 1);
        AddPieceRow(stack, "opacity", Strings.Piece_Opacity, () => _pieceOpacity * 100, v => _pieceOpacity = Math.Clamp(v, 0, 100) / 100, 0, 100, 1);

        var sharp = new System.Windows.Controls.CheckBox { Content = Strings.Piece_Sharp, Margin = new Thickness(0, 4, 0, 8) };
        sharp.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ViewerTextBrush");
        sharp.Click += (_, _) =>
        {
            _pieceSharp = sharp.IsChecked == true;
            LayoutPiece();
        };
        stack.Children.Add(sharp);

        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        actions.Children.Add(PanelButton(Strings.Piece_Apply, ApplyPiece));
        actions.Children.Add(PanelButton(Strings.Piece_Cancel, CancelPiece));
        stack.Children.Add(actions);
    }

    private static System.Windows.Controls.Button PanelButton(string text, Action click)
    {
        var button = new System.Windows.Controls.Button { Content = text, MinWidth = 60, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 4, 0) };
        button.Click += (_, _) => click();
        return button;
    }

    private void AddPieceRow(StackPanel parent, string key, string label, Func<double> get, Action<double> set, double min, double max, double step)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3), LastChildFill = true };
        var name = new TextBlock { Text = label, Width = 64, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(name);

        var plus = new System.Windows.Controls.Button { Content = "+", Width = 24 };
        var minus = new System.Windows.Controls.Button { Content = "−", Width = 24 };
        DockPanel.SetDock(plus, Dock.Right);
        DockPanel.SetDock(minus, Dock.Right);
        var box = new WpfTextBox { Width = 64, Margin = new Thickness(2, 0, 2, 0), VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        _pieceFields[key] = box;

        void Commit()
        {
            if (double.TryParse(box.Text, out var value))
            {
                set(Math.Clamp(value, min, max));
            }

            LayoutPiece();
        }

        void Nudge(double delta)
        {
            var multiplier = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 10 : 1;
            set(Math.Clamp(get() + (delta * multiplier), min, max));
            LayoutPiece();
        }

        plus.Click += (_, _) => Nudge(step);
        minus.Click += (_, _) => Nudge(-step);
        box.LostKeyboardFocus += (_, _) => Commit();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down)
            {
                Nudge(e.Key == Key.Up ? step : -step);
                e.Handled = true;
            }
        };

        row.Children.Add(plus);
        row.Children.Add(minus);
        row.Children.Add(box);
        parent.Children.Add(row);
    }

    private void SyncPiecePanel()
    {
        void Put(string key, double value)
        {
            if (_pieceFields.TryGetValue(key, out var box) && !box.IsKeyboardFocusWithin)
            {
                box.Text = Math.Round(value, 1).ToString("0.#");
            }
        }

        Put("x", _pieceCx);
        Put("y", _pieceCy);
        Put("angle", _pieceAngle);
        Put("scale", _pieceScale * 100);
        Put("opacity", _pieceOpacity * 100);
        if (_pieceMoveModeButton is not null && _pieceRotateModeButton is not null)
        {
            SetViewButtonState(_pieceMoveModeButton, !_pieceRotateMode);
            SetViewButtonState(_pieceRotateModeButton, _pieceRotateMode);
        }
    }
}
