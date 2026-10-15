using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

// Pixel-region tool: rectangle or ellipse, joined with the existing region by buttons (New / Add / Subtract / Intersect,
// Photoshop's Shift / Alt as buttons). A plain rectangle stays a rectangle (_pixelSelection only); every other result also
// keeps a full-image byte mask so copy / cut / move follow the real shape. The bounding rectangle is always _pixelSelection.
public partial class ViewerWindow
{
    private byte[]? _pixelSelectionMask;
    private PixelPick _pixelPick;
    private bool _pixelShapeEllipse => _pixelPick == PixelPick.Ellipse;
    private MaskCombine _pixelCombine = MaskCombine.Replace;
    private System.Windows.Controls.Image? _pixelSelectionMaskElement;
    private WriteableBitmap? _pixelSelectionMaskBitmap;
    private byte[]? _pixelSelectionMaskBitmapFor;
    private int _pixelSelectionMaskWidth;
    private int _pixelSelectionMaskHeight;

    // The mask only counts while a region exists and the image still has the size the mask was made for.
    private byte[]? ActivePixelMask =>
        _pixelSelection is not null && _editableImage is not null && _pixelSelectionMask is { } mask &&
        _pixelSelectionMaskWidth == _editableImage.PixelWidth && _pixelSelectionMaskHeight == _editableImage.PixelHeight &&
        mask.Length == _editableImage.PixelWidth * _editableImage.PixelHeight
            ? mask
            : null;

    // ---- region history (Ctrl+Z / Ctrl+Y while the pixel-region tool is active) ---------------------------------
    // States are immutable by convention: every change replaces the mask array instead of editing it, so a state can keep the reference.
    private sealed record PixelSelectionState(Int32Rect? Rect, byte[]? Mask, int MaskWidth, int MaskHeight);

    private readonly List<PixelSelectionState> _pixelSelectionUndo = new();
    private readonly List<PixelSelectionState> _pixelSelectionRedo = new();
    private const int PixelSelectionHistoryLimit = 30;

    private bool PixelSelectionCanUndo => _editTool == ViewerEditTool.PixelSelect && _pixelSelectionUndo.Count > 0;

    private bool PixelSelectionCanRedo => _editTool == ViewerEditTool.PixelSelect && _pixelSelectionRedo.Count > 0;

    private PixelSelectionState CapturePixelSelectionState() =>
        new(_pixelSelection, _pixelSelectionMask, _pixelSelectionMaskWidth, _pixelSelectionMaskHeight);

    private void PushPixelSelectionUndo()
    {
        _pixelSelectionUndo.Add(CapturePixelSelectionState());
        if (_pixelSelectionUndo.Count > PixelSelectionHistoryLimit)
        {
            _pixelSelectionUndo.RemoveAt(0);
        }

        _pixelSelectionRedo.Clear();
        UpdateEditButtons();
    }

    private void ClearPixelSelectionHistory()
    {
        _pixelSelectionUndo.Clear();
        _pixelSelectionRedo.Clear();
    }

    private bool TryStepPixelSelectionHistory(bool undo)
    {
        var from = undo ? _pixelSelectionUndo : _pixelSelectionRedo;
        var to = undo ? _pixelSelectionRedo : _pixelSelectionUndo;
        if (_editTool != ViewerEditTool.PixelSelect || from.Count == 0 || _editableImage is not { } image)
        {
            return false;
        }

        var state = from[^1];
        from.RemoveAt(from.Count - 1);
        // A state from before the image changed size (crop, rotate, another file) no longer fits.
        var fits = state.Rect is not { } rect || (rect.X >= 0 && rect.Y >= 0 && rect.X + rect.Width <= image.PixelWidth && rect.Y + rect.Height <= image.PixelHeight);
        if (!fits)
        {
            ClearPixelSelectionHistory();
            return false;
        }

        to.Add(CapturePixelSelectionState());
        _pixelSelection = state.Rect;
        _pixelSelectionMask = state.Mask;
        _pixelSelectionMaskWidth = state.MaskWidth;
        _pixelSelectionMaskHeight = state.MaskHeight;
        RenderAnnotations();
        UpdateToolContext();
        UpdateEditButtons();
        SetViewerStatus(undo ? Strings.Viewer_Status_Undone : Strings.Viewer_Status_Redone);
        return true;
    }

