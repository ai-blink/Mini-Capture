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

public partial class RegionCaptureOverlay
{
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
}
