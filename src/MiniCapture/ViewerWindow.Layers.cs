using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfImage = System.Windows.Controls.Image;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace MiniCapture;

// Picture layers (UX rework S4, advanced editor only). Order bottom -> top: background (the editable image), user layers,
// then the fixed "annotations" layer (the existing pen/arrow/text/mosaic objects). Raster edits that change the canvas
// (crop, rotate, flip, resize, cut, paste ...) merge the layers into the background first (CommitAnnotationsToBitmap).
public partial class ViewerWindow
{
    private IReadOnlyList<ImageLayer> _layers = [];
    private Guid? _selectedLayerId;
    private bool _annotationsHidden;
    private bool _layerPanelWanted;
    private int _layerNudgeStep = 1;
    private readonly Dictionary<Guid, WpfImage> _layerVisuals = new();
    private WpfRectangle? _layerOutline;
    private StackPanel? _layerRows;
    private Slider? _layerOpacitySlider;
    private TextBlock? _layerOpacityText;
    private System.Windows.Controls.Button? _layerStepButton;
    private bool _layerUiBuilt;
    private bool _syncingLayerUi;

    // ---- model changes (each one undo step) ----------------------------------------------------

    private ImageLayer? SelectedLayer => _selectedLayerId is { } id ? _layers.FirstOrDefault(layer => layer.Id == id) : null;

    private void SetLayers(IReadOnlyList<ImageLayer> layers, string status)
    {
        _layers = layers;
        if (_selectedLayerId is { } id && layers.All(layer => layer.Id != id))
        {
            _selectedLayerId = null;
        }

        RefreshLayers();
        MarkAnnotationChanged(status);
    }

    // Piece "apply" becomes a new layer instead of being burnt into the background.
    private bool AddLayerFromPiece(BitmapSource piece, double centerX, double centerY, double scale, double angle, double opacity, bool sharp)
    {
        if (_editableImage is null)
        {
            return false;
        }

        if (_layers.Count >= ImageLayer.MaxLayers)
        {
            SetViewerStatus(Strings.Layers_Status_Max);
            return false;
        }

        var layer = ImageLayerOps.FromPiece(_editableImage.PixelWidth, _editableImage.PixelHeight, piece, centerX, centerY, scale, angle, opacity, sharp, string.Format(Strings.Layers_DefaultName, NextLayerNumber()));
        if (layer is null)
        {
            SetViewerStatus(Strings.Layers_Status_Empty);
            return false;
        }

        PushUndoSnapshot();
        _selectedLayerId = layer.Id;
        _layerPanelWanted = true;
        SetLayers([.. _layers, layer], Strings.Layers_Status_Added);
        return true;
    }

    private int NextLayerNumber()
    {
        var number = _layers.Count + 1;
        while (_layers.Any(layer => layer.Name == string.Format(Strings.Layers_DefaultName, number)))
        {
            number++;
        }

        return number;
    }

    private void UpdateSelectedLayer(Func<ImageLayer, ImageLayer> change, string status, object? coalesceKey = null, bool allowLocked = false)
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (layer.Locked && !allowLocked)
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        PushUndoSnapshot(coalesceKey);
        var updated = change(layer);
        SetLayers(_layers.Select(item => item.Id == layer.Id ? updated : item).ToList(), status);
    }

    private void MoveSelectedLayer(int delta)
    {
        var index = _layers.ToList().FindIndex(layer => layer.Id == _selectedLayerId);
        if (index < 0)
        {
            return;
        }

        var moved = ImageLayerOps.Move(_layers, index, delta);
        if (ReferenceEquals(moved, _layers))
        {
            return;
        }

        PushUndoSnapshot();
        SetLayers(moved, Strings.Layers_Status_Reordered);
    }

    private void DuplicateSelectedLayer()
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (_layers.Count >= ImageLayer.MaxLayers)
        {
            SetViewerStatus(Strings.Layers_Status_Max);
            return;
        }

        PushUndoSnapshot();
        var copy = ImageLayerOps.Duplicate(layer, layer.Name + Strings.Layers_CopySuffix);
        var list = _layers.ToList();
        list.Insert(list.FindIndex(item => item.Id == layer.Id) + 1, copy);
        _selectedLayerId = copy.Id;
        SetLayers(list, Strings.Layers_Status_Duplicated);
    }

    private void DeleteSelectedLayer()
    {
        if (SelectedLayer is not { } layer)
        {
            return;
        }

        if (layer.Locked)
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        PushUndoSnapshot();
        SetLayers(_layers.Where(item => item.Id != layer.Id).ToList(), Strings.Layers_Status_Deleted);
    }

    // Merges the selected layer into the layer below it, or into the background when it is the lowest layer.
    private void MergeSelectedLayerDown()
    {
        if (SelectedLayer is not { } layer || _editableImage is null)
        {
            return;
        }

        var index = _layers.ToList().FindIndex(item => item.Id == layer.Id);
        if (layer.Locked || (index > 0 && _layers[index - 1].Locked))
        {
            SetViewerStatus(Strings.Layers_Status_Locked);
            return;
        }

        // A hidden layer would be dropped by the merge (hidden = not drawn): ask the user to show it first.
        if (!layer.Visible || (index > 0 && !_layers[index - 1].Visible))
        {
            SetViewerStatus(Strings.Layers_Status_MergeHidden);
            return;
        }

        PushUndoSnapshot();
        if (index == 0)
        {
            var merged = ImageLayerOps.Flatten(ConvertToPbgra32(_editableImage), [layer]);
            var rest = _layers.Where(item => item.Id != layer.Id).ToList();
            _selectedLayerId = null;
            _layers = rest;
            SetEditableImage(merged, Strings.Layers_Status_MergedBackground);
            RefreshLayers();
            return;
        }

        var lower = _layers[index - 1];
        var combined = ImageLayerOps.MergeDown(lower, layer);
        var list = _layers.ToList();
        list[index - 1] = combined;
        list.RemoveAt(index);
        _selectedLayerId = combined.Id;
        SetLayers(list, Strings.Layers_Status_Merged);
    }
}