    private void UpdatePixelSelectContext()
    {
        foreach (var button in PixelShapePanel.Children.OfType<System.Windows.Controls.Button>())
        {
            SetViewButtonState(button, string.Equals(button.Tag as string, _pixelPick.ToString(), StringComparison.Ordinal));
        }

        PixelWandOptions.Visibility = _pixelPick == PixelPick.Wand ? Visibility.Visible : Visibility.Collapsed;

        foreach (var button in PixelCombinePanel.Children.OfType<System.Windows.Controls.Button>())
        {
            SetViewButtonState(button, string.Equals(button.Tag as string, _pixelCombine.ToString(), StringComparison.Ordinal));
        }
    }

    private void OnPixelShapeClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string tag } && Enum.TryParse<PixelPick>(tag, out var pick))
        {
            CancelPixelQuick();
            _pixelPick = pick;
            UpdatePixelSelectContext();
            SetViewerStatus(pick switch
            {
                PixelPick.Ellipse => Strings.Viewer_Mask_OvalTip,
                PixelPick.Wand => Strings.Viewer_Pick_WandTip,
                PixelPick.Quick => Strings.Viewer_Pick_QuickTip,
                _ => Strings.Viewer_Mask_RectTip
            });
        }
    }

    private void OnPixelCombineClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string tag } && Enum.TryParse<MaskCombine>(tag, out var mode))
        {
            _pixelCombine = mode;
            UpdatePixelSelectContext();
        }
    }

    // A drag in the pixel-region tool ended: join the dragged shape with the current region the way the buttons say.
    private void CommitPixelSelectionDrag(Int32Rect rect)
    {
        if (_editableImage is null)
        {
            return;
        }

        var dragged = rect.Width >= 2 && rect.Height >= 2;
        if (!dragged)
        {
            // A tiny drag clears the region when starting fresh and leaves it alone when adding, subtracting or intersecting.
            if (_pixelCombine == MaskCombine.Replace)
            {
                if (_pixelSelection is not null)
                {
                    PushPixelSelectionUndo();
                }

                _pixelSelection = null;
                _pixelSelectionMask = null;
            }

            return;
        }

        if (!_pixelShapeEllipse && _pixelCombine == MaskCombine.Replace)
        {
            PushPixelSelectionUndo();
            _pixelSelection = rect;
            _pixelSelectionMask = null;
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var region = new byte[width * height];
        var bounds = new WpfRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (_pixelShapeEllipse)
        {
            MaskOps.FillEllipse(region, width, height, bounds);
        }
        else
        {
            MaskOps.FillRectangle(region, width, height, bounds);
        }

        CombinePixelRegion(region, width, height);
    }

    // A new region (drag, wand, quick select) joins the current one the way the New / Add / Subtract / Intersect buttons say.
    private void CombinePixelRegion(byte[] region, int width, int height)
    {
        PushPixelSelectionUndo();
        // The wand fills with 1; every stored region is a strict 0 / 255 mask so invert and combine behave.
        for (var i = 0; i < region.Length; i++)
        {
            region[i] = region[i] != 0 ? MaskOps.On : (byte)0;
        }

        byte[] combined;
        if (_pixelCombine == MaskCombine.Replace)
        {
            combined = region;
        }
        else
        {
            combined = ActivePixelMask is { } existing ? (byte[])existing.Clone() : new byte[width * height];
            if (ActivePixelMask is null && _pixelSelection is { } plain)
            {
                MaskOps.FillRectangle(combined, width, height, new WpfRect(plain.X, plain.Y, plain.Width, plain.Height));
            }

            MaskOps.Combine(combined, region, _pixelCombine);
        }

        if (MaskOps.Bounds(combined, width, height) is { } boundsRect)
        {
            _pixelSelection = boundsRect;
            _pixelSelectionMask = combined;
            _pixelSelectionMaskWidth = width;
            _pixelSelectionMaskHeight = height;
        }
        else
        {
            _pixelSelection = null;
            _pixelSelectionMask = null;
        }
    }

    // Tinted copy of the mask above the image so a non-rectangular region can be seen (the dashed frame stays the bounding box).
    private void RenderPixelSelectionMask()
    {
        _pixelSelectionMaskElement = null;
        if (ActivePixelMask is not { } mask || _editableImage is null)
        {
            _pixelSelectionMaskBitmap = null;
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        if (_pixelSelectionMaskBitmap is null || !ReferenceEquals(_pixelSelectionMaskBitmapFor, mask))
        {
            // Built once per mask: zooming and resizing only re-add the element (a full-size buffer per redraw is too heavy).
            var buffer = new byte[width * height * 4];
            const int alpha = 70;
            for (var i = 0; i < mask.Length; i++)
            {
                if (mask[i] != 0)
                {
                    var offset = i * 4;
                    buffer[offset] = 235 * alpha / 255;
                    buffer[offset + 1] = 99 * alpha / 255;
                    buffer[offset + 2] = 37 * alpha / 255;
                    buffer[offset + 3] = alpha;
                }
            }

            _pixelSelectionMaskBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            _pixelSelectionMaskBitmap.WritePixels(new Int32Rect(0, 0, width, height), buffer, width * 4, 0);
            _pixelSelectionMaskBitmapFor = mask;
        }

        var rect = PixelToDisplayRect(new WpfRect(0, 0, width, height));
        _pixelSelectionMaskElement = new System.Windows.Controls.Image
        {
            Source = _pixelSelectionMaskBitmap,
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_pixelSelectionMaskElement, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(_pixelSelectionMaskElement, rect.Left);
        Canvas.SetTop(_pixelSelectionMaskElement, rect.Top);
        AnnotationOverlay.Children.Add(_pixelSelectionMaskElement);
    }

    // Dragging a region moves its mask with it (the pixels stay where they are; only the selected area moves).
    private void ShiftPixelSelectionMask(Int32Rect from, Int32Rect to)
    {
        if (ActivePixelMask is not { } mask || _editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var moved = new byte[mask.Length];
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        for (var y = from.Y; y < from.Y + from.Height; y++)
        {
            for (var x = from.X; x < from.X + from.Width; x++)
            {
                if (mask[y * width + x] != 0)
                {
                    moved[(y + dy) * width + x + dx] = MaskOps.On;
                }
            }
        }

        _pixelSelectionMask = moved;
        if (_pixelSelectionMaskElement is not null)
        {
            AnnotationOverlay.Children.Remove(_pixelSelectionMaskElement);
        }

        RenderPixelSelectionMask();
        if (_pixelSelectionFrame is not null)
        {
            // keep the dashed frame above the tint
            AnnotationOverlay.Children.Remove(_pixelSelectionFrame);
            AnnotationOverlay.Children.Add(_pixelSelectionFrame);
        }
    }

    // Copy: the bounding box of the region with everything outside the shape transparent.
    private BitmapSource CropPixelSelection(Int32Rect selection)
    {
        var composed = ComposeImageForExport();
        if (ActivePixelMask is not { } mask)
        {
            return new CroppedBitmap(composed, selection);
        }

        var pixels = CopyBgra(composed);
        var width = composed.PixelWidth;
        var output = new byte[selection.Width * selection.Height * 4];
        for (var y = 0; y < selection.Height; y++)
        {
            for (var x = 0; x < selection.Width; x++)
            {
                var source = (selection.Y + y) * width + selection.X + x;
                if (mask[source] == 0)
                {
                    continue;
                }

                Array.Copy(pixels, source * 4, output, (y * selection.Width + x) * 4, 4);
            }
        }

        var bitmap = BitmapSource.Create(selection.Width, selection.Height, 96, 96, PixelFormats.Bgra32, null, output, selection.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    // Cut: only the pixels inside the shape become transparent.
    private BitmapSource ClearPixelSelectionPixels(BitmapSource source, Int32Rect selection)
    {
        if (ActivePixelMask is not { } mask)
        {
            return ClearPixelRectangle(source, selection);
        }

        var bitmap = ConvertToBgra32(source);
        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i] != 0)
            {
                Array.Clear(pixels, i * 4, 4);
            }
        }

        var cleared = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        cleared.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        cleared.Freeze();
        return cleared;
    }
}
